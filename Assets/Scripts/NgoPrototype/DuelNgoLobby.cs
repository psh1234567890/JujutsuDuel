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
            manager = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.ConnectionApproval = true;
            manager.NetworkConfig.EnableSceneManagement = false;
            manager.NetworkConfig.TickRate = 30;
            manager.NetworkConfig.ProtocolVersion = 42;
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
            if (manager.IsListening || manager.ShutdownInProgress) return;
            if (!TryReadPort(portInput, out ushort requestedPort))
            {
                status = "Enter a UDP port from 1024 to 65535.";
                return;
            }
            RegisterPrefabs();
            if (!registered) return;
            joiningEndpoint = null;
            cancelingJoin = false;
            activeJoinDelayMs = 0;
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
            transport.SetConnectionData("127.0.0.1", requestedPort, "0.0.0.0");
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

        public void StartClient()
        {
            if (manager.IsListening || manager.ShutdownInProgress) return;
            RegisterPrefabs();
            if (!registered) return;
            if (!TryReadEndpoint(address, portInput, out string host, out ushort requestedPort, out string error))
            {
                status = error;
                return;
            }
            SetConnectionChoice();
            // A stale address should return to the LAN menu promptly.
            transport.ConnectTimeoutMS = 1000;
            transport.MaxConnectAttempts = 8;
            transport.SetConnectionData(host, requestedPort);
            port = transport.ConnectionData.Port;
            portInput = port.ToString(CultureInfo.InvariantCulture);
            address = transport.ConnectionData.Address;
            string endpoint = FormatEndpoint(address, port);
            joiningEndpoint = endpoint;
            cancelingJoin = false;
            activeJoinDelayMs = JoinDelaysMs[joinDelayChoice];
            lastRttMs = 0;
            nextRttSampleAt = 0f;
            status = "Connecting to " + joiningEndpoint;
            cityBreach?.Restore();
            if (!DuelNgoClientDelayDriver.StartClient(manager, activeJoinDelayMs))
            {
                status = "Could not start the connection to " + endpoint + ".";
                joiningEndpoint = null;
            }
            else manager.CustomMessagingManager.RegisterNamedMessageHandler(CityStateMessage, ReceiveCityState);
            Debug.Log("[NGO LAN] " + status);
            if (activeJoinDelayMs > 0) Debug.Log("[NGO LAN] JOIN_TEST_DELAY ms_each_way=" + activeJoinDelayMs);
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

        private static readonly Rect HudBounds = new Rect(15, 15, 420, 485);

        internal static bool BlocksPointer(Vector2 pointer) =>
            HudBounds.Contains(new Vector2(pointer.x, Screen.height - pointer.y));

        private void OnGUI()
        {
            if (manager == null) return;
            var players = manager.SpawnManager?.PlayerObjects ?? Array.Empty<NetworkObject>();
            var style = new GUIStyle(GUI.skin.box);
            style.fontSize = 14;
            style.alignment = TextAnchor.UpperLeft;
            GUILayout.BeginArea(HudBounds, style);
            GUILayout.Label("JUJUTSU DUEL - LAN / Protocol " + manager.NetworkConfig.ProtocolVersion);
            GUILayout.Label("Status: " + status, new GUIStyle(GUI.skin.label) { wordWrap = true });
            GUILayout.Label("Clients: " + players.Count + " / " + maxPlayers);

            if (!manager.IsListening)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Host IP:port", GUILayout.Width(80));
                address = GUILayout.TextField(address, 256, GUILayout.Width(210));
                GUILayout.Label("UDP");
                portInput = GUILayout.TextField(portInput, 5, GUILayout.Width(55));
                GUILayout.EndHorizontal();
                GUILayout.Label("Character");
                characterChoice = (CharacterChoice)GUILayout.SelectionGrid((int)characterChoice,
                    CharacterLabels, CharacterLabels.Length);
                GUILayout.Label("Join test delay per direction");
                joinDelayChoice = GUILayout.SelectionGrid(joinDelayChoice, JoinDelayLabels, JoinDelayLabels.Length);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Host")) StartHost();
                if (GUILayout.Button("Join")) StartClient();
                GUILayout.EndHorizontal();
            }
            else if (joiningEndpoint != null)
            {
                if (GUILayout.Button("Cancel Join"))
                {
                    cancelingJoin = true;
                    status = "Join canceled.";
                    manager.Shutdown();
                }
            }
            else
            {
                if (GUILayout.Button("Disconnect")) manager.Shutdown();
                var localFighter = manager.LocalClient?.PlayerObject?.GetComponent<DuelNgoFighter>();
                var round = localFighter != null ? localFighter.Round.Value : DuelNgoFighter.RoundState.Waiting;
                GUILayout.Label(round switch
                {
                    DuelNgoFighter.RoundState.Active when localFighter.HealthPoints.Value <= 0 =>
                        "Eliminated. Round still in progress",
                    DuelNgoFighter.RoundState.Active => "Round in progress",
                    DuelNgoFighter.RoundState.Won => "You win",
                    DuelNgoFighter.RoundState.Lost => "You lost",
                    DuelNgoFighter.RoundState.Draw => "Draw",
                    _ => manager.IsHost && slots.Count < 2 ? "Waiting for at least two players"
                        : "Waiting for host to start a round"
                });
                if (manager.IsHost && !roundActive && slots.Count >= 2 &&
                    GUILayout.Button(roundNumber == 0 ? "Start Round" : "Start Next Round"))
                    StartRound();
                if (manager.IsHost && !roundActive) DrawHostInvite();
                if (localFighter != null)
                {
                    if (!manager.IsServer)
                    {
                        string latency = lastRttMs > 0 ? lastRttMs + " ms" : "measuring";
                        string delay = activeJoinDelayMs > 0 ? "  |  Test +" + activeJoinDelayMs + " ms each way" : "";
                        GUILayout.Label("RTT: " + latency + delay);
                    }
                    if (localFighter.HasMovementPrediction)
                        GUILayout.Label("Movement prediction: " + (PredictLocalMovement ? "ON" : "OFF") + "  (F2)");
                    if (localFighter.CastingDomain) GUILayout.Label("영역 전개 중");
                    else if (localFighter.Locked) GUILayout.Label("무량공처 · 행동 불가");
                    foreach (NetworkObject player in players)
                    {
                        if (player == null || !player.TryGetComponent(out DuelNgoFighter other)
                            || !localFighter.ClashesWith(other)) continue;
                        GUILayout.Label("영역 충돌 · 겹친 구역 필중 상쇄");
                        if (localFighter.ClosedDomain != other.ClosedDomain)
                        {
                            var gojo = localFighter.ClosedDomain ? localFighter : other;
                            var sukuna = localFighter.ClosedDomain ? other : localFighter;
                            GUILayout.Label(DuelDomain.ClashLabel(gojo.ClashProgress.Value, sukuna.ClashProgress.Value));
                        }
                        break;
                    }
                    Vector3 observer = localFighter.PresentationPosition + Vector3.up;
                    int? shrineBoundary = null;
                    foreach (NetworkObject player in players)
                    {
                        if (player == null) continue;
                        int? offset = player.GetComponent<DuelNgoFighter>()?.ShrineBoundary(observer);
                        if (offset.HasValue && (!shrineBoundary.HasValue || offset.Value > shrineBoundary.Value))
                            shrineBoundary = offset;
                    }
                    if (shrineBoundary.HasValue) GUILayout.Label(DuelDomain.ShrineBoundaryLabel(shrineBoundary.Value));
                    if (localFighter.BurnoutSeconds > 0) GUILayout.Label($"술식 소진 {localFighter.BurnoutSeconds}초");
                    if (localFighter.DomainLocked) GUILayout.Label("영역전개 불가");
                    if (round == DuelNgoFighter.RoundState.Active)
                        GUILayout.Label($"반전술식 {localFighter.HealingOutput}% · 뇌 수복 {localFighter.BrainRepairs}/3");
                    if (localFighter.HeldRange > 0f) GUILayout.Label($"Ao / Aka range: {localFighter.HeldRange:0} m");
                }
                // All peers should see the same authoritative health and energy,
                // not only the local player's HUD. Useful for LAN parity testing.
                foreach (NetworkObject player in players)
                {
                    if (player == null || !player.TryGetComponent(out DuelNgoFighter fighter) || !fighter.IsSpawned) continue;
                    GUILayout.Label((fighter.IsOwner ? "[You] " : "") +
                        (fighter.Gojo ? "Gojo " : "Sukuna ") + fighter.OwnerClientId +
                        "  HP: " + fighter.HealthPoints.Value +
                        "  Energy: " + fighter.EnergyPoints.Value +
                        (fighter.Defending ? fighter.Gojo ? "  무하한" : "  영역전연" : "") +
                        (fighter.SimpleIntegrity > 0 ? "  간이영역 " + fighter.SimpleIntegrity + "%" : "") +
                        (fighter.SummonHealth > 0 ? "  마허라 HP " + fighter.SummonHealth : "") +
                        (fighter.BlackFlashCount > 0 ? "  흑섬 " + fighter.BlackFlashCount : ""));
                    string wheelStatus = fighter.BorrowedWheelStatus;
                    if (wheelStatus.Length != 0) GUILayout.Label("  법진  " + wheelStatus);
                }
            }

            GUILayout.Label("WASD move | Mouse look | SPACE up | ALT down | V dash");
            GUILayout.Label("Wheel zoom / first person | Esc frees cursor");
            GUILayout.Label("Click outside the panel to resume mouse look");
            GUILayout.Label("Q/E spells | F fusion / Mahoraga | N Sukuna wheel");
            GUILayout.Label("C defense | G domain");
            GUILayout.Label("Gojo: H simple domain | X chase Ao");
            GUILayout.Label("R heal | B repair burnout | Shift + wheel range");
            GUILayout.Label("LMB combo | RMB during strike: energy infusion / Black Flash");
            GUILayout.Label("LAN ONLY - prototype, not for public hosting");
            GUILayout.EndArea();
        }

        private void DrawHostInvite()
        {
            if (hostAddresses == null || hostAddresses.Count == 0)
            {
                GUILayout.Label("No private LAN IPv4 found. Same PC: " + FormatEndpoint("127.0.0.1", port));
                if (GUILayout.Button("Refresh Adapters")) RefreshHostAddresses();
                return;
            }
            var entry = hostAddresses[hostAddressIndex];
            string invite = FormatEndpoint(entry.Address, port);
            GUILayout.Label("Invite: " + invite + " (" + entry.Adapter + ")");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(inviteCopied ? "Copied" : "Copy Invite"))
            {
                GUIUtility.systemCopyBuffer = invite;
                inviteCopied = true;
            }
            if (hostAddresses.Count > 1 && GUILayout.Button("Next Adapter"))
            {
                hostAddressIndex = (hostAddressIndex + 1) % hostAddresses.Count;
                inviteCopied = false;
            }
            if (GUILayout.Button("Refresh Adapters")) RefreshHostAddresses();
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
            if (cityBreach != null) cityBreach.Changed -= QueueCityState;
            if (manager == null) return;
            manager.CustomMessagingManager?.UnregisterNamedMessageHandler(CityStateMessage);
            manager.ConnectionApprovalCallback -= ApproveClient;
            manager.OnClientConnectedCallback -= Connected;
            manager.OnClientDisconnectCallback -= Disconnected;
        }
    }
}
