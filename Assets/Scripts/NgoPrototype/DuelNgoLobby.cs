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
        internal const string ArenaScene = "Assets/Scenes/NgoPrototype/NgoFriendsArena.unity";
        public Font UiFont;

        private enum CharacterChoice : byte
        {
            Automatic,
            Gojo,
            Sukuna
        }

        private static readonly string[] RoomModes = { "LAN", "ONLINE CODE" };
        private static readonly string[] KoreanRoomModes = { "LAN", "온라인 코드" };
        private static readonly string[] CharacterLabels = { "Auto", "Gojo", "Sukuna" };
        private static readonly string[] KoreanCharacterLabels = { "자동", "고죠", "스쿠나" };
        private static readonly int[] JoinDelaysMs = { 0, 40, 85, 150 };
        private static readonly string[] JoinDelayLabels = { "Off", "40 ms", "85 ms", "150 ms" };
        private static readonly string[] KoreanJoinDelayLabels = { "끄기", "40 ms", "85 ms", "150 ms" };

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
        private (string Korean, string English) status = ("접속 대기", "Idle");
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
            DuelGuiLanguage.UseBundledFont(UiFont);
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
#if DEVELOPMENT_BUILD
            JujutsuDuel.Diagnostics.DuelNgoCombatVerification.StartIfRequested(this);
#endif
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
                        status = ("--ngo-delay-ms에는 0, 40, 85, 150 중 하나를 입력하세요.", "Use --ngo-delay-ms=0, 40, 85 or 150.");
                        Debug.LogWarning("[NGO LAN] " + status.English);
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
                            status = ("--ngo-character에는 auto, gojo, sukuna 중 하나를 입력하세요.", "Use --ngo-character=auto, gojo or sukuna");
                            Debug.LogWarning("[NGO LAN] " + status.English);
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
                status = ("플레이어 프리팹을 찾을 수 없어요.", "Missing generated NGO player prefabs");
                return;
            }
            if (!GojoPlayerPrefab.TryGetComponent(out NetworkObject _) ||
                !SukunaPlayerPrefab.TryGetComponent(out NetworkObject _))
            {
                status = ("플레이어 프리팹에 NetworkObject가 없어요.", "Player prefab is missing NetworkObject");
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
                status = ("UDP 포트는 1024부터 65535 사이로 입력하세요.", "Enter a UDP port from 1024 to 65535.");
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
                status = ($"방 열림 / UDP {port}", "Host listening: UDP " + port);
                RefreshHostAddresses();
                if (hostAddresses.Count > 0)
                    Debug.Log("[NGO LAN] INVITE " + FormatEndpoint(hostAddresses[0].Address, port));
            }
            else status = ($"UDP {port} 포트를 열 수 없어요. 다른 포트로 시도해 보세요.", "Could not open UDP " + port + ". Try another port if it is in use.");
            Debug.Log("[NGO LAN] " + status.English);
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
            if (!TryReadEndpoint(address, portInput, out string host, out ushort requestedPort, out var error))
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
                status = ($"{endpoint}에 연결을 시작할 수 없어요.", "Could not start the connection to " + endpoint + ".");
                joiningEndpoint = null;
            }
            else manager.CustomMessagingManager.RegisterNamedMessageHandler(CityStateMessage, ReceiveCityState);
            Debug.Log("[NGO LAN] " + status.English);
            if (activeJoinDelayMs > 0) Debug.Log("[NGO LAN] JOIN_TEST_DELAY ms_each_way=" + activeJoinDelayMs);
        }

        private void PrepareClientJoin(string endpoint, int joinDelay)
        {
            joiningEndpoint = endpoint;
            cancelingJoin = false;
            activeJoinDelayMs = joinDelay;
            lastRttMs = 0;
            nextRttSampleAt = 0f;
            status = (relayMode ? "온라인 방에 연결 중" : $"{endpoint}에 연결 중", "Connecting to " + endpoint);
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
                status = ("방장이 보낸 참가 코드를 입력하세요.", "Enter the host's room code.");
                return;
            }
            RegisterPrefabs();
            if (!registered) return;

            relayBusy = true;
            status = host ? ("온라인 방 생성 중…", "Creating an online room...")
                : ("참가 코드를 확인하는 중…", "Checking the room code...");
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
                        status = ("온라인 방을 열 수 없어요.", "Could not start the online room.");
                        return;
                    }
                    relayInvite = invite;
                    status = ("온라인 방을 열었어요.", "Online room ready.");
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
                        status = ("온라인 연결을 시작할 수 없어요.", "Could not start the online connection.");
                        joiningEndpoint = null;
                        return;
                    }
                    manager.CustomMessagingManager.RegisterNamedMessageHandler(CityStateMessage, ReceiveCityState);
                }
            }
            catch (Exception error)
            {
                if (this == null) return;
                status = host
                    ? ("온라인 방을 만들 수 없어요. 인터넷 연결을 확인하세요.",
                        "Could not create the online room. Check the internet connection.")
                    : ("방에 참가할 수 없어요. 참가 코드와 인터넷 연결을 확인하세요.",
                        "Could not join. Check the room code and internet connection.");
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
            out string host, out ushort resultPort, out (string Korean, string English) error)
        {
            host = value.Trim();
            resultPort = 0;
            error = ("방장의 IP:포트를 붙여넣거나 주소를 입력하세요.", "Paste the host's IP:port or enter a host address.");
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
            error = ("UDP 포트는 1024부터 65535 사이로 입력하세요.", "Enter a UDP port from 1024 to 65535.");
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
                status = ($"방에 연결됐어요 (참가자 {clientId}).", "Connected to host (client " + clientId + ")");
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
            status = ($"접속 인원 {slots.Count}/{maxPlayers}", "Connected players: " + slots.Count + "/" + maxPlayers);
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
            if (manager.IsServer) status = ($"접속 인원 {slots.Count}/{maxPlayers}", "Connected players: " + slots.Count + "/" + maxPlayers);
            else if (joiningEndpoint != null)
            {
                status = cancelingJoin ? ("접속을 취소했어요.", "Join canceled.")
                    : relayMode
                        ? ("온라인 방에 참가할 수 없어요. 코드, 방장 상태, 게임 버전을 확인하세요.",
                            "Could not join the online room. Check the code, host and game version.")
                        : ($"{joiningEndpoint}에 접속할 수 없어요. 방장 상태와 네트워크를 확인하세요.",
                            $"Could not join {joiningEndpoint}. Check the host, same Wi-Fi and game build.");
                string reason = manager.DisconnectReason;
                if (!cancelingJoin && !string.IsNullOrWhiteSpace(reason))
                {
                    status.English += "\n" + reason;
                    string koreanReason = TranslateDisconnectReason(reason);
                    if (koreanReason.Length != 0) status.Korean += "\n" + koreanReason;
                    Debug.Log("[NGO LAN] Disconnect detail: " + reason);
                }
                joiningEndpoint = null;
                cancelingJoin = false;
                Debug.Log("[NGO LAN] " + status.English);
            }
            else
            {
                string reason = manager.DisconnectReason;
                string koreanReason = TranslateDisconnectReason(reason);
                status = (koreanReason.Length == 0 ? "연결이 종료됐어요." : koreanReason,
                    string.IsNullOrEmpty(reason) ? "Disconnected" : reason);
            }
            if (clientId == manager.LocalClientId) cityBreach?.Restore();
            Debug.Log("[NGO LAN] LEAVE id=" + clientId);
        }

        private static string TranslateDisconnectReason(string reason)
        {
            if (reason?.StartsWith("Room full", StringComparison.Ordinal) == true)
                return "방 인원이 가득 찼어요.";
            return reason switch
            {
                "Round in progress. Join after it ends." => "라운드가 진행 중이에요. 끝난 뒤 다시 참가하세요.",
                "Invalid character choice" => "캐릭터 선택을 확인하세요.",
                _ => string.Empty
            };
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

        internal static string ResultTitle(DuelNgoFighter.RoundState round, bool korean = false) => round switch
        {
            DuelNgoFighter.RoundState.Won => korean ? "승리" : "VICTORY",
            DuelNgoFighter.RoundState.Lost => korean ? "패배" : "DEFEAT",
            DuelNgoFighter.RoundState.Draw => korean ? "무승부" : "DRAW",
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
            Expand, Minimize, RefreshAdapters, ToggleLanguage, MainMenu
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
                    status = ("접속을 취소했어요.", "Join canceled.");
                    if (manager.IsListening) manager.Shutdown();
                    else joiningEndpoint = null;
                    break;
                case LobbyAction.Disconnect:
                    manager.Shutdown();
                    status = ("연결이 종료됐어요.", "Disconnected");
                    relayInvite = null;
                    expandWhileFighting = false;
                    break;
                case LobbyAction.StartRound: StartRound(); break;
                case LobbyAction.Expand: expandWhileFighting = true; break;
                case LobbyAction.Minimize: expandWhileFighting = false; break;
                case LobbyAction.RefreshAdapters: RefreshHostAddresses(); break;
                case LobbyAction.ToggleLanguage: DuelGuiLanguage.SetKorean(!DuelGuiLanguage.Korean); break;
                case LobbyAction.MainMenu: TryReturnToMainMenu(); break;
            }
        }

        internal bool TryReturnToMainMenu()
        {
            if (relayBusy || manager.IsListening || manager.ShutdownInProgress ||
                !Application.CanStreamedLevelBeLoaded(LocalDuelMenu.SelectionScene)) return false;
            Destroy(gameObject);
            SceneManager.LoadSceneAsync(LocalDuelMenu.SelectionScene);
            return true;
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
            titleStyle = new GUIStyle(GUI.skin.label) { font = DuelGuiLanguage.KoreanFont, fontSize = 22, fontStyle = FontStyle.Bold,
                normal = { textColor = new Color32(239, 245, 255, 255) } };
            subStyle = new GUIStyle(GUI.skin.label) { font = DuelGuiLanguage.KoreanFont, fontSize = 14, wordWrap = true,
                normal = { textColor = new Color32(180, 196, 216, 255) } };
            sectionStyle = new GUIStyle(GUI.skin.label) { font = DuelGuiLanguage.KoreanFont, fontSize = 16, fontStyle = FontStyle.Bold,
                normal = { textColor = new Color32(140, 199, 255, 255) } };
            stateStyle = new GUIStyle(GUI.skin.label) { font = DuelGuiLanguage.KoreanFont, fontSize = 14, wordWrap = true,
                normal = { textColor = new Color32(235, 243, 252, 255) } };
            fineStyle = new GUIStyle(subStyle) { fontSize = 13 };
            actionStyle = new GUIStyle(GUI.skin.button) { font = DuelGuiLanguage.KoreanFont, fixedHeight = 40, fontSize = 15 };
            smallButtonStyle = new GUIStyle(GUI.skin.button) { font = DuelGuiLanguage.KoreanFont, fixedHeight = 30, fontSize = 13 };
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

        private static string L(string korean, string english) => DuelGuiLanguage.Korean ? korean : english;

        private static string CharacterName(bool gojo) => gojo ? L("고죠", "GOJO") : L("스쿠나", "SUKUNA");

        private static string PlayerState(DuelNgoFighter fighter)
        {
            if (fighter == null) return L("접속 중", "CONNECTING");
            return fighter.Round.Value switch
            {
                DuelNgoFighter.RoundState.Active when fighter.HealthPoints.Value <= 0 => L("탈락", "ELIMINATED"),
                DuelNgoFighter.RoundState.Active => L("대전 중", "FIGHTING"),
                DuelNgoFighter.RoundState.Won => L("승리", "WINNER"),
                DuelNgoFighter.RoundState.Lost => L("패배", "DEFEATED"),
                DuelNgoFighter.RoundState.Draw => L("무승부", "DRAW"),
                _ => L("접속 완료", "CONNECTED")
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
                vitalsLabel ??= new GUIStyle(GUI.skin.label) { font = DuelGuiLanguage.KoreanFont, fontSize = 16, fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white } };
                FillVitalsRect(bounds, CombatVitalsStyle.Panel);
                int maxHp = fighter.Gojo ? DuelTechniqueRecovery.GojoMaximumHealth : DuelTechniqueRecovery.SukunaMaximumHealth;
                int maxCe = fighter.Gojo ? 1000 : 4000;
                float hp = Mathf.Clamp01((float)fighter.HealthPoints.Value / maxHp);
                float ce = Mathf.Clamp01((float)fighter.EnergyPoints.Value / maxCe);
                DrawVital(bounds.x + 12f, bounds.y + 5f, L("체력", "HP"), fighter.HealthPoints.Value, maxHp, hp,
                    hp <= .25f ? CombatVitalsStyle.LowHealth : CombatVitalsStyle.CharacterColor(fighter.Gojo));
                DrawVital(bounds.x + 12f, bounds.y + 48f, L("주력", "CE"), fighter.EnergyPoints.Value, maxCe, ce, CombatVitalsStyle.Energy);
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
                    font = DuelGuiLanguage.KoreanFont,
                    fontSize = 16, fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
                string origin = MahoragaAdaptation.SnapshotSummoned(snapshot) ? L("소환", "SUMMON") : L("법진", "WHEEL");
                bool paused = MahoragaAdaptation.SnapshotPaused(snapshot);
                GUI.Label(new Rect(x + 12f, y + 6f, 304f, 24f),
                    L("적응 / ", "ADAPTATION / ") + origin + (paused ? L("  일시정지", "  PAUSED") : ""), header);
                if (observed == 0)
                {
                    GUI.Label(new Rect(x + 12f, y + 32f, 304f, 22f),
                        L("적응 대상 대기 중", "AWAITING EXPOSURE"), header);
                    return;
                }
                int row = 0;
                foreach (var phenomenon in MahoragaAdaptation.DisplayOrder)
                {
                    if (!MahoragaAdaptation.UnpackProgress(snapshot, phenomenon,
                        out int stage, out int limit, out int remaining)) continue;
                    bool complete = stage == limit;
                    string statusText = complete ? L("완료", "COMPLETE")
                        : paused ? L($"일시정지 {remaining}초", $"PAUSED {remaining}s")
                        : L($"다음 단계 {remaining}초", $"NEXT {remaining}s");
                    float py = y + 32f + row * 32f;
                    GUI.Label(new Rect(x + 12f, py, 306f, 22f),
                        $"{L(MahoragaAdaptation.DisplayName(phenomenon), MahoragaAdaptation.EnglishName(phenomenon))}  {stage}/{limit}  |  {statusText}",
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
            GUILayout.Label((relayMode ? L("온라인", "ONLINE") : "LAN") + "  /  P" + manager.NetworkConfig.ProtocolVersion, fineStyle);
            if (!compact && !showingResult &&
                GUILayout.Button(L("English", "한국어"), smallButtonStyle, GUILayout.Width(85f)))
                pendingUiAction = LobbyAction.ToggleLanguage;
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
            GUILayout.Label(L("주술 대전 / 경기 종료", "JUJUTSU DUEL / MATCH COMPLETE"), sectionStyle);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(10f);
            var outcomeStyle = new GUIStyle(titleStyle)
            {
                fontSize = 44, alignment = TextAnchor.MiddleCenter,
                normal = { textColor = accent }
            };
            GUILayout.Label(ResultTitle(round, DuelGuiLanguage.Korean), outcomeStyle, GUILayout.Height(66f));
            var center = new GUIStyle(stateStyle) { alignment = TextAnchor.MiddleCenter };
            string hero = CharacterName(fighter.Gojo);
            GUILayout.Label(hero + "  |  " + (round == DuelNgoFighter.RoundState.Won ? L("라운드 승리", "ROUND WINNER")
                : round == DuelNgoFighter.RoundState.Lost ? L("라운드 패배", "ROUND LOST")
                : L("승자 없음", "NO WINNER")), center, GUILayout.Height(30f));
            GUILayout.Space(10f);
            GUILayout.Label(L("체력  ", "HP  ") + fighter.HealthPoints.Value + L("     주력  ", "     CE  ") +
                fighter.EnergyPoints.Value, center);
            GUILayout.Space(9f);
            GUILayout.Label(manager.IsHost
                ? (slots.Count >= 2 ? L("방장이 현재 인원으로 다음 라운드를 시작할 수 있어요.", "Host can restart with the same connected players.")
                    : L("다음 라운드를 시작하려면 두 명 이상 필요해요.", "At least two connected players are required to restart."))
                : L("방장이 다음 라운드를 시작하기를 기다리는 중", "Waiting for host to start the next round."), center);
            GUILayout.Space(15f);
            GUILayout.BeginHorizontal();
            GUILayout.Space(16f);
            if (manager.IsHost)
            {
                bool previous = GUI.enabled;
                GUI.enabled = !roundActive && slots.Count >= 2 && !manager.ShutdownInProgress;
                if (GUILayout.Button(L("다음 라운드 시작", "START NEXT ROUND"), actionStyle, GUILayout.Height(44f)))
                    pendingUiAction = LobbyAction.StartRound;
                GUI.enabled = previous;
            }
            else
                GUILayout.Label(L("방장 시작 대기", "HOST CONTROLS NEXT ROUND"), center, GUILayout.Height(44f));
            if (GUILayout.Button(L("방 나가기", "LEAVE ROOM"), actionStyle, GUILayout.Width(148f), GUILayout.Height(44f)))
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
            GUILayout.Label((CharacterName(fighter.Gojo)) + " / " + PlayerState(fighter),
                sectionStyle);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label(L("체력  ", "HP  ") + fighter.HealthPoints.Value + L("     주력  ", "     CE  ") + fighter.EnergyPoints.Value,
                stateStyle);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            if (GUILayout.Button(L("방 정보 보기", "SHOW ROOM DETAILS"), actionStyle)) pendingUiAction = LobbyAction.Expand;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();
            GUILayout.Label(L("Esc 커서 표시 / 패널 밖 클릭으로 조준", "Esc: free cursor  /  Click outside panel to aim"), fineStyle);
        }

        private void DrawRoom(DuelNgoFighter fighter, bool fighting)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label(joiningEndpoint != null ? L("방에 연결 중", "CONNECTING TO HOST")
                : !manager.IsListening ? L("방 만들기 또는 참가", "CREATE OR JOIN A ROOM")
                : manager.IsHost ? L("방장", "HOST ROOM") : L("참가자", "CLIENT ROOM"), sectionStyle);
            GUILayout.FlexibleSpace();
            if (fighting && GUILayout.Button(L("접기", "MINIMIZE"), smallButtonStyle, GUILayout.Width(115)))
                pendingUiAction = LobbyAction.Minimize;
            if (!manager.IsListening && !relayBusy && joiningEndpoint == null
                && Application.CanStreamedLevelBeLoaded(LocalDuelMenu.SelectionScene)
                && GUILayout.Button(L("‹ 메인 화면", "‹ MAIN MENU"), smallButtonStyle, GUILayout.Width(132)))
                pendingUiAction = LobbyAction.MainMenu;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            var previous = stateStyle.normal.textColor;
            stateStyle.normal.textColor = IsStatusError(status.English)
                ? new Color32(255, 156, 177, 255) : new Color32(207, 226, 241, 255);
            GUILayout.Label(L(status.Korean, status.English), stateStyle, GUILayout.MinHeight(32), GUILayout.ExpandWidth(true));
            stateStyle.normal.textColor = previous;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();

            if (relayBusy)
            {
                GUILayout.Space(20);
                GUILayout.Label(L("Unity Relay에 연결 중…", "Connecting to Unity Relay..."), subStyle);
                return;
            }
            if (joiningEndpoint != null)
            {
                GUILayout.Space(20);
                GUILayout.Label(relayMode ? L("온라인 방장 응답 대기 중", "Waiting for the online host.") :
                    L("LAN 연결 승인 및 방장 응답 대기 중", "Waiting for UDP connection approval and host response."), subStyle);
                if (GUILayout.Button(L("접속 취소", "CANCEL JOIN"), actionStyle))
                    pendingUiAction = LobbyAction.CancelJoin;
                GUILayout.Label(relayMode ? L("방장과 같은 게임 버전을 사용하세요.", "Use the same game build as the host.") :
                    L("두 PC가 같은 로컬 네트워크에 연결되어야 해요.", "Both machines must be on the same LAN."), fineStyle);
                return;
            }
            if (!manager.IsListening) DrawJoinForm();
            else DrawConnectedRoom(fighter, fighting);
        }

        private void DrawJoinForm()
        {
            float scrollHeight = Mathf.Max(70f, hudBounds.height - 200f);
            scrollPosition = GUILayout.BeginScrollView(scrollPosition, false, true, GUILayout.Height(scrollHeight));
            relayMode = GUILayout.Toolbar(relayMode ? 1 : 0, DuelGuiLanguage.Korean ? KoreanRoomModes : RoomModes, smallButtonStyle) == 1;
            GUILayout.Space(12);
            if (relayMode)
            {
                GUILayout.Label(L("참가 코드", "ROOM CODE"), sectionStyle);
                GUI.SetNextControlName("NgoRelayCode");
                relayCode = GUILayout.TextField(relayCode, 16, GUILayout.ExpandWidth(true));
                GUILayout.Label(L("방을 만들어 코드를 받거나, 친구의 코드를 붙여넣으세요.", "Create a room to get a code, or paste a friend's code to join."), fineStyle);
            }
            else
            {
                GUILayout.Label(L("방장 주소 / UDP 포트", "HOST ADDRESS / UDP PORT"), sectionStyle);
                GUILayout.BeginHorizontal();
                GUILayout.Label("IP:port", fineStyle, GUILayout.Width(52));
                GUI.SetNextControlName("NgoHostIp");
                address = GUILayout.TextField(address, 256, GUILayout.ExpandWidth(true));
                GUILayout.Label("UDP", fineStyle, GUILayout.Width(32));
                portInput = GUILayout.TextField(portInput, 5, GUILayout.Width(63));
                GUILayout.EndHorizontal();
                GUILayout.Label(L("방장이 준 IP:포트를 붙여넣거나 로컬 주소를 입력하세요.", "Paste IP:port from the host or enter a local address."), fineStyle);
            }
            GUILayout.Space(16);
            GUILayout.Label(L("캐릭터 선택", "CHOOSE CHARACTER"), sectionStyle);
            characterChoice = (CharacterChoice)GUILayout.SelectionGrid((int)characterChoice,
                DuelGuiLanguage.Korean ? KoreanCharacterLabels : CharacterLabels, CharacterLabels.Length, smallButtonStyle);
            GUILayout.Label(L("자동 선택은 고죠와 스쿠나를 번갈아 배정해요. 중복 선택도 가능해요.", "Auto alternates Gojo/Sukuna. Duplicates are allowed."), fineStyle);
            if (!relayMode)
            {
                GUILayout.Space(16);
                GUILayout.Label(L("선택 사항 · 네트워크 지연 시험", "OPTIONAL NETWORK DELAY TEST"), sectionStyle);
                joinDelayChoice = GUILayout.SelectionGrid(joinDelayChoice,
                    DuelGuiLanguage.Korean ? KoreanJoinDelayLabels : JoinDelayLabels, JoinDelayLabels.Length, smallButtonStyle);
                GUILayout.Label(L("평소에는 끄기. 시험할 때는 각 방향에 40/85/150ms를 더해요.", "Off for normal games; +40/85/150ms each direction for tests."), fineStyle);
                GUILayout.Space(16);
                GUILayout.Label(L("1. 방 만들기  2. LAN 주소 복사\n3. 친구 참가  4. 두 명 이상이면 방장이 시작", "1. Create the host room.  2. Copy its LAN address.\n3. Other players join.  4. Host starts at 2+ players."), subStyle);
            }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            if (GUILayout.Button(L("방 만들기", "CREATE ROOM"), actionStyle))
                pendingUiAction = relayMode ? LobbyAction.RelayHost : LobbyAction.Host;
            if (GUILayout.Button(L("방 참가", "JOIN ROOM"), actionStyle))
                pendingUiAction = relayMode ? LobbyAction.RelayJoin : LobbyAction.Join;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();
            GUILayout.Label(relayMode ? L("비공개 방 / 코드로 초대", "PRIVATE ROOM / INVITE BY CODE") : L("비공개 LAN", "PRIVATE LAN"), fineStyle);
        }

        private void DrawConnectedRoom(DuelNgoFighter fighter, bool fighting)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label(L("플레이어  ", "PLAYERS  ") + (manager.IsHost ? slots.Count
                : manager.SpawnManager?.PlayerObjects.Count ?? 0) + "/" + maxPlayers, sectionStyle);
            GUILayout.EndHorizontal();
            float scrollHeight = Mathf.Max(70f, hudBounds.height - (manager.IsHost ? 236f : 213f));
            scrollPosition = GUILayout.BeginScrollView(scrollPosition, false, true, GUILayout.Height(scrollHeight));
            DrawRoster();
            GUILayout.Space(10);
            if (fighter != null)
            {
                GUILayout.Label(L("내 캐릭터  ", "YOUR FIGHTER: ") + CharacterName(fighter.Gojo)
                    + " / " + PlayerState(fighter), sectionStyle);
                if (!manager.IsServer)
                    GUILayout.Label("RTT: " + (lastRttMs > 0 ? lastRttMs + "ms" : L("측정 중", "measuring"))
                        + L($" / 시험 지연 편도 +{activeJoinDelayMs}ms", $" / test delay: +{activeJoinDelayMs}ms per direction"), fineStyle);
            }
            if (manager.IsHost && !roundActive)
            {
                GUILayout.Space(10);
                DrawHostInvite();
            }
            else if (!manager.IsHost && !fighting)
                GUILayout.Label(L("방장이 시작하기를 기다리는 중", "Waiting for host to start the round."), subStyle);
            GUILayout.Space(12);
            showNetwork = GUILayout.Toggle(showNetwork, L("네트워크 / 전투 정보", "NETWORK / COMBAT DETAILS"), smallButtonStyle);
            if (showNetwork) DrawNetworkDetails(fighter);
            showControls = GUILayout.Toggle(showControls, L("조작법", "CONTROLS REFERENCE"), smallButtonStyle);
            if (showControls) DrawControls();
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            if (manager.IsHost && !roundActive)
            {
                bool old = GUI.enabled;
                GUI.enabled = slots.Count >= 2 && !manager.ShutdownInProgress;
                if (GUILayout.Button(roundNumber == 0 ? L("라운드 시작", "START ROUND") : L("다음 라운드", "NEXT ROUND"), actionStyle))
                    pendingUiAction = LobbyAction.StartRound;
                GUI.enabled = old;
            }
            else if (fighting)
            {
                if (GUILayout.Button(L("접기", "MINIMIZE"), actionStyle)) pendingUiAction = LobbyAction.Minimize;
            }
            else GUILayout.Label(L("방장 시작 대기", "WAITING FOR HOST / NEXT ROUND"), fineStyle);
            if (GUILayout.Button(L("연결 종료", "DISCONNECT"), actionStyle, GUILayout.Width(130)))
                pendingUiAction = LobbyAction.Disconnect;
            GUILayout.Space(12);
            GUILayout.EndHorizontal();
            GUILayout.Label(relayMode ? L("비공개 온라인 방 / 코드 공유", "PRIVATE ONLINE ROOM / SHARE THE CODE") : L("친구 전용 LAN", "FRIENDS-ONLY LAN"), fineStyle);
        }

        private void DrawRoster()
        {
            var collection = manager.SpawnManager?.PlayerObjects;
            if (collection == null || collection.Count == 0)
            {
                GUILayout.Label(L("플레이어 등장 대기 중…", "Waiting for players to spawn..."), fineStyle);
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
                GUILayout.Label((i + 1).ToString("00") + (f.IsOwner ? L(" [나]", " [YOU]") : ""),
                    fineStyle, GUILayout.Width(92));
                GUILayout.Label(CharacterName(f.Gojo), sectionStyle, GUILayout.Width(85));
                GUILayout.Label(PlayerState(f), fineStyle);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label(L("방장이 시작을 누르면 대전이 시작돼요.", "CONNECTED does not mean READY. Host starts manually."), fineStyle);
        }

        private void DrawNetworkDetails(DuelNgoFighter local)
        {
            if (local == null) return;
            if (local.HasMovementPrediction)
                GUILayout.Label(L("이동 예측 ", "Prediction ") + (PredictLocalMovement ? L("켜짐", "ON") : L("꺼짐", "OFF")) + " (F2)", fineStyle);
            if (local.CastingDomain) GUILayout.Label(L("영역 전개 중", "Domain expanding"), fineStyle);
            if (local.Locked) GUILayout.Label(L("영역에 걸려 행동 불가", "Domain lock: actions blocked"), fineStyle);
            if (local.BurnoutSeconds > 0) GUILayout.Label(L($"술식 소진 {local.BurnoutSeconds}초", $"Burnout {local.BurnoutSeconds}s"), fineStyle);
            if (local.DomainLocked) GUILayout.Label(L("영역전개 사용 불가", "Domain expansion unavailable"), fineStyle);
            GUILayout.Label(L($"회복 출력 {local.HealingOutput}% / 뇌 수복 {local.BrainRepairs}/3",
                $"Healing output {local.HealingOutput}% / repairs {local.BrainRepairs}/3"), fineStyle);
            foreach (NetworkObject o in manager.SpawnManager?.PlayerObjects ?? Array.Empty<NetworkObject>())
            {
                if (o == null || !o.TryGetComponent(out DuelNgoFighter f)) continue;
                GUILayout.Label((f.IsOwner ? L("나 ", "YOU ") : "") + CharacterName(f.Gojo) + " "
                    + f.OwnerClientId + L(" 체력 ", " HP:") + f.HealthPoints.Value + L(" 주력 ", " CE:") + f.EnergyPoints.Value,
                    fineStyle);
                if (f.SummonHealth > 0) GUILayout.Label(L("마허라 체력 ", "Mahoraga HP ") + f.SummonHealth, fineStyle);
                string wheel = f.BorrowedWheelStatus;
                if (wheel.Length > 0)
                    GUILayout.Label(L("법진  " + wheel, "Wheel  " + EnglishWheelStatus(wheel)), fineStyle);
                if (!local.ClashesWith(f)) continue;
                GUILayout.Label(L("영역 줄다리기 · 겹친 부분의 필중 상쇄", "Domain clash: overlapping sure-hit cancels"), fineStyle);
                if (local.ClosedDomain != f.ClosedDomain)
                {
                    int barrier = local.ClosedDomain ? local.ClashProgress.Value : f.ClashProgress.Value;
                    int damage = local.ClosedDomain ? f.ClashProgress.Value : local.ClashProgress.Value;
                    GUILayout.Label(DuelDomain.ClashLabel(barrier, damage, DuelGuiLanguage.Korean), fineStyle);
                }
            }
        }

        private static string EnglishWheelStatus(string status)
        {
            if (status == "적응 일시 정지") return "Adaptation paused";
            if (status == "적응 대기") return "Awaiting exposure";
            foreach (var phenomenon in MahoragaAdaptation.DisplayOrder)
            {
                string prefix = MahoragaAdaptation.DisplayName(phenomenon) + " 적응 ";
                if (status.StartsWith(prefix, StringComparison.Ordinal))
                    return MahoragaAdaptation.EnglishName(phenomenon) + " " +
                        status.Substring(prefix.Length).Replace("단계", "");
            }
            return status;
        }

        private void DrawControls()
        {
            GUILayout.Label(L("WASD 이동 / 마우스 조준 / Space 상승 / Alt 하강 / V 대시", "WASD move / Mouse aim / Space up / Alt down / V dash"), fineStyle);
            GUILayout.Label(L("휠 확대·축소 / Esc 커서 표시 / F2 이동 예측", "Wheel zoom / Esc release cursor / F2 prediction"), fineStyle);
            GUILayout.Label(L("Q/E 술식 / F 합성·마허라 / N 법진", "Q/E spells / F fusion or Mahoraga / N wheel"), fineStyle);
            GUILayout.Label(L("C 방어 / G 영역전개 / H 간이영역", "C defense / G domain / H simple domain"), fineStyle);
            GUILayout.Label(L("R 회복 / B 뇌 수복 / X 아오 추격 / Shift+휠 사거리", "R heal / B repair / X chase Ao / Shift+Wheel range"), fineStyle);
            GUILayout.Label(L("좌클릭 콤보 / 우클릭 주력 주입·흑섬", "LMB combo / RMB infused strike / Black Flash"), fineStyle);
        }

        private void DrawHostInvite()
        {
            if (relayMode && !string.IsNullOrEmpty(relayInvite))
            {
                GUILayout.Label(L("참가 코드 공유", "SHARE ROOM CODE"), sectionStyle);
                GUILayout.Label(relayInvite, stateStyle);
                if (GUILayout.Button(inviteCopied ? L("복사됨", "COPIED") : L("코드 복사", "COPY CODE"), smallButtonStyle))
                {
                    GUIUtility.systemCopyBuffer = relayInvite;
                    inviteCopied = true;
                }
                return;
            }
            if (hostAddresses == null || hostAddresses.Count == 0)
            {
                GUILayout.Label(L("LAN IPv4를 찾지 못했어요. 같은 PC에서 접속할 주소 ", "No private LAN IPv4 detected. Same PC: ") +
                    FormatEndpoint("127.0.0.1", port), fineStyle);
                if (GUILayout.Button(L("네트워크 목록 갱신", "REFRESH ADAPTERS"), smallButtonStyle)) pendingUiAction = LobbyAction.RefreshAdapters;
                return;
            }
            int index = Mathf.Clamp(hostAddressIndex, 0, hostAddresses.Count - 1);
            var entry = hostAddresses[index];
            string invite = FormatEndpoint(entry.Address, port);
            GUILayout.Label(L("LAN 주소 공유", "SHARE LAN ADDRESS"), sectionStyle);
            GUILayout.Label(invite, stateStyle);
            GUILayout.Label(L("네트워크 장치 ", "Adapter: ") + entry.Adapter, fineStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(inviteCopied ? L("복사됨", "COPIED") : L("주소 복사", "COPY INVITE"), smallButtonStyle))
            {
                GUIUtility.systemCopyBuffer = invite;
                inviteCopied = true;
            }
            if (hostAddresses.Count > 1 && GUILayout.Button(L("다음 장치", "NEXT ADAPTER"), smallButtonStyle))
            {
                hostAddressIndex = (index + 1) % hostAddresses.Count;
                inviteCopied = false;
            }
            if (GUILayout.Button(L("갱신", "REFRESH"), smallButtonStyle)) pendingUiAction = LobbyAction.RefreshAdapters;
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
            DuelGuiLanguage.UseBundledFont(null);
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
