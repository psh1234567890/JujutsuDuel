using JujutsuDuel.Prototype;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.NgoPrototype
{
    /// <summary>
    /// Friends-only LAN experiment, deliberately independent from shipped LAN v8.
    /// Host runs Unity as both server and local client.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
    public sealed class DuelNgoLobby : MonoBehaviour
    {
        private enum CharacterChoice : byte
        {
            Automatic,
            Gojo,
            Sukuna
        }

        private static readonly string[] RoomModes = { "LAN", "ONLINE CODE" };
        private static readonly string[] CharacterLabels = { "Auto", "Gojo", "Sukuna" };
        private static readonly int[] JoinDelaysMs = { 0, 40, 85, 150 };
        private static readonly string[] JoinDelayLabels = { "Off", "40 ms", "85 ms", "150 ms" };

        private sealed class PlayerSlot
        {
            public readonly int Index;
            public readonly bool Gojo;
            public DuelNgoFighter Fighter;

            public PlayerSlot(int index, bool gojo)
            {
                Index = index;
                Gojo = gojo;
            }
        }

        public GameObject GojoPlayerPrefab;
        public GameObject SukunaPlayerPrefab;

        [SerializeField, Range(2, 8)] private int maxPlayers = 8;
        [SerializeField] private ushort port = 27889;
        [SerializeField] private string address = "127.0.0.1";

        private NetworkManager manager;
        private UnityTransport transport;
        private readonly Dictionary<ulong, PlayerSlot> slots = new Dictionary<ulong, PlayerSlot>();
        private readonly Dictionary<ulong, CharacterChoice> approvedChoices = new Dictionary<ulong, CharacterChoice>();
        private CharacterChoice characterChoice;
        private string status = "Idle";
        private string portInput;
        private string joiningEndpoint;
        private bool cancelingJoin;
        private bool relayMode, relayBusy;
        private string relayCode = "";
        private string relayInvite;
#if DEVELOPMENT_BUILD
        private string relayTestCodeFile;
        private string relayTestProfile;
#endif
        private List<(string Address, string Adapter, bool Gateway)> hostAddresses;
        private int hostAddressIndex;
        private bool inviteCopied;
        private bool registered;
        private bool roundActive;
        private int roundNumber;
        private int joinDelayChoice;
        private int activeJoinDelayMs;
        private ulong lastRttMs;
        private float nextRttSampleAt;
        internal bool PredictLocalMovement { get; private set; } = true;

        internal IEnumerable<DuelNgoFighter> Fighters()
        {
            foreach (PlayerSlot slot in slots.Values)
                if (slot.Fighter != null && slot.Fighter.IsSpawned) yield return slot.Fighter;
        }

        private void Awake()
        {
            // Cap idle/background rendering. The server simulation still runs at 60 Hz.
            Application.runInBackground = true;
            Application.targetFrameRate = Application.isBatchMode ? 30 : 60;
            portInput = port.ToString(CultureInfo.InvariantCulture);
            relayMode = !string.IsNullOrEmpty(Application.cloudProjectId);
            manager = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.ConnectionApproval = true;
            manager.NetworkConfig.EnableSceneManagement = false;
            manager.NetworkConfig.TickRate = 30;
            // Changed when adding authoritative 57-bit adaptation overview replication.
            manager.NetworkConfig.ProtocolVersion = 43;
            manager.NetworkConfig.PlayerPrefab = null;
            manager.ConnectionApprovalCallback += ApproveClient;
            manager.OnClientConnectedCallback += Connected;
            manager.OnClientDisconnectCallback += Disconnected;
            maxPlayers = Mathf.Clamp(maxPlayers, 2, 8);
            RegisterPrefabs();
        }

        private const string CityStateMessage = "city-breach";
        private const float CitySendInterval = .05f;
        private const int CityMessagesPerSend = 4;
        private readonly Dictionary<ulong, SortedSet<int>> pendingCity = new Dictionary<ulong, SortedSet<int>>();
        private float nextCitySendAt;
        private CityBreach cityBreach;

        private void Start()
        {
            // NetworkManager persists outside the active arena scene.
            cityBreach = CityBreach.ForScene(SceneManager.GetActiveScene());
            if (cityBreach != null) cityBreach.Changed += QueueCityState;
            string[] args = Environment.GetCommandLineArgs();
            bool host = Array.Exists(args, value => value == "--ngo-host");
            bool client = Array.Exists(args, value => value == "--ngo-client");
            foreach (string arg in args)
            {
                if (arg.StartsWith("--ngo-port=", StringComparison.Ordinal))
                {
                    portInput = arg.Substring("--ngo-port=".Length);
                }
                if (arg.StartsWith("--ngo-address=", StringComparison.Ordinal))
                {
                    address = arg.Substring("--ngo-address=".Length);
                }
                if (arg.StartsWith("--ngo-delay-ms=", StringComparison.Ordinal))
                {
                    string value = arg.Substring("--ngo-delay-ms=".Length);
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int delay) ||
                        Array.IndexOf(JoinDelaysMs, delay) < 0)
                    {
                        status = "Use --ngo-delay-ms=0, 40, 85 or 150.";
                        Debug.LogWarning("[NGO LAN] " + status);
                        return;
                    }
                    joinDelayChoice = Array.IndexOf(JoinDelaysMs, delay);
                }
                if (arg.StartsWith("--ngo-character=", StringComparison.Ordinal))
                {
                    string choice = arg.Substring("--ngo-character=".Length).ToLowerInvariant();
                    switch (choice)
                    {
                        case "auto": characterChoice = CharacterChoice.Automatic; break;
                        case "gojo": characterChoice = CharacterChoice.Gojo; break;
                        case "sukuna": characterChoice = CharacterChoice.Sukuna; break;
                        default:
                            status = "Use --ngo-character=auto, gojo or sukuna";
                            Debug.LogWarning("[NGO LAN] " + status);
                            return;
                    }
                }
            }

#if DEVELOPMENT_BUILD
            if (!host && !client)
            {
                foreach (string arg in args)
                {
                    if (arg.StartsWith("--ngo-relay-host-code-file=", StringComparison.Ordinal))
                    {
                        relayTestCodeFile = arg.Substring("--ngo-relay-host-code-file=".Length);
                        relayTestProfile = "relay-qa-host";
                        relayMode = true;
                        BeginRelayConnection(true);
                        return;
                    }
                    if (arg.StartsWith("--ngo-relay-join=", StringComparison.Ordinal))
                    {
                        relayCode = arg.Substring("--ngo-relay-join=".Length);
                        relayTestProfile = "relay-qa-client";
                        relayMode = true;
                        BeginRelayConnection(false);
                        return;
                    }
                }
            }
#endif
            if (host && !client) StartHost();
            else if (client && !host) StartClient();
        }

        private void RegisterPrefabs()
        {
            if (registered) return;
            if (GojoPlayerPrefab == null || SukunaPlayerPrefab == null)
            {
                status = "Missing generated NGO player prefabs";
                return;
            }
            if (!GojoPlayerPrefab.TryGetComponent(out NetworkObject _) ||
                !SukunaPlayerPrefab.TryGetComponent(out NetworkObject _))
            {
                status = "Player prefab is missing NetworkObject";
                return;
            }
            // Both prefabs are registered in Assets/DefaultNetworkPrefabs.asset
            // by the generator. Adding them again creates duplicate hash entries.
            registered = true;
        }

        public void StartHost()
        {
            if (manager.IsListening || manager.ShutdownInProgress || relayBusy) return;
            if (!TryReadPort(portInput, out ushort requestedPort))
            {
                status = "Enter a UDP port from 1024 to 65535.";
                return;
            }
            RegisterPrefabs();
            if (!registered) return;
            relayMode = false;
            PrepareHostRound();
            transport.UseWebSockets = false;
            string listenAddress = "0.0.0.0";
#if DEVELOPMENT_BUILD
            if (JujutsuDuel.Diagnostics.NgoAgentDuel.Requested || (Application.isBatchMode
                && Array.Exists(Environment.GetCommandLineArgs(),
                    arg => arg.StartsWith("--ngo-balance-qa=", StringComparison.Ordinal))))
                listenAddress = "127.0.0.1";
#endif
            transport.SetConnectionData("127.0.0.1", requestedPort, listenAddress);
            port = transport.ConnectionData.Port;
            portInput = port.ToString(CultureInfo.InvariantCulture);
            if (DuelNgoWindowsHostDriver.StartHost(manager))
            {
                status = "Host listening: UDP " + port;
                RefreshHostAddresses();
                if (hostAddresses.Count > 0)
                    Debug.Log("[NGO LAN] INVITE " + FormatEndpoint(hostAddresses[0].Address, port));
            }
            else status = "Could not open UDP " + port + ". Try another port if it is in use.";
            Debug.Log("[NGO LAN] " + status);
        }

        private void PrepareHostRound()
        {
            joiningEndpoint = null;
            cancelingJoin = false;
            activeJoinDelayMs = 0;
            relayInvite = null;
            inviteCopied = false;
            slots.Clear();
            approvedChoices.Clear();
            pendingCity.Clear();
            nextCitySendAt = 0f;
            roundActive = false;
            roundNumber = 0;
            cityBreach?.Restore();
            SetConnectionChoice();
            Time.fixedDeltaTime = 1f / 60f;
            transport.DisconnectTimeoutMS = 8000;
        }

        public void StartClient()
        {
            if (manager.IsListening || manager.ShutdownInProgress || relayBusy) return;
            RegisterPrefabs();
            if (!registered) return;
            if (!TryReadEndpoint(address, portInput, out string host, out ushort requestedPort, out string error))
            {
                status = error;
                return;
            }
            relayMode = false;
            SetConnectionChoice();
            // A stale address should return to the LAN menu promptly.
            transport.ConnectTimeoutMS = 1000;
            transport.MaxConnectAttempts = 8;
            transport.UseWebSockets = false;
            transport.SetConnectionData(host, requestedPort);
            port = transport.ConnectionData.Port;
            portInput = port.ToString(CultureInfo.InvariantCulture);
            address = transport.ConnectionData.Address;
            string endpoint = FormatEndpoint(address, port);
            PrepareClientJoin(endpoint, JoinDelaysMs[joinDelayChoice]);
            if (!DuelNgoClientDelayDriver.StartClient(manager, activeJoinDelayMs))
            {
                status = "Could not start the connection to " + endpoint + ".";
                joiningEndpoint = null;
            }
            else manager.CustomMessagingManager.RegisterNamedMessageHandler(CityStateMessage, ReceiveCityState);
            Debug.Log("[NGO LAN] " + status);
            if (activeJoinDelayMs > 0) Debug.Log("[NGO LAN] JOIN_TEST_DELAY ms_each_way=" + activeJoinDelayMs);
        }

        private void PrepareClientJoin(string endpoint, int joinDelay)
        {
            joiningEndpoint = endpoint;
            cancelingJoin = false;
            activeJoinDelayMs = joinDelay;
            lastRttMs = 0;
            nextRttSampleAt = 0f;
            status = "Connecting to " + endpoint;
            cityBreach?.Restore();
        }

#if DEVELOPMENT_BUILD
        internal void RejoinForCombatVerification()
        {
            if (relayMode) BeginRelayConnection(false);
            else StartClient();
        }
#endif

        private async void BeginRelayConnection(bool host)
        {
            if (manager.IsListening || manager.ShutdownInProgress || relayBusy) return;
            string code = relayCode.Trim().ToUpperInvariant();
            if (!host && string.IsNullOrEmpty(code))
            {
                status = "Enter the host's room code.";
                return;
            }
            RegisterPrefabs();
            if (!registered) return;

            relayBusy = true;
            status = host ? "Creating an online room..." : "Checking the room code...";
            const string connectionType = "wss";
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    var options = new InitializationOptions();
#if DEVELOPMENT_BUILD
                    if (relayTestProfile != null) options.SetProfile(relayTestProfile);
#endif
                    await UnityServices.InitializeAsync(options);
                }
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                if (this == null) return;

                if (host)
                {
                    var allocation = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
                    string invite = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                    if (this == null) return;

                    PrepareHostRound();
                    transport.UseWebSockets = true;
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, connectionType));
                    if (!manager.StartHost())
                    {
                        status = "Could not start the online room.";
                        return;
                    }
                    relayInvite = invite;
                    status = "Online room ready.";
                    Debug.Log("[NGO RELAY] HOST_READY");
#if DEVELOPMENT_BUILD
                    if (!string.IsNullOrEmpty(relayTestCodeFile))
                        System.IO.File.WriteAllText(relayTestCodeFile, invite);
#endif
                }
                else
                {
                    var allocation = await RelayService.Instance.JoinAllocationAsync(code);
                    if (this == null) return;

                    SetConnectionChoice();
                    transport.UseWebSockets = true;
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, connectionType));
                    transport.ConnectTimeoutMS = 1000;
                    transport.MaxConnectAttempts = 10;
                    PrepareClientJoin("online room", 0);
                    if (!manager.StartClient())
                    {
                        status = "Could not start the online connection.";
                        joiningEndpoint = null;
                        return;
                    }
                    manager.CustomMessagingManager.RegisterNamedMessageHandler(CityStateMessage, ReceiveCityState);
                }
            }
            catch (Exception error)
            {
                if (this == null) return;
                status = host ? "Could not create the online room. Check the internet connection."
                    : "Could not join. Check the room code and internet connection.";
                joiningEndpoint = null;
                Debug.LogWarning("[NGO RELAY] " + error.GetType().Name + ": " + error.Message);
            }
            finally
            {
                if (this != null) relayBusy = false;
            }
        }

        private static bool TryReadPort(string value, out ushort result) =>
            ushort.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out result) && result >= 1024;

        private static bool TryReadEndpoint(string value, string defaultPort,
            out string host, out ushort resultPort, out string error)
        {
            host = value.Trim();
            resultPort = 0;
            error = "Paste the host's IP:port or enter a host address.";
            string selectedPort = defaultPort;
            if (host.StartsWith("[", StringComparison.Ordinal))
            {
                int closingBracket = host.IndexOf(']');
                if (closingBracket < 0) return false;
                string suffix = host.Substring(closingBracket + 1);
                if (suffix.Length != 0)
                {
                    if (suffix[0] != ':') return false;
                    selectedPort = suffix.Substring(1);
                }
                host = host.Substring(1, closingBracket - 1);
                if (!IPAddress.TryParse(host, out IPAddress ip) || ip.AddressFamily != AddressFamily.InterNetworkV6)
                    return false;
            }
            else
            {
                int separator = host.IndexOf(':');
                if (separator >= 0 && separator == host.LastIndexOf(':'))
                {
                    selectedPort = host.Substring(separator + 1);
                    host = host.Substring(0, separator).Trim();
                }
            }
            if (Uri.CheckHostName(host) == UriHostNameType.Unknown) return false;
            error = "Enter a UDP port from 1024 to 65535.";
            return TryReadPort(selectedPort, out resultPort);
        }

        private static string FormatEndpoint(string host, ushort endpointPort) =>
            (host.Contains(":") ? "[" + host + "]" : host) + ":" + endpointPort;

        private static List<(string Address, string Adapter, bool Gateway)> FindHostAddresses()
        {
            var candidates = new List<(string Address, string Adapter, bool Gateway)>();
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var properties = adapter.GetIPProperties();
                    bool hasGateway = false;
                    foreach (var gateway in properties.GatewayAddresses)
                        if (gateway.Address.AddressFamily == AddressFamily.InterNetwork &&
                            !gateway.Address.Equals(IPAddress.Any)) hasGateway = true;
                    foreach (var unicast in properties.UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] bytes = unicast.Address.GetAddressBytes();
                        if (bytes[0] == 10 || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                            (bytes[0] == 192 && bytes[1] == 168))
                            candidates.Add((unicast.Address.ToString(), adapter.Name, hasGateway));
                    }
                }
            }
            catch (NetworkInformationException exception)
            {
                Debug.LogWarning("[NGO LAN] Could not list local addresses: " + exception.Message);
            }
            candidates.Sort((left, right) =>
            {
                int gatewayOrder = right.Gateway.CompareTo(left.Gateway);
                if (gatewayOrder != 0) return gatewayOrder;
                int adapterOrder = StringComparer.OrdinalIgnoreCase.Compare(left.Adapter, right.Adapter);
                return adapterOrder != 0 ? adapterOrder : StringComparer.Ordinal.Compare(left.Address, right.Address);
            });
            return candidates;
        }

        private void SetConnectionChoice()
        {
            manager.NetworkConfig.ConnectionData = characterChoice == CharacterChoice.Automatic
                ? Array.Empty<byte>()
                : new[] { (byte)characterChoice };
        }

        private void ApproveClient(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            // NOTE: friend LAN only; no account authentication, encryption guarantee
            // or internet matchmaking is implemented by this prototype.
            response.CreatePlayerObject = false;
            response.Pending = false;
            if (manager.ConnectedClients.Count >= maxPlayers)
            {
                response.Approved = false;
                response.Reason = "Room full (max " + maxPlayers + ")";
                Debug.Log("[NGO LAN] REJECT_FULL id=" + request.ClientNetworkId +
                    " current=" + manager.ConnectedClients.Count + "/" + maxPlayers);
                return;
            }
            if (roundActive)
            {
                response.Approved = false;
                response.Reason = "Round in progress. Join after it ends.";
                return;
            }

            byte[] payload = request.Payload;
            if (payload != null && (payload.Length > 1 ||
                (payload.Length == 1 && payload[0] > (byte)CharacterChoice.Sukuna)))
            {
                response.Approved = false;
                response.Reason = "Invalid character choice";
                return;
            }

            CharacterChoice choice = payload != null && payload.Length == 1
                ? (CharacterChoice)payload[0]
                : CharacterChoice.Automatic;
            approvedChoices[request.ClientNetworkId] = choice;
            response.Approved = true;
        }

        private void Connected(ulong clientId)
        {
            if (!manager.IsServer)
            {
                joiningEndpoint = null;
                status = "Connected to host (client " + clientId + ")";
                Debug.Log("[NGO LAN] CLIENT_READY id=" + clientId);
                return;
            }
            approvedChoices.Remove(clientId, out CharacterChoice choice);
            if (roundActive)
            {
                manager.DisconnectClient(clientId, "Round in progress. Join after it ends.");
                return;
            }
            int slot = AllocateSlot();
            if (slot < 0)
            {
                manager.DisconnectClient(clientId);
                return;
            }
            bool gojo = choice == CharacterChoice.Gojo ||
                (choice == CharacterChoice.Automatic && slot % 2 == 0);
            var player = new PlayerSlot(slot, gojo);
            slots.Add(clientId, player);
            SpawnPlayer(clientId, player);
            if (clientId != NetworkManager.ServerClientId && cityBreach != null)
                pendingCity.Add(clientId, new SortedSet<int>(cityBreach.ChangedEntries));
            status = "Connected players: " + slots.Count + "/" + maxPlayers;
            Debug.Log("[NGO LAN] JOIN id=" + clientId + " slot=" + slot + " " + player.Fighter.name +
                " choice=" + choice + " spawn=" + player.Fighter.transform.position);
        }

        private void SpawnPlayer(ulong clientId, PlayerSlot player)
        {
            GameObject prefab = player.Gojo ? GojoPlayerPrefab : SukunaPlayerPrefab;
            bool leftSide = player.Index % 2 == 0;
            float side = leftSide ? -1f : 1f;
            int row = player.Index / 2;
            Vector3 spawn = new Vector3(side * 5f, 0f, (row - 1.5f) * 3.5f);
            Quaternion facing = Quaternion.Euler(0f, leftSide ? 90f : -90f, 0f);
            var actor = Instantiate(prefab, spawn, facing);
            actor.name = (player.Gojo ? "Gojo " : "Sukuna ") + clientId;
            player.Fighter = actor.GetComponent<DuelNgoFighter>();
            player.Fighter.NetworkObject.SpawnAsPlayerObject(clientId, true);
            if (roundActive) player.Fighter.Round.Value = DuelNgoFighter.RoundState.Active;
        }

        private int AllocateSlot()
        {
            for (int candidate = 0; candidate < maxPlayers; candidate++)
            {
                bool taken = false;
                foreach (PlayerSlot player in slots.Values)
                {
                    if (player.Index != candidate) continue;
                    taken = true;
                    break;
                }
                if (!taken) return candidate;
            }
            return -1;
        }

        private void Disconnected(ulong clientId)
        {
            slots.Remove(clientId);
            approvedChoices.Remove(clientId);
            pendingCity.Remove(clientId);
            if (manager.IsServer) status = "Connected players: " + slots.Count + "/" + maxPlayers;
            else if (joiningEndpoint != null)
            {
                status = cancelingJoin ? "Join canceled." :
                    relayMode ? "Could not join the online room. Check the code, host and game version." :
                    "Could not join " + joiningEndpoint + ". Check the host, same Wi-Fi and game build.";
                if (!cancelingJoin && !string.IsNullOrWhiteSpace(manager.DisconnectReason))
                    status += "\n" + manager.DisconnectReason;
                joiningEndpoint = null;
                cancelingJoin = false;
                Debug.Log("[NGO LAN] " + status);
            }
            else status = string.IsNullOrEmpty(manager.DisconnectReason) ? "Disconnected" : manager.DisconnectReason;
            if (clientId == manager.LocalClientId) cityBreach?.Restore();
            Debug.Log("[NGO LAN] LEAVE id=" + clientId);
        }

        internal void StartRound()
        {
            if (!manager.IsHost || manager.ShutdownInProgress || roundActive || slots.Count < 2) return;

            // A new actor resets the local combat components and their cooldowns together.
            foreach (PlayerSlot player in slots.Values)
            {
                if (player.Fighter != null && player.Fighter.IsSpawned)
                    player.Fighter.NetworkObject.Despawn();
            }

            cityBreach?.Restore();
            QueueCityState(-1);
            roundActive = true;
            roundNumber++;
            foreach (var entry in slots)
            {
                SpawnPlayer(entry.Key, entry.Value);
            }
            Debug.Log("[NGO LAN] ROUND_START round=" + roundNumber + " players=" + slots.Count);
        }

        private void LateUpdate()
        {
            if (!roundActive || !manager.IsHost || manager.ShutdownInProgress) return;

            int survivors = 0;
            ulong winner = 0;
            foreach (var entry in slots)
            {
                DuelNgoFighter fighter = entry.Value.Fighter;
                if (fighter == null || !fighter.IsSpawned || fighter.Health == null ||
                    fighter.Health.IsDefeated) continue;
                winner = entry.Key;
                if (++survivors > 1) return;
            }

            roundActive = false;
            foreach (var entry in slots)
            {
                DuelNgoFighter fighter = entry.Value.Fighter;
                if (fighter == null || !fighter.IsSpawned) continue;
                var result = survivors == 0 ? DuelNgoFighter.RoundState.Draw
                    : entry.Key == winner ? DuelNgoFighter.RoundState.Won : DuelNgoFighter.RoundState.Lost;
                fighter.CompleteRound(result);
            }
            Debug.Log("[NGO LAN] ROUND_RESULT round=" + roundNumber +
                (survivors == 0 ? " draw" : " winner=" + winner));
        }

        private void Update()
        {
            var local = manager.LocalClient?.PlayerObject?.GetComponent<DuelNgoFighter>();
            resultVisible = local != null && IsResult(local.Round.Value);
            resultBounds = ResultLayoutBounds(Screen.width, Screen.height);
            // Apply UI actions outside OnGUI to avoid IMGUI layout/repaint
            // mismatches when the network state changes after a button press.
            if (pendingUiAction != LobbyAction.None) RunUiAction();
            if (manager.IsServer)
            {
                SendPendingCityState();
                return;
            }
            if (!manager.IsConnectedClient || manager.ShutdownInProgress) return;
            if (Keyboard.current?.f2Key.wasPressedThisFrame == true)
                PredictLocalMovement = !PredictLocalMovement;
            if (Time.unscaledTime < nextRttSampleAt) return;
            nextRttSampleAt = Time.unscaledTime + .5f;
            lastRttMs = transport.GetCurrentRtt(Unity.Netcode.NetworkManager.ServerClientId);
        }

        private static Rect hudBounds = new Rect(12f, 12f, 480f, 580f);
        private static Rect resultBounds = new Rect(240f, 190f, 540f, 340f);
        private static bool resultVisible;

        internal static bool IsResult(DuelNgoFighter.RoundState round) =>
            round == DuelNgoFighter.RoundState.Won || round == DuelNgoFighter.RoundState.Lost
            || round == DuelNgoFighter.RoundState.Draw;

        internal static string ResultTitle(DuelNgoFighter.RoundState round) => round switch
        {
            DuelNgoFighter.RoundState.Won => "VICTORY",
            DuelNgoFighter.RoundState.Lost => "DEFEAT",
            DuelNgoFighter.RoundState.Draw => "DRAW",
            _ => ""
        };

        internal static Rect ResultLayoutBounds(int width, int height)
        {
            float w = Mathf.Min(540f, Mathf.Max(1f, width - 24f));
            float h = Mathf.Min(340f, Mathf.Max(1f, height - 24f));
            return new Rect((width - w) * .5f, (height - h) * .5f, w, h);
        }
        private bool expandWhileFighting, showNetwork, showControls;
        private Vector2 scrollPosition;
        private readonly List<DuelNgoFighter> uiRoster = new List<DuelNgoFighter>();

        private enum LobbyAction : byte
        {
            None, Host, Join, RelayHost, RelayJoin, CancelJoin, Disconnect, StartRound,
            Expand, Minimize, RefreshAdapters
        }

        private LobbyAction pendingUiAction;

        private void RunUiAction()
        {
            LobbyAction action = pendingUiAction;
            pendingUiAction = LobbyAction.None;
            switch (action)
            {
                case LobbyAction.Host: StartHost(); break;
                case LobbyAction.Join: StartClient(); break;
                case LobbyAction.RelayHost: BeginRelayConnection(true); break;
                case LobbyAction.RelayJoin: BeginRelayConnection(false); break;
                case LobbyAction.CancelJoin:
                    cancelingJoin = true;
                    status = "Join canceled.";
                    if (manager.IsListening) manager.Shutdown();
                    else joiningEndpoint = null;
                    break;
                case LobbyAction.Disconnect:
                    manager.Shutdown();
                    status = "Disconnected";
                    relayInvite = null;
                    expandWhileFighting = false;
                    break;
                case LobbyAction.StartRound: StartRound(); break;
                case LobbyAction.Expand: expandWhileFighting = true; break;
                case LobbyAction.Minimize: expandWhileFighting = false; break;
                case LobbyAction.RefreshAdapters: RefreshHostAddresses(); break;
            }
        }
        private GUIStyle titleStyle, subStyle, sectionStyle, stateStyle, fineStyle, actionStyle, smallButtonStyle;

        // Calculated in actual screen pixels; the scroll area absorbs long rosters.
        internal static Rect LayoutBounds(int width, int height, bool compact)
        {
            float w = Mathf.Min(compact ? 370f : 480f, Mathf.Max(1f, width - 24f));
            float h = Mathf.Min(compact ? 188f : 628f, Mathf.Max(1f, height - 24f));
            return new Rect(12f, 12f, w, h);
        }

        internal static bool BlocksPointer(Vector2 pointer)
        {
            var guiPoint = new Vector2(pointer.x, Screen.height - pointer.y);
            return hudBounds.Contains(guiPoint) || resultVisible && resultBounds.Contains(guiPoint);
        }

        private static void Paint(Rect rect, Color tint)
        {
            Color previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void Styles()
        {
            if (titleStyle != null) return;
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold,
                normal = { textColor = new Color32(239, 245, 255, 255) } };
            subStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true,
                normal = { textColor = new Color32(180, 196, 216, 255) } };
            sectionStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold,
                normal = { textColor = new Color32(140, 199, 255, 255) } };
            stateStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true,
                normal = { textColor = new Color32(235, 243, 252, 255) } };
            fineStyle = new GUIStyle(subStyle) { fontSize = 13 };
            actionStyle = new GUIStyle(GUI.skin.button) { fixedHeight = 40, fontSize = 15 };
            smallButtonStyle = new GUIStyle(GUI.skin.button) { fixedHeight = 30, fontSize = 13 };
        }

        private static bool IsStatusError(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.StartsWith("Could not", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("Enter", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("Missing", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("Invalid", StringComparison.OrdinalIgnoreCase)
                || value.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string PlayerState(DuelNgoFighter fighter)
        {
            if (fighter == null) return "CONNECTING";
            return fighter.Round.Value switch
            {
                DuelNgoFighter.RoundState.Active when fighter.HealthPoints.Value <= 0 => "ELIMINATED",
                DuelNgoFighter.RoundState.Active => "FIGHTING",
                DuelNgoFighter.RoundState.Won => "WINNER",
                DuelNgoFighter.RoundState.Lost => "DEFEATED",
                DuelNgoFighter.RoundState.Draw => "DRAW",
                _ => "CONNECTED"
            };
        }

        private GUIStyle vitalsLabel;

        private static void FillVitalsRect(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void DrawCombatVitals(DuelNgoFighter fighter)
        {
            if (fighter == null || !fighter.IsSpawned || fighter.Round.Value != DuelNgoFighter.RoundState.Active
                || Event.current.type != EventType.Repaint) return;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), .65f, 1.5f);
            Matrix4x4 previous = GUI.matrix;
            try
            {
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
                var bounds = new Rect(Screen.width / scale - 344f, Screen.height / scale - 118f, 320f, 94f);
                vitalsLabel ??= new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white } };
                FillVitalsRect(bounds, CombatVitalsStyle.Panel);
                int maxHp = fighter.Gojo ? DuelTechniqueRecovery.GojoMaximumHealth : DuelTechniqueRecovery.SukunaMaximumHealth;
                int maxCe = fighter.Gojo ? 1000 : 4000;
                float hp = Mathf.Clamp01((float)fighter.HealthPoints.Value / maxHp);
                float ce = Mathf.Clamp01((float)fighter.EnergyPoints.Value / maxCe);
                DrawVital(bounds.x + 12f, bounds.y + 5f, "HP", fighter.HealthPoints.Value, maxHp, hp,
                    hp <= .25f ? CombatVitalsStyle.LowHealth : CombatVitalsStyle.CharacterColor(fighter.Gojo));
                DrawVital(bounds.x + 12f, bounds.y + 48f, "CE", fighter.EnergyPoints.Value, maxCe, ce, CombatVitalsStyle.Energy);
            }
            finally { GUI.matrix = previous; }
        }

        private void DrawAdaptationOverlay(DuelNgoFighter fighter)
        {
            if (fighter == null || !fighter.IsSpawned || fighter.Gojo
                || fighter.Round.Value != DuelNgoFighter.RoundState.Active
                || Event.current.type != EventType.Repaint) return;
            ulong snapshot = fighter.MahoragaAdaptationSnapshot;
            if (!MahoragaAdaptation.SnapshotHasWheel(snapshot)) return;

            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f,
                Screen.height / 720f), .65f, 1.5f);
            Matrix4x4 previous = GUI.matrix;
            try
            {
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity,
                    new Vector3(scale, scale, 1f));
                float x = Screen.width / scale - 352f;
                float y = 16f;
                int observed = 0;
                foreach (var phenomenon in MahoragaAdaptation.DisplayOrder)
                    if (MahoragaAdaptation.UnpackProgress(snapshot, phenomenon,
                        out _, out _, out _)) observed++;
                float panelHeight = 59f + Mathf.Max(1, observed) * 32f;
                FillVitalsRect(new Rect(x, y, 332f, panelHeight), CombatVitalsStyle.Panel);
                var header = vitalsLabel ??= new GUIStyle(GUI.skin.label)
                {
                    fontSize = 16, fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
                string origin = MahoragaAdaptation.SnapshotSummoned(snapshot) ? "SUMMON" : "WHEEL";
                bool paused = MahoragaAdaptation.SnapshotPaused(snapshot);
                GUI.Label(new Rect(x + 12f, y + 6f, 304f, 24f),
                    "ADAPTATION / " + origin + (paused ? "  PAUSED" : ""), header);
                if (observed == 0)
                {
                    GUI.Label(new Rect(x + 12f, y + 32f, 304f, 22f),
                        "AWAITING EXPOSURE", header);
                    return;
                }
                int row = 0;
                foreach (var phenomenon in MahoragaAdaptation.DisplayOrder)
                {
                    if (!MahoragaAdaptation.UnpackProgress(snapshot, phenomenon,
                        out int stage, out int limit, out int remaining)) continue;
                    bool complete = stage == limit;
                    string statusText = complete ? "COMPLETE"
                        : paused ? "PAUSED " + remaining + "s"
                        : "NEXT " + remaining + "s";
                    float py = y + 32f + row * 32f;
                    GUI.Label(new Rect(x + 12f, py, 306f, 22f),
                        $"{MahoragaAdaptation.EnglishName(phenomenon)}  {stage}/{limit}  |  {statusText}",
                        header);
                    float fraction = complete ? 1f
                        : Mathf.Clamp01(1f - remaining / MahoragaAdaptation.StageSeconds);
                    float ratio = (stage + fraction) / limit;
                    FillVitalsRect(new Rect(x + 12f, py + 22f, 306f, 5f),
                        CombatVitalsStyle.Track);
                    if (ratio > 0f)
                        FillVitalsRect(new Rect(x + 12f, py + 22f, 306f * ratio, 5f),
                            complete ? CombatVitalsStyle.Energy : CombatVitalsStyle.LowHealth);
                    row++;
                }
            }
            finally { GUI.matrix = previous; }
        }

        private void DrawVital(float x, float y, string title, int value, int maximum, float ratio, Color color)
        {
            GUI.Label(new Rect(x, y, 296f, 24f), $"{title}   {value:N0} / {maximum:N0}", vitalsLabel);
            FillVitalsRect(new Rect(x, y + 25f, 296f, 12f), CombatVitalsStyle.Track);
            if (ratio > 0f) FillVitalsRect(new Rect(x, y + 25f, 296f * ratio, 12f), color);
        }

        private void OnGUI()
        {
            if (manager == null) return;
            DuelNgoFighter fighter = manager.LocalClient?.PlayerObject?.GetComponent<DuelNgoFighter>();
            bool fighting = manager.IsListening && fighter != null &&
                fighter.Round.Value == DuelNgoFighter.RoundState.Active;
            bool compact = fighting && !expandWhileFighting;
            bool showingResult = fighter != null && IsResult(fighter.Round.Value);
            resultVisible = showingResult;
            resultBounds = ResultLayoutBounds(Screen.width, Screen.height);
            hudBounds = LayoutBounds(Screen.width, Screen.height, compact);
            Styles();
            Paint(hudBounds, new Color32(10, 17, 30, 239));
            Paint(new Rect(hudBounds.x, hudBounds.y, hudBounds.width, 4), new Color32(100, 180, 255, 255));

            GUILayout.BeginArea(hudBounds);
            GUILayout.BeginVertical();
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            GUILayout.Space(10);
            GUILayout.Label("JUJUTSU  DUEL", titleStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label((relayMode ? "ONLINE" : "LAN") + "  /  P" + manager.NetworkConfig.ProtocolVersion, fineStyle);
            GUILayout.Space(10);
            GUILayout.EndHorizontal();

            if (compact) DrawCompact(fighter);
            else DrawRoom(fighter, fighting);
            GUILayout.EndVertical();
            GUILayout.EndArea();
            if (manager.IsListening)
            {
                DrawCombatVitals(fighter);
                DrawAdaptationOverlay(fighter);
            }
            if (showingResult) DrawRoundResult(fighter);
        }

        private void DrawRoundResult(DuelNgoFighter fighter)
        {
            var round = fighter.Round.Value;
            if (!IsResult(round)) return;
            // A modal foreground verdict is only shown after the host has
            // replicated the terminal round state. During an ongoing round,
            // an eliminated player still sees the room's normal HUD.
            Paint(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, .02f, .05f, .54f));
            Paint(resultBounds, new Color32(10, 19, 33, 249));
            Color accent = round == DuelNgoFighter.RoundState.Won
                ? new Color32(125, 199, 255, 255)
                : round == DuelNgoFighter.RoundState.Lost
                    ? new Color32(255, 133, 155, 255) : new Color32(202, 194, 228, 255);
            Paint(new Rect(resultBounds.x, resultBounds.y, resultBounds.width, 5f), accent);
            GUILayout.BeginArea(resultBounds);
            GUILayout.BeginVertical();
            GUILayout.Space(18f);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label("JUJUTSU DUEL / MATCH COMPLETE", sectionStyle);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(10f);
            var outcomeStyle = new GUIStyle(titleStyle)
            {
                fontSize = 44, alignment = TextAnchor.MiddleCenter,
                normal = { textColor = accent }
            };
            GUILayout.Label(ResultTitle(round), outcomeStyle, GUILayout.Height(66f));
            var center = new GUIStyle(stateStyle) { alignment = TextAnchor.MiddleCenter };
            string hero = fighter.Gojo ? "GOJO" : "SUKUNA";
            GUILayout.Label(hero + "  |  " + (round == DuelNgoFighter.RoundState.Won ? "ROUND WINNER"
                : round == DuelNgoFighter.RoundState.Lost ? "ROUND LOST"
                : "NO WINNER"), center, GUILayout.Height(30f));
            GUILayout.Space(10f);
            GUILayout.Label("HP  " + fighter.HealthPoints.Value + "     CE  " +
                fighter.EnergyPoints.Value, center);
            GUILayout.Space(9f);
            GUILayout.Label(manager.IsHost
                ? (slots.Count >= 2 ? "Host can restart with the same connected players."
                    : "At least two connected players are required to restart.")
                : "Waiting for host to start the next round.", center);
            GUILayout.Space(15f);
            GUILayout.BeginHorizontal();
            GUILayout.Space(16f);
            if (manager.IsHost)
            {
                bool previous = GUI.enabled;
                GUI.enabled = !roundActive && slots.Count >= 2 && !manager.ShutdownInProgress;
                if (GUILayout.Button("START NEXT ROUND", actionStyle, GUILayout.Height(44f)))
                    pendingUiAction = LobbyAction.StartRound;
                GUI.enabled = previous;
            }
            else
                GUILayout.Label("HOST CONTROLS NEXT ROUND", center, GUILayout.Height(44f));
            if (GUILayout.Button("LEAVE ROOM", actionStyle, GUILayout.Width(148f), GUILayout.Height(44f)))
                pendingUiAction = LobbyAction.Disconnect;
            GUILayout.Space(16f);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        private void DrawCompact(DuelNgoFighter fighter)
        {
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label((fighter.Gojo ? "GOJO" : "SUKUNA") + " / " + PlayerState(fighter),
                sectionStyle);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label("HP  " + fighter.HealthPoints.Value + "     CE  " + fighter.EnergyPoints.Value,
                stateStyle);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            if (GUILayout.Button("SHOW ROOM DETAILS", actionStyle)) pendingUiAction = LobbyAction.Expand;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();
            GUILayout.Label("Esc: free cursor  /  Click outside panel to aim", fineStyle);
        }

        private void DrawRoom(DuelNgoFighter fighter, bool fighting)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label(joiningEndpoint != null ? "CONNECTING TO HOST"
                : !manager.IsListening ? "CREATE OR JOIN A ROOM"
                : manager.IsHost ? "HOST ROOM" : "CLIENT ROOM", sectionStyle);
            GUILayout.FlexibleSpace();
            if (fighting && GUILayout.Button("MINIMIZE", smallButtonStyle, GUILayout.Width(115)))
                pendingUiAction = LobbyAction.Minimize;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            var previous = stateStyle.normal.textColor;
            stateStyle.normal.textColor = IsStatusError(status)
                ? new Color32(255, 156, 177, 255) : new Color32(207, 226, 241, 255);
            GUILayout.Label(status, stateStyle, GUILayout.MinHeight(32), GUILayout.ExpandWidth(true));
            stateStyle.normal.textColor = previous;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();

            if (relayBusy)
            {
                GUILayout.Space(20);
                GUILayout.Label("Connecting to Unity Relay...", subStyle);
                return;
            }
            if (joiningEndpoint != null)
            {
                GUILayout.Space(20);
                GUILayout.Label(relayMode ? "Waiting for the online host." :
                    "Waiting for UDP connection approval and host response.", subStyle);
                if (GUILayout.Button("CANCEL JOIN", actionStyle))
                    pendingUiAction = LobbyAction.CancelJoin;
                GUILayout.Label(relayMode ? "Use the same game build as the host." :
                    "Both machines must be on the same LAN.", fineStyle);
                return;
            }
            if (!manager.IsListening) DrawJoinForm();
            else DrawConnectedRoom(fighter, fighting);
        }

        private void DrawJoinForm()
        {
            float scrollHeight = Mathf.Max(70f, hudBounds.height - 200f);
            scrollPosition = GUILayout.BeginScrollView(scrollPosition, false, true, GUILayout.Height(scrollHeight));
            relayMode = GUILayout.Toolbar(relayMode ? 1 : 0, RoomModes) == 1;
            GUILayout.Space(12);
            if (relayMode)
            {
                GUILayout.Label("ROOM CODE", sectionStyle);
                GUI.SetNextControlName("NgoRelayCode");
                relayCode = GUILayout.TextField(relayCode, 16, GUILayout.ExpandWidth(true));
                GUILayout.Label("Create a room to get a code, or paste a friend's code to join.", fineStyle);
            }
            else
            {
                GUILayout.Label("HOST ADDRESS / UDP PORT", sectionStyle);
                GUILayout.BeginHorizontal();
                GUILayout.Label("IP:port", fineStyle, GUILayout.Width(52));
                GUI.SetNextControlName("NgoHostIp");
                address = GUILayout.TextField(address, 256, GUILayout.ExpandWidth(true));
                GUILayout.Label("UDP", fineStyle, GUILayout.Width(32));
                portInput = GUILayout.TextField(portInput, 5, GUILayout.Width(63));
                GUILayout.EndHorizontal();
                GUILayout.Label("Paste IP:port from the host or enter a local address.", fineStyle);
            }
            GUILayout.Space(16);
            GUILayout.Label("CHOOSE CHARACTER", sectionStyle);
            characterChoice = (CharacterChoice)GUILayout.SelectionGrid((int)characterChoice,
                CharacterLabels, CharacterLabels.Length);
            GUILayout.Label("Auto alternates Gojo/Sukuna. Duplicates are allowed.", fineStyle);
            if (!relayMode)
            {
                GUILayout.Space(16);
                GUILayout.Label("OPTIONAL NETWORK DELAY TEST", sectionStyle);
                joinDelayChoice = GUILayout.SelectionGrid(joinDelayChoice,
                    JoinDelayLabels, JoinDelayLabels.Length);
                GUILayout.Label("Off for normal games; +40/85/150ms each direction for tests.", fineStyle);
                GUILayout.Space(16);
                GUILayout.Label("1. Create the host room.  2. Copy its LAN address.\n3. Other players join.  4. Host starts at 2+ players.", subStyle);
            }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            if (GUILayout.Button("CREATE ROOM", actionStyle))
                pendingUiAction = relayMode ? LobbyAction.RelayHost : LobbyAction.Host;
            if (GUILayout.Button("JOIN ROOM", actionStyle))
                pendingUiAction = relayMode ? LobbyAction.RelayJoin : LobbyAction.Join;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();
            GUILayout.Label(relayMode ? "PRIVATE ROOM / INVITE BY CODE" : "PRIVATE LAN", fineStyle);
        }

        private void DrawConnectedRoom(DuelNgoFighter fighter, bool fighting)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label("PLAYERS  " + (manager.IsHost ? slots.Count
                : manager.SpawnManager?.PlayerObjects.Count ?? 0) + "/" + maxPlayers, sectionStyle);
            GUILayout.EndHorizontal();
            float scrollHeight = Mathf.Max(70f, hudBounds.height - (manager.IsHost ? 236f : 213f));
            scrollPosition = GUILayout.BeginScrollView(scrollPosition, false, true, GUILayout.Height(scrollHeight));
            DrawRoster();
            GUILayout.Space(10);
            if (fighter != null)
            {
                GUILayout.Label("YOUR FIGHTER: " + (fighter.Gojo ? "GOJO" : "SUKUNA")
                    + " / " + PlayerState(fighter), sectionStyle);
                if (!manager.IsServer)
                    GUILayout.Label("RTT: " + (lastRttMs > 0 ? lastRttMs + "ms" : "measuring")
                        + " / test delay: +" + activeJoinDelayMs + "ms per direction", fineStyle);
            }
            if (manager.IsHost && !roundActive)
            {
                GUILayout.Space(10);
                DrawHostInvite();
            }
            else if (!manager.IsHost && !fighting)
                GUILayout.Label("Waiting for host to start the round.", subStyle);
            GUILayout.Space(12);
            showNetwork = GUILayout.Toggle(showNetwork, "NETWORK / COMBAT DETAILS", GUI.skin.button);
            if (showNetwork) DrawNetworkDetails(fighter);
            showControls = GUILayout.Toggle(showControls, "CONTROLS REFERENCE", GUI.skin.button);
            if (showControls) DrawControls();
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            if (manager.IsHost && !roundActive)
            {
                bool old = GUI.enabled;
                GUI.enabled = slots.Count >= 2 && !manager.ShutdownInProgress;
                if (GUILayout.Button(roundNumber == 0 ? "START ROUND" : "NEXT ROUND", actionStyle))
                    pendingUiAction = LobbyAction.StartRound;
                GUI.enabled = old;
            }
            else if (fighting)
            {
                if (GUILayout.Button("MINIMIZE", actionStyle)) pendingUiAction = LobbyAction.Minimize;
            }
            else GUILayout.Label("WAITING FOR HOST / NEXT ROUND", fineStyle);
            if (GUILayout.Button("DISCONNECT", actionStyle, GUILayout.Width(130)))
                pendingUiAction = LobbyAction.Disconnect;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();
            GUILayout.Label(relayMode ? "PRIVATE ONLINE ROOM / SHARE THE CODE" : "FRIENDS-ONLY LAN", fineStyle);
        }

        private void DrawRoster()
        {
            var collection = manager.SpawnManager?.PlayerObjects;
            if (collection == null || collection.Count == 0)
            {
                GUILayout.Label("Waiting for players to spawn...", fineStyle);
                return;
            }
            uiRoster.Clear();
            foreach (NetworkObject item in collection)
                if (item != null && item.IsSpawned && item.TryGetComponent(out DuelNgoFighter f))
                    uiRoster.Add(f);
            uiRoster.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
            for (int i = 0; i < uiRoster.Count && i < maxPlayers; i++)
            {
                DuelNgoFighter f = uiRoster[i];
                GUILayout.BeginHorizontal(GUI.skin.box);
                GUILayout.Label((i + 1).ToString("00") + (f.IsOwner ? " [YOU]" : ""),
                    fineStyle, GUILayout.Width(92));
                GUILayout.Label(f.Gojo ? "GOJO" : "SUKUNA", sectionStyle, GUILayout.Width(85));
                GUILayout.Label(PlayerState(f), fineStyle);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("CONNECTED does not mean READY. Host starts manually.", fineStyle);
        }

        private void DrawNetworkDetails(DuelNgoFighter local)
        {
            if (local == null) return;
            if (local.HasMovementPrediction)
                GUILayout.Label("Prediction " + (PredictLocalMovement ? "ON" : "OFF") + " (F2)", fineStyle);
            if (local.CastingDomain) GUILayout.Label("Domain expanding", fineStyle);
            if (local.Locked) GUILayout.Label("Domain lock: actions blocked", fineStyle);
            if (local.BurnoutSeconds > 0) GUILayout.Label("Burnout " + local.BurnoutSeconds + "s", fineStyle);
            if (local.DomainLocked) GUILayout.Label("Domain expansion unavailable", fineStyle);
            GUILayout.Label("Healing output " + local.HealingOutput + "% / repairs " + local.BrainRepairs + "/3", fineStyle);
            foreach (NetworkObject o in manager.SpawnManager?.PlayerObjects ?? Array.Empty<NetworkObject>())
            {
                if (o == null || !o.TryGetComponent(out DuelNgoFighter f)) continue;
                GUILayout.Label((f.IsOwner ? "YOU " : "") + (f.Gojo ? "Gojo " : "Sukuna ")
                    + f.OwnerClientId + " HP:" + f.HealthPoints.Value + " CE:" + f.EnergyPoints.Value,
                    fineStyle);
                if (f.SummonHealth > 0) GUILayout.Label("Mahoraga HP " + f.SummonHealth, fineStyle);
                if (f.BorrowedWheelStatus.Length > 0) GUILayout.Label("Wheel " + f.BorrowedWheelStatus, fineStyle);
                if (!local.ClashesWith(f)) continue;
                GUILayout.Label("Domain clash: overlapping sure-hit cancels", fineStyle);
                if (local.ClosedDomain != f.ClosedDomain)
                    GUILayout.Label(DuelDomain.ClashLabel(local.ClosedDomain ? local.ClashProgress.Value : f.ClashProgress.Value,
                        local.ClosedDomain ? f.ClashProgress.Value : local.ClashProgress.Value), fineStyle);
            }
        }

        private void DrawControls()
        {
            GUILayout.Label("WASD move / Mouse aim / Space up / Alt down / V dash", fineStyle);
            GUILayout.Label("Wheel zoom / Esc release cursor / F2 prediction", fineStyle);
            GUILayout.Label("Q/E spells / F fusion or Mahoraga / N wheel", fineStyle);
            GUILayout.Label("C defense / G domain / H simple domain", fineStyle);
            GUILayout.Label("R heal / B repair / X chase Ao / Shift+Wheel range", fineStyle);
            GUILayout.Label("LMB combo / RMB infused strike / Black Flash", fineStyle);
        }

        private void DrawHostInvite()
        {
            if (relayMode && !string.IsNullOrEmpty(relayInvite))
            {
                GUILayout.Label("SHARE ROOM CODE", sectionStyle);
                GUILayout.Label(relayInvite, stateStyle);
                if (GUILayout.Button(inviteCopied ? "COPIED" : "COPY CODE", smallButtonStyle))
                {
                    GUIUtility.systemCopyBuffer = relayInvite;
                    inviteCopied = true;
                }
                return;
            }
            if (hostAddresses == null || hostAddresses.Count == 0)
            {
                GUILayout.Label("No private LAN IPv4 detected. Same PC: " +
                    FormatEndpoint("127.0.0.1", port), fineStyle);
                if (GUILayout.Button("REFRESH ADAPTERS", smallButtonStyle)) pendingUiAction = LobbyAction.RefreshAdapters;
                return;
            }
            int index = Mathf.Clamp(hostAddressIndex, 0, hostAddresses.Count - 1);
            var entry = hostAddresses[index];
            string invite = FormatEndpoint(entry.Address, port);
            GUILayout.Label("SHARE LAN ADDRESS", sectionStyle);
            GUILayout.Label(invite, stateStyle);
            GUILayout.Label("Adapter: " + entry.Adapter, fineStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(inviteCopied ? "COPIED" : "COPY INVITE", smallButtonStyle))
            {
                GUIUtility.systemCopyBuffer = invite;
                inviteCopied = true;
            }
            if (hostAddresses.Count > 1 && GUILayout.Button("NEXT ADAPTER", smallButtonStyle))
            {
                hostAddressIndex = (index + 1) % hostAddresses.Count;
                inviteCopied = false;
            }
            if (GUILayout.Button("REFRESH", smallButtonStyle)) pendingUiAction = LobbyAction.RefreshAdapters;
            GUILayout.EndHorizontal();
        }

        private void RefreshHostAddresses()
        {
            hostAddresses = FindHostAddresses();
            hostAddressIndex = 0;
            inviteCopied = false;
        }

        private void QueueCityState(int id)
        {
            if (manager == null || !manager.IsServer || !manager.IsListening || manager.ShutdownInProgress) return;
            foreach (SortedSet<int> pending in pendingCity.Values)
            {
                if (id == -1) pending.Clear();
                pending.Add(id);
            }
        }

        private void SendPendingCityState()
        {
            if (cityBreach == null || !manager.IsListening || manager.ShutdownInProgress
                || pendingCity.Count == 0 || Time.unscaledTime < nextCitySendAt) return;
            nextCitySendAt = Time.unscaledTime + CitySendInterval;

            // Coalesce multiple edits to a structure and bound each peer's reliable send burst.
            foreach (var entry in pendingCity)
            {
                SortedSet<int> pending = entry.Value;
                for (int sent = 0; sent < CityMessagesPerSend && pending.Count != 0; sent++)
                {
                    int id = pending.Min;
                    pending.Remove(id);
                    byte[] state = cityBreach.State(id);
                    if (id == -1 || state != null) SendCityState(entry.Key, id, state);
                }
            }
        }

        private void SendCityState(ulong client, int id, byte[] bits)
        {
            using var writer = new FastBufferWriter(sizeof(int) + (bits?.Length ?? 0), Allocator.Temp);
            writer.WriteValueSafe(id);
            if (bits != null && bits.Length != 0) writer.WriteBytesSafe(bits);
            manager.CustomMessagingManager.SendNamedMessage(
                CityStateMessage, client, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        private void ReceiveCityState(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || manager.IsServer || cityBreach == null
                || !reader.TryBeginRead(sizeof(int))) return;
            reader.ReadValue(out int id);
            if (id == -1 && reader.Position == reader.Length)
            {
                cityBreach.Restore();
                return;
            }
            int length = reader.Length - reader.Position;
            if (!cityBreach.AcceptsState(id, length)) return;
            byte[] state = length == 0 ? Array.Empty<byte>() : new byte[length];
            if (length != 0) reader.ReadBytesSafe(ref state, length);
            cityBreach.ApplyState(id, state);
        }

        private void OnDestroy()
        {
            resultVisible = false;
            if (cityBreach != null) cityBreach.Changed -= QueueCityState;
            if (manager == null) return;
            manager.CustomMessagingManager?.UnregisterNamedMessageHandler(CityStateMessage);
            manager.ConnectionApprovalCallback -= ApproveClient;
            manager.OnClientConnectedCallback -= Connected;
            manager.OnClientDisconnectCallback -= Disconnected;
        }
    }
}
