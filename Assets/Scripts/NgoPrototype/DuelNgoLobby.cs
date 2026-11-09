using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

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

        public GameObject GojoPlayerPrefab;
        public GameObject SukunaPlayerPrefab;

        [SerializeField, Range(2, 8)] private int maxPlayers = 8;
        [SerializeField] private ushort port = 27889;
        [SerializeField] private string address = "127.0.0.1";

        private NetworkManager manager;
        private UnityTransport transport;
        private readonly Dictionary<ulong, int> slots = new Dictionary<ulong, int>();
        private readonly Dictionary<ulong, CharacterChoice> approvedChoices = new Dictionary<ulong, CharacterChoice>();
        private CharacterChoice characterChoice;
        private string status = "Idle";
        private bool registered;

        private void Awake()
        {
            // Cap idle/background rendering. The server simulation still runs at 60 Hz.
            Application.runInBackground = true;
            Application.targetFrameRate = Application.isBatchMode ? 30 : 60;
            manager = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.ConnectionApproval = true;
            manager.NetworkConfig.EnableSceneManagement = false;
            manager.NetworkConfig.TickRate = 30;
            manager.NetworkConfig.PlayerPrefab = null;
            manager.ConnectionApprovalCallback += ApproveClient;
            manager.OnClientConnectedCallback += Connected;
            manager.OnClientDisconnectCallback += Disconnected;
            maxPlayers = Mathf.Clamp(maxPlayers, 2, 8);
            RegisterPrefabs();
        }

        private void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool host = Array.Exists(args, value => value == "--ngo-host");
            bool client = Array.Exists(args, value => value == "--ngo-client");
            foreach (string arg in args)
            {
                if (arg.StartsWith("--ngo-port=", StringComparison.Ordinal) &&
                    ushort.TryParse(arg.Substring("--ngo-port=".Length), out ushort parsed) && parsed >= 1024)
                {
                    port = parsed;
                }
                if (arg.StartsWith("--ngo-address=", StringComparison.Ordinal))
                {
                    address = arg.Substring("--ngo-address=".Length);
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
            if (manager.IsListening) return;
            RegisterPrefabs();
            if (!registered) return;
            slots.Clear();
            approvedChoices.Clear();
            SetConnectionChoice();
            Time.fixedDeltaTime = 1f / 60f;
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            status = manager.StartHost() ? "Host listening: UDP " + port : "Host startup failed";
            Debug.Log("[NGO LAN] " + status);
        }

        public void StartClient()
        {
            if (manager.IsListening) return;
            RegisterPrefabs();
            if (!registered) return;
            if (string.IsNullOrWhiteSpace(address))
            {
                status = "Enter an IPv4 address or hostname";
                return;
            }
            SetConnectionChoice();
            transport.SetConnectionData(address.Trim(), port);
            status = manager.StartClient() ? "Connecting to " + address + ":" + port : "Client startup failed";
            Debug.Log("[NGO LAN] " + status);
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
                status = "Connected to host (client " + clientId + ")";
                Debug.Log("[NGO LAN] CLIENT_READY id=" + clientId);
                return;
            }
            approvedChoices.Remove(clientId, out CharacterChoice choice);
            int slot = AllocateSlot();
            if (slot < 0)
            {
                manager.DisconnectClient(clientId);
                return;
            }
            slots.Add(clientId, slot);
            bool leftSide = slot % 2 == 0;
            bool gojo = choice == CharacterChoice.Gojo ||
                (choice == CharacterChoice.Automatic && leftSide);
            GameObject prefab = gojo ? GojoPlayerPrefab : SukunaPlayerPrefab;
            float side = leftSide ? -1f : 1f;
            int row = slot / 2;
            Vector3 spawn = new Vector3(side * 5f, 0f, (row - 1.5f) * 3.5f);
            Quaternion facing = Quaternion.Euler(0f, leftSide ? 90f : -90f, 0f);
            var actor = Instantiate(prefab, spawn, facing);
            actor.name = (gojo ? "Gojo " : "Sukuna ") + clientId;
            actor.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
            status = "Connected players: " + slots.Count + "/" + maxPlayers;
            Debug.Log("[NGO LAN] JOIN id=" + clientId + " slot=" + slot + " " + actor.name +
                " choice=" + choice + " spawn=" + spawn);
        }

        private int AllocateSlot()
        {
            for (int candidate = 0; candidate < maxPlayers; candidate++)
            {
                if (!slots.ContainsValue(candidate)) return candidate;
            }
            return -1;
        }

        private void Disconnected(ulong clientId)
        {
            slots.Remove(clientId);
            approvedChoices.Remove(clientId);
            status = manager != null && manager.IsServer
                ? "Connected players: " + slots.Count + "/" + maxPlayers
                : "Disconnected";
            Debug.Log("[NGO LAN] LEAVE id=" + clientId);
        }

        private void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.box);
            style.fontSize = 14;
            style.alignment = TextAnchor.UpperLeft;
            GUILayout.BeginArea(new Rect(15, 15, 420, 485), style);
            GUILayout.Label("JUJUTSU DUEL - NGO HOST PROTOTYPE");
            GUILayout.Label("Status: " + status);
            GUILayout.Label("Clients: " + (manager != null && manager.IsListening
                ? manager.ConnectedClients.Count.ToString() : "0") + " / " + maxPlayers);

            if (manager != null && !manager.IsListening)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Host IP", GUILayout.Width(55));
                address = GUILayout.TextField(address, GUILayout.Width(175));
                GUILayout.Label("UDP " + port);
                GUILayout.EndHorizontal();
                GUILayout.Label("Character");
                characterChoice = (CharacterChoice)GUILayout.SelectionGrid((int)characterChoice,
                    CharacterLabels, CharacterLabels.Length);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Host")) StartHost();
                if (GUILayout.Button("Join")) StartClient();
                GUILayout.EndHorizontal();
            }
            else if (manager != null)
            {
                if (GUILayout.Button("Disconnect")) manager.Shutdown();
                // All peers should see the same authoritative health and energy,
                // not only the local player's HUD. Useful for LAN parity testing.
                foreach (DuelNgoFighter fighter in FindObjectsByType<DuelNgoFighter>(FindObjectsSortMode.None))
                {
                    if (!fighter.IsSpawned) continue;
                    GUILayout.Label((fighter.IsOwner ? "[You] " : "") +
                        (fighter.Gojo ? "Gojo " : "Sukuna ") + fighter.OwnerClientId +
                        "  HP: " + fighter.HealthPoints.Value +
                        "  Energy: " + fighter.EnergyPoints.Value);
                }
            }

            GUILayout.Label("WASD move | RMB camera | SPACE jump/step | ALT descend");
            GUILayout.Label("Q/E spells | F fusion(Gojo) | C defense | LMB punch");
            GUILayout.Label("LAN ONLY - prototype, not for public hosting");
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            if (manager == null) return;
            manager.ConnectionApprovalCallback -= ApproveClient;
            manager.OnClientConnectedCallback -= Connected;
            manager.OnClientDisconnectCallback -= Disconnected;
        }
    }
}
