using System;
using System.Collections.Generic;
using JujutsuDuel.Prototype;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.NgoPrototype
{
    /// <summary>
    /// Experimental, server-authoritative adapter for the EXISTING local combat components.
    /// The replicated GameObject is owned by the input source, not by the simulation.
    /// Do not place on the v8 OnlineDuel actor or its presentation-only clone.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(CharacterController))]
    public sealed class DuelNgoFighter : NetworkBehaviour
    {
        public enum RoundState : byte
        {
            Waiting,
            Active,
            Won,
            Lost,
            Draw
        }

        private enum Technique : byte
        {
            Primary,
            Secondary,
            Special,
            Defense,
            Punch,
            Domain,
            SimpleDomain,
            Focus,
            Range,
            AerialDash,
            RepairBrain,
            BorrowWheel,
            Count
        }

        [Header("Editor-generated from original playable local scene")]
        public bool Gojo;
        public PlayerMotor Motor;
        public Health Health;
        public CursedEnergy Energy;
        public HeldSpell Ao;
        public HeldSpell Aka;
        public MurasakiSpell Fusion;
        public PunchAttack Punch;
        public DismantleAttack Dismantle;
        public CleaveAttack Cleave;
        public InfinityDefense Infinity;
        public DomainAmplification Amplification;

        [Header("Visual-only sources from the original local spell prefabs")]
        public SpellOrb AoVisualSource;
        public SpellOrb AkaVisualSource;
        public SpellOrb PurpleVisualSource;
        public Material BlackFlashContour;
        public Material BlackFlashCore;
        public AudioClip BasicImpactClip;
        public AudioClip EmpoweredImpactClip;
        [Range(0f, 1f)] public float PunchImpactGain = 1f;

        internal struct AoFlightState : INetworkSerializable, IEquatable<AoFlightState>
        {
            internal long Id;
            internal SpellState Phase;
            internal Vector3 Position;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Id);
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Position);
            }

            public bool Equals(AoFlightState other) =>
                Id == other.Id && Phase == other.Phase && Position.Equals(other.Position);
        }

        private NetworkList<AoFlightState> aoFlights;
        // Only the server writes gameplay state. NetworkTransform replicates the transform.
        public readonly NetworkVariable<int> HealthPoints = new NetworkVariable<int>(100);
        public readonly NetworkVariable<int> EnergyPoints = new NetworkVariable<int>(1000);
        public readonly NetworkVariable<byte> AoPhase = new NetworkVariable<byte>(0);
        public readonly NetworkVariable<Vector3> AoPosition = new NetworkVariable<Vector3>(Vector3.zero);
        public readonly NetworkVariable<byte> AkaPhase = new NetworkVariable<byte>(0);
        public readonly NetworkVariable<Vector3> AkaPosition = new NetworkVariable<Vector3>(Vector3.zero);
        public readonly NetworkVariable<byte> PurplePhase = new NetworkVariable<byte>(0);
        public readonly NetworkVariable<Vector3> PurplePosition = new NetworkVariable<Vector3>(Vector3.zero);
        public readonly NetworkVariable<RoundState> Round = new NetworkVariable<RoundState>(RoundState.Waiting);
        internal readonly NetworkVariable<int> ClashProgress = new NetworkVariable<int>();
        private readonly NetworkVariable<bool> domainActive = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> domainCasting = new NetworkVariable<bool>();
        private readonly NetworkVariable<byte> domainProgress = new NetworkVariable<byte>();
        private readonly NetworkVariable<byte> burnoutSeconds = new NetworkVariable<byte>();
        private readonly NetworkVariable<byte> healingOutput = new NetworkVariable<byte>(100);
        private readonly NetworkVariable<bool> domainLocked = new NetworkVariable<bool>();
        private readonly NetworkVariable<byte> brainRepairs = new NetworkVariable<byte>();
        private readonly NetworkVariable<Vector3> domainCenter = new NetworkVariable<Vector3>();
        private readonly NetworkVariable<Vector3> shrinePosition = new NetworkVariable<Vector3>();
        private readonly NetworkVariable<float> shrineYaw = new NetworkVariable<float>();
        private readonly NetworkVariable<byte> simpleIntegrity = new NetworkVariable<byte>();
        private readonly NetworkVariable<bool> simpleMovementLocked = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> simplePressure = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> actionsLocked = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> defenseActive = new NetworkVariable<bool>();
        private readonly NetworkVariable<int> summonHealth = new NetworkVariable<int>();
        private readonly NetworkVariable<Vector3> summonPosition = new NetworkVariable<Vector3>();
        private readonly NetworkVariable<float> summonYaw = new NetworkVariable<float>();
        private readonly NetworkVariable<float> summonWheel = new NetworkVariable<float>();
        private readonly NetworkVariable<int> summonPose = new NetworkVariable<int>();
        private readonly NetworkVariable<int> summonPoseRevision = new NetworkVariable<int>();
        private readonly NetworkVariable<int> summonLandingRevision = new NetworkVariable<int>();
        private readonly NetworkVariable<bool> summonWarning = new NetworkVariable<bool>();
        private readonly NetworkVariable<FixedString64Bytes> borrowedWheelStatus = new NetworkVariable<FixedString64Bytes>();
        private readonly NetworkVariable<float> borrowedWheelAngle = new NetworkVariable<float>();
        // Server-owned 57-bit presentation snapshot of all six independent adaptations.
        // NetworkVariable sends only when stages or quantized remaining seconds change.
        private readonly NetworkVariable<ulong> mahoragaAdaptation = new NetworkVariable<ulong>();
        private readonly NetworkVariable<double> punchContact = new NetworkVariable<double>();
        private readonly NetworkVariable<float> focusWindowSeconds = new NetworkVariable<float>(0.07f);
        private readonly NetworkVariable<int> blackFlashCount = new NetworkVariable<int>();
        private readonly NetworkVariable<float> heldRange = new NetworkVariable<float>();
        private readonly NetworkVariable<bool> dashActive = new NetworkVariable<bool>();
        private readonly NetworkVariable<AkaAimStatus> akaStatus = new NetworkVariable<AkaAimStatus>();
        private NetworkList<Vector3> dismantlePositions;
        private readonly NetworkVariable<bool> worldSlashVisible = new NetworkVariable<bool>();
        private readonly NetworkVariable<Vector3> worldSlashPosition = new NetworkVariable<Vector3>();
        private readonly NetworkVariable<bool> summonInfinityAdapted = new NetworkVariable<bool>();

        private Vector3 serverMove;
        private float serverYaw;
        private byte serverFlags;
        private float lastMovementAt = -10f;
        // Per-ability throttle: simultaneous distinct Q/E/F/C input is legal locally.
        private readonly float[] lastActionAt = new float[(int)Technique.Count];
        private float nextInputAt;
        private uint localMotionSequence, serverMotionSequence, simulatedMotionSequence;
        private float simulatedMotionSeconds;
        private bool serverAllowsPrediction;
        private DuelNgoCamera localCamera;
        private DuelNgoMovementPrediction movementPrediction;
        private CombatMotion combatMotion;
        private int lastMovementSnapshotTick;
        private bool receivedMovementSnapshot;
        private double suppressMovementUntil;
        private DuelNgoOrbProxy heldBlueProxy;
        private readonly Dictionary<long, DuelNgoOrbProxy> launchedBlueProxies = new Dictionary<long, DuelNgoOrbProxy>();
        private readonly HashSet<long> shownBlueFlights = new HashSet<long>();
        private readonly List<long> expiredBlueFlights = new List<long>();
        private DuelNgoOrbProxy redProxy;
        private DuelNgoOrbProxy purpleProxy;
        private DuelNgoLobby lobby;
        private DuelDomain domain;
        private DuelTechniqueRecovery recovery;
        private SimpleDomain simple;
        private MahoragaSummon summon;
        private GojoTwoHitCombo combo;
        private BlackFlashPunch blackFlash;
        private GojoTwoHitMotion punchMotion;
        private GojoSpellHands spellHands;
        private SpellAudioPresentation spellAudio;
        private GojoSpellChant spellChant;
        private AkaImpactPresentation akaImpact;
        private MurasakiImpactPresentation purpleImpact;
        private GojoImpactFeedback punchAudio;
        private DuelAimVisuals dismantleView;
        private readonly List<RemoteMurasaki> remoteFusionViews = new List<RemoteMurasaki>();
        private HeldSpell rangeSelection;
        private DomainField domainView;
        private DomainField domainPreview;
        private bool burnoutPresented;
        private SimpleDomainField simpleView;
        private MahoragaCombat summonView;
        private readonly Queue<Vector3> pendingDomainSlashes = new Queue<Vector3>(DomainField.MaxVisibleSlashes);
        private bool punchWasActive;
        private int lastComboStrike;

        private const byte Ascend = 1, Descend = 2, ChaseAo = 4, Heal = 8;
        private const float MaxFocusTransit = .060f;

        internal bool Locked => actionsLocked.Value;
        internal bool ClosedDomain => domain != null && domain.HasClosedBarrier;
        internal bool CastingDomain => domainCasting.Value;
        internal bool DomainActive => domainActive.Value;
        internal int? ShrineBoundary(Vector3 bodyCenter) => DomainActive && domain != null && !domain.HasClosedBarrier
            ? DuelDomain.BoundaryOffset(domainCenter.Value, domain.Radius, bodyCenter)
            : null;
        internal bool ClashesWith(DuelNgoFighter other) => other != this && DomainActive && other.DomainActive
            && domain != null && other.domain != null
            && DuelDomain.AreasOverlap(domainCenter.Value, domain.Radius, other.domainCenter.Value, other.domain.Radius);
        internal int BurnoutSeconds => burnoutSeconds.Value;
        internal int HealingOutput => healingOutput.Value;
        internal int BrainRepairs => brainRepairs.Value;
        internal bool Dashing => dashActive.Value;
        internal bool DomainLocked => domainLocked.Value;
        internal bool Defending => defenseActive.Value;
        internal byte SimpleIntegrity => simpleIntegrity.Value;
        internal int SummonHealth => summonHealth.Value;
        internal MahoragaCombat VisibleSummon => IsServer ? summon?.Active : summonView;
        internal string BorrowedWheelStatus => borrowedWheelStatus.Value.ToString();
        internal ulong MahoragaAdaptationSnapshot => mahoragaAdaptation.Value;
        internal int BlackFlashCount => blackFlashCount.Value;
        internal float HeldRange => heldRange.Value;
        internal AkaAimStatus AkaStatus => akaStatus.Value;
        internal bool AoHoldingForAim => AoPhase.Value == (byte)SpellState.Holding && BurnoutSeconds == 0;
        internal bool AoReadyForAim => IsServer ? Ao?.ReadyToRelease == true
            : spellChant != null && spellChant.CanRelease(AttackKind.Ao);
        internal bool HasMovementPrediction => movementPrediction != null;
        internal Vector3 PresentationPosition => movementPrediction != null ? movementPrediction.Position : transform.position;
        internal bool FocusWindow
        {
            get
            {
                if (punchContact.Value <= 0 || Locked || blackFlash == null) return false;
                if (IsServer) return blackFlash.FocusWindow;
                double now = NetworkManager.LocalTime.Time - NetworkManager.NetworkTimeSystem.LocalBufferSec;
                double untilContact = punchContact.Value - now;
                return untilContact >= 0 && untilContact <= focusWindowSeconds.Value;
            }
        }

        private void Awake()
        {
            dismantlePositions = new NetworkList<Vector3>();
            aoFlights = new NetworkList<AoFlightState>();
            GetComponent<GojoTwoHitCombo>()?.EnableDuelCombo();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            lobby = NetworkManager.GetComponent<DuelNgoLobby>();
            domain = GetComponent<DuelDomain>();
            simple = GetComponent<SimpleDomain>();
            summon = GetComponent<MahoragaSummon>();
            combo = GetComponent<GojoTwoHitCombo>();
            blackFlash = GetComponent<BlackFlashPunch>();
            punchMotion = GetComponentInChildren<GojoTwoHitMotion>();
            combatMotion = GetComponent<CombatMotion>();
            if (IsClient) SetupCombatPresentation();
            domain?.ConfigureForNetwork(Health, Gojo, () => Round.Value == RoundState.Active, DomainTargets, IsServer);
            if (Gojo) spellChant = GojoSpellChant.GetOrAdd(gameObject);
            recovery = GetComponent<DuelTechniqueRecovery>();
            simple?.ConfigureNetworkPressure(IsUnderDomainPressure);
            // Original PlayerInputReader must NEVER read keyboard for proxies.
            var localInput = GetComponent<PlayerInputReader>();
            if (localInput != null)
            {
                localInput.enabled = false;
            }

            if (IsServer)
            {
                summon?.SetEmergencyRetarget(ClosestOpponent);
                Array.Fill(lastActionAt, float.NegativeInfinity);
                if (domain != null) domain.SlashLanded += PresentDomainSlashRpc;
                if (blackFlash != null) blackFlash.Landed += OnBlackFlashLanded;
                if (Health != null) Health.Damaged += OnFighterDamaged;
                if (Cleave != null) Cleave.Contact += OnCleaveContact;
                BindPresentationEvents(true);
                if (Motor != null)
                {
                    Motor.EnableAerialCombat(Gojo ? CombatCharacter.Gojo : CombatCharacter.Sukuna);
                }
                serverYaw = transform.eulerAngles.y;
                if (!IsOwner) NetworkManager.NetworkTickSystem.Tick += PublishMovementSnapshot;
                RefreshAuthoritativeState();
            }
            else
            {
                // Non-authoritative clients render the rig; Unity local combat methods
                // must not also simulate, spend energy or apply damage on those peers.
                DisableProxySimulation();
                punchMotion?.UseNetworkPresentation();
                spellHands?.UseNetworkPresentation();
            }
            if (IsClient && !Gojo && Dismantle != null && domain != null && domain.LineMaterial != null)
                dismantleView = new DuelAimVisuals(transform, domain.LineMaterial, true);

            Debug.Log("[NGO LAN] PLAYER_SPAWN id=" + OwnerClientId +
                " gojo=" + Gojo + " server=" + IsServer + " owner=" + IsOwner +
                " health=" + HealthPoints.Value + " energy=" + EnergyPoints.Value);
            if (IsOwner && IsClient)
            {
                if (!IsServer) SetupMovementPrediction();
                localCamera = DuelNgoCamera.AttachTo(this);
            }

            if (!IsServer)
            {
                HealthPoints.OnValueChanged += OnProxyHealthChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (localCamera != null) localCamera.DetachFrom(this);
            localCamera = null;
            if (IsServer && NetworkManager?.NetworkTickSystem is NetworkTickSystem tickSystem)
                tickSystem.Tick -= PublishMovementSnapshot;
            movementPrediction?.Reset();
            if (punchMotion != null)
            {
                punchMotion.NetworkPresentationPosition = null;
                punchMotion.NetworkDashActive = false;
            }
            movementPrediction = null;
            if (IsServer) StopCombat();
            spellChant?.StopVoice();
            domain?.StopCastAudio();
            if (domain != null) domain.SlashLanded -= PresentDomainSlashRpc;
            if (blackFlash != null) blackFlash.Landed -= OnBlackFlashLanded;
            if (IsServer && Health != null) Health.Damaged -= OnFighterDamaged;
            if (Cleave != null) Cleave.Contact -= OnCleaveContact;
            if (IsServer) BindPresentationEvents(false);
            HealthPoints.OnValueChanged -= OnProxyHealthChanged;
            heldBlueProxy?.Dispose();
            foreach (DuelNgoOrbProxy proxy in launchedBlueProxies.Values) proxy.Dispose();
            launchedBlueProxies.Clear();
            redProxy?.Dispose();
            purpleProxy?.Dispose();
            heldBlueProxy = redProxy = purpleProxy = null;
            if (domainView != null) Destroy(domainView.gameObject);
            if (domainPreview != null) Destroy(domainPreview.gameObject);
            pendingDomainSlashes.Clear();
            if (simpleView != null) Destroy(simpleView.gameObject);
            if (summonView != null) Destroy(summonView.gameObject);
            dismantleView?.Dispose();
            dismantleView = null;
            ClearRemoteFusionViews();
            if (punchAudio != null) punchAudio.CancelTransientFeedback();
            base.OnNetworkDespawn();
        }

        internal void CompleteRound(RoundState result)
        {
            if (Health != null) Health.StopReceivingDamage();
            StopCombat();
            RefreshAuthoritativeState();
            Round.Value = result;
        }

        private void StopCombat()
        {
            if (domain != null) domain.enabled = false;
            if (simple != null) simple.enabled = false;
            if (summon != null) summon.enabled = false;
            if (TryGetComponent(out CombatantDefeat life) && !life.IsStopped)
            {
                life.StopCombat();
            }
        }

        private void OnProxyHealthChanged(int previous, int next)
        {
            if (next >= previous) return;
            SuppressMovementPrediction();
            GetComponentInChildren<SukunaHitMotion>()?.PlayHit();
        }

        private void OnFighterDamaged(DamageResult result)
        {
            if (result.Attack.Kind == AttackKind.BlackFlash && !result.Target.IsDefeated)
                PresentBlackFlashHitRpc();
        }

        [Rpc(SendTo.NotServer)]
        private void PresentBlackFlashHitRpc(RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId) return;
            SuppressMovementPrediction();
            punchMotion?.CancelNetworkStrike();
            GetComponentInChildren<SukunaHitMotion>()?.PlayHit(AttackKind.BlackFlash);
        }

        private void DisableProxySimulation()
        {
            foreach (var script in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (script == null || script == this || script is NetworkBehaviour)
                {
                    continue;
                }
                // Visual rig and Animator remain active; authoritative gameplay
                // happens ONLY on the host/server process.
                if (script is PlayerInputReader || script is PlayerMotor ||
                    script is HeldSpell || script is MurasakiSpell ||
                    script is Health || script is CursedEnergy ||
                    script is PunchAttack || script is DismantleAttack ||
                    script is CleaveAttack || script is InfinityDefense ||
                    script is DomainAmplification || script is SimpleDomain ||
                    script is DuelDomain || script is MahoragaCombat ||
                    script is MahoragaSummon || script is GojoTwoHitCombo ||
                    script is BlackFlashPunch || script is PracticeOpponent ||
                    script is CombatantDefeat || script is CombatMotion)
                {
                    script.enabled = false;
                }
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner || !IsClient) return;
            if (Round.Value == RoundState.Active && HealthPoints.Value > 0) CollectLocalInput();
        }

        private void LateUpdate()
        {
            if (IsSpawned && movementPrediction != null)
            {
                double now = Time.unscaledTimeAsDouble;
                movementPrediction.Present(lobby.PredictLocalMovement && !Locked && !simpleMovementLocked.Value && HealthPoints.Value > 0 &&
                    Round.Value == RoundState.Active && !punchMotion.IsNetworkStriking &&
                    !HoldsNetworkSpell && now >= suppressMovementUntil, now, ConfirmedAoTarget);
                punchMotion.NetworkPresentationPosition = movementPrediction.Position;
            }
            if (IsSpawned && IsClient && dismantleView != null && Camera.main is Camera view)
            {
                foreach (Vector3 point in dismantlePositions) dismantleView.DrawSlash(view, point);
                if (worldSlashVisible.Value) dismantleView.DrawSlash(view, worldSlashPosition.Value, worldSlash: true);
            }
            if (IsSpawned && IsServer) RefreshPunch();
            if (IsSpawned && IsClient && !IsServer)
            {
                if (punchMotion != null)
                    punchMotion.NetworkDashActive = dashActive.Value && !Locked
                        && Round.Value == RoundState.Active && HealthPoints.Value > 0;
                if (Locked || Round.Value != RoundState.Active || HealthPoints.Value <= 0)
                    punchMotion?.CancelNetworkStrike();
                if (Round.Value != RoundState.Active || HealthPoints.Value <= 0)
                {
                    ClearRemoteFusionViews();
                    spellHands?.StopNetworkPresentation();
                    spellChant?.StopVoice();
                }
                RefreshProxyOrbs();
                RefreshTechniqueViews();
            }
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }
            if (Round.Value != RoundState.Active || Health == null || Health.IsDefeated ||
                Health.ActionsLocked || Motor == null)
            {
                serverAllowsPrediction = false;
                Motor?.CancelDash();
                recovery?.InterruptHealing();
                RefreshAuthoritativeState();
                return;
            }

            if (Time.unscaledTime - lastMovementAt > .30f)
            {
                serverMove = Vector3.zero;
                serverFlags = 0;
            }
            recovery?.SetHealing((serverFlags & Heal) != 0);

            Vector3 aim = transform.position + Quaternion.Euler(0f, serverYaw, 0f) * Vector3.forward * 22f;
            Vector3? orbTarget = null;
            if (Gojo && (serverFlags & ChaseAo) != 0 && (serverFlags & Descend) == 0)
            {
                SpellOrb blue = Ao?.LatestLaunchedAo;
                if (blue != null && blue.Owner == transform && blue.IsLaunched &&
                    (!blue.IsPersistent || blue.PersistentSecondsRemaining > 0f))
                    orbTarget = blue.transform.position;
            }
            Motor.TickAerial(serverMove, aim, Time.fixedDeltaTime,
                (serverFlags & Ascend) != 0,
                (serverFlags & Descend) != 0, orbTarget);
            if (simulatedMotionSequence != serverMotionSequence)
            {
                simulatedMotionSequence = serverMotionSequence;
                simulatedMotionSeconds = 0f;
            }
            simulatedMotionSeconds = Mathf.Min(.3f, simulatedMotionSeconds + Time.fixedDeltaTime);
            serverAllowsPrediction = Time.unscaledTime - lastMovementAt <= .30f &&
                !Motor.IsDashing && !Motor.DashedThisTick
                && (simple == null || !simple.BlocksMovement)
                && (combatMotion == null || !combatMotion.IsKnockedBack) && (Punch == null || !Punch.IsAttacking);
            RefreshAuthoritativeState();
        }

        private bool HoldsNetworkSpell => AoPhase.Value == (byte)SpellState.Holding ||
            AkaPhase.Value == (byte)SpellState.Holding || PurplePhase.Value == (byte)SpellState.Holding;

        private Vector3? ConfirmedAoTarget => aoFlights.Count > 0 ? aoFlights[aoFlights.Count - 1].Position : null;

        private void SetupMovementPrediction()
        {
            if (Motor == null || punchMotion == null || punchMotion.transform == transform) return;
            Transform visual = punchMotion.transform;
            while (visual.parent != transform) visual = visual.parent;
            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
                if (collider.enabled) return;
            movementPrediction = new DuelNgoMovementPrediction(transform, visual,
                GetComponent<CharacterController>(), Motor.WalkSpeed);
        }

        private void SuppressMovementPrediction() => suppressMovementUntil = Time.unscaledTimeAsDouble + .18;

        private void PublishMovementSnapshot()
        {
            if (simulatedMotionSequence == 0 || !IsSpawned) return;
            int tick = NetworkManager.ServerTime.Tick;
            Vector3 position = transform.position;
#if DEVELOPMENT_BUILD
            if (!IsOwner) Diagnostics.NgoAgentDuel.RecordMovement(tick, position);
#endif
            ReceiveMovementSnapshotRpc(tick, simulatedMotionSequence, position, simulatedMotionSeconds, serverAllowsPrediction);
        }

        [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable)]
        private void ReceiveMovementSnapshotRpc(int tick, uint sequence, Vector3 position,
            float appliedSeconds, bool allowed, RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId ||
                movementPrediction == null || (receivedMovementSnapshot && unchecked(tick - lastMovementSnapshotTick) <= 0)) return;
            receivedMovementSnapshot = true;
            lastMovementSnapshotTick = tick;
#if DEVELOPMENT_BUILD
            Diagnostics.NgoAgentDuel.RecordMovement(tick, position);
#endif
            movementPrediction.Acknowledge(sequence, position, appliedSeconds, allowed, Time.unscaledTimeAsDouble);
        }

        private void CollectLocalInput()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
#if DEVELOPMENT_BUILD
            if (Diagnostics.NgoAgentDuel.Active)
            {
                keyboard = Diagnostics.NgoAgentDuel.VirtualKeyboard;
                mouse = Diagnostics.NgoAgentDuel.VirtualMouse;
            }
#endif
            if (keyboard == null)
            {
                return;
            }

            bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            bool adjustsRange = Gojo && shift && (AoPhase.Value == (byte)SpellState.Holding ||
                AkaPhase.Value == (byte)SpellState.Holding);
            float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (Mathf.Abs(scroll) > 10f) scroll /= 120f;
            scroll = Mathf.Clamp(scroll, -3f, 3f);
            bool primary = keyboard.qKey.wasPressedThisFrame;
            bool secondary = keyboard.eKey.wasPressedThisFrame;
            bool special = keyboard.fKey.wasPressedThisFrame;
            bool borrowWheel = !Gojo && keyboard.nKey.wasPressedThisFrame;
            bool firstPerson = false;
            Vector3 look = transform.forward;
            if (localCamera != null)
            {
                bool aiming = Locked || CastingDomain || HoldsNetworkSpell
                    || (Punch != null && Punch.IsAttacking) || (punchMotion != null && punchMotion.IsNetworkStriking)
                    || primary || secondary || special || (mouse != null && mouse.leftButton.wasPressedThisFrame);
                localCamera.ReadInput(mouse, adjustsRange ? 0f : scroll, keyboard.escapeKey.wasPressedThisFrame, aiming);
                look = localCamera.LookDirection;
                firstPerson = localCamera.IsFirstPerson;
            }
            Vector3 planar = Vector3.ProjectOnPlane(look, Vector3.up).normalized;
            if (planar.sqrMagnitude < .01f) planar = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, planar);

            float x = (keyboard.dKey.isPressed ? 1f : 0f) -
                      (keyboard.aKey.isPressed ? 1f : 0f);
            float z = (keyboard.wKey.isPressed ? 1f : 0f) -
                      (keyboard.sKey.isPressed ? 1f : 0f);
            Vector3 worldMove = Vector3.ClampMagnitude(right * x + planar * z, 1f);
            Vector2 angles = DuelCameraOrbit.NetworkAimAngles(look);
            // Keep the existing planar movement fallback when look is degenerate.
            float yaw = Mathf.Atan2(planar.x, planar.z) * Mathf.Rad2Deg;
            float pitch = angles.y;
            void SendAction(Technique technique, sbyte detail = 0) =>
                SubmitActionRpc(technique, yaw, pitch, detail, firstPerson);

            byte flags = 0;
            if (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed) flags |= Descend;
            else if (keyboard.spaceKey.isPressed) flags |= Ascend;
            if (Gojo && keyboard.xKey.isPressed) flags |= ChaseAo;
            if (keyboard.rKey.isPressed) flags |= Heal;

            UpdateLocalMotion(worldMove, localCamera != null ? localCamera.FacingYaw : yaw, flags);

            // Edge-triggered actions go reliably; hold/release movement is replaceable.
            if (Gojo && keyboard.hKey.wasPressedThisFrame)
            {
                SuppressMovementPrediction();
                SendAction(Technique.SimpleDomain);
            }
            if (keyboard.gKey.wasPressedThisFrame)
            {
                SuppressMovementPrediction();
                SendAction(Technique.Domain);
            }
            if (keyboard.cKey.wasPressedThisFrame) SendAction(Technique.Defense);
            if (keyboard.bKey.wasPressedThisFrame) SendAction(Technique.RepairBrain);
            if (keyboard.vKey.wasPressedThisFrame)
            {
                SuppressMovementPrediction();
                SendAction(Technique.AerialDash, (sbyte)((x + 1) + 3 * (z + 1)));
            }
            if (primary || secondary || special) SuppressMovementPrediction();
            if (Gojo && special) SendAction(Technique.Special);
            else
            {
                if (primary) SendAction(Technique.Primary);
                if (secondary && (Gojo || !primary)) SendAction(Technique.Secondary);
                if (!Gojo && special && !primary && !secondary) SendAction(Technique.Special);
                if (borrowWheel && !primary && !secondary && !special) SendAction(Technique.BorrowWheel);
            }

            if (mouse == null || (localCamera != null && !localCamera.AcceptsCombatMouse)) return;
            bool ctrl = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            if (mouse.leftButton.wasPressedThisFrame && (Gojo || !(primary || secondary || special || borrowWheel)))
            {
                SuppressMovementPrediction();
                SendAction(Technique.Punch, ctrl ? (sbyte)2 : shift ? (sbyte)1 : (sbyte)0);
            }
            if (mouse.rightButton.wasPressedThisFrame)
                SendAction(Technique.Focus);
            if (!adjustsRange) return;
            int steps = Mathf.RoundToInt(scroll);
            if (steps != 0) SendAction(Technique.Range, (sbyte)steps);
        }

        private void UpdateLocalMotion(Vector3 worldMove, float yaw, byte flags)
        {
            double now = Time.unscaledTimeAsDouble;
            float vertical = (flags & Descend) != 0 ? -1f : (flags & Ascend) != 0 ? 1f : 0f;
            bool chase = vertical >= 0f && (flags & ChaseAo) != 0 && ConfirmedAoTarget.HasValue;
            movementPrediction?.RecordFrame(worldMove, vertical, chase, now, Time.unscaledDeltaTime);
            if (Time.unscaledTime < nextInputAt) return;
            nextInputAt = Time.unscaledTime + 1f / 30f;
            if (++localMotionSequence == 0) localMotionSequence = 1;
            movementPrediction?.RecordSent(localMotionSequence, now);
            SubmitMotionRpc(new Vector2(worldMove.x, worldMove.z), yaw, flags, localMotionSequence);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        private void SubmitMotionRpc(Vector2 horizontalMove, float yaw, byte flags, uint sequence,
            RpcParams context = default)
        {
            if (!IsServer || Round.Value != RoundState.Active || context.Receive.SenderClientId != OwnerClientId ||
                !Finite(horizontalMove.x) || !Finite(horizontalMove.y) ||
                !Finite(yaw) || sequence == 0 ||
                (serverMotionSequence != 0 && unchecked((int)(sequence - serverMotionSequence)) <= 0))
            {
                return;
            }

            // No client-controlled teleport, HP, damage, movement delta-time or speed.
            serverMove = Vector3.ClampMagnitude(
                new Vector3(horizontalMove.x, 0f, horizontalMove.y), 1f);
            serverYaw = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            serverFlags = (byte)(flags & (Gojo ? Ascend | Descend | ChaseAo | Heal : Ascend | Descend | Heal));
            serverMotionSequence = sequence;
            lastMovementAt = Time.unscaledTime;
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable)]
        private void SubmitActionRpc(Technique ability, float yaw, float pitch, sbyte detail, bool firstPerson,
            RpcParams context = default)
        {
            int index = (int)ability;
            if (!IsServer || Round.Value != RoundState.Active || context.Receive.SenderClientId != OwnerClientId ||
                !Finite(yaw) || !Finite(pitch) || index >= (int)Technique.Count ||
                Health == null || Health.IsDefeated || Health.ActionsLocked ||
                Time.unscaledTime - lastActionAt[index] < (ability == Technique.Range ? .025f : .08f))
            {
#if DEVELOPMENT_BUILD
                if (IsServer && Diagnostics.NgoAgentDuel.Active) Diagnostics.NgoAgentDuel.RecordAction(this, ability.ToString(), "request rejected");
#endif
                return;
            }

            lastActionAt[index] = Time.unscaledTime;
            if (ability != Technique.Focus && ability != Technique.Range)
                recovery?.InterruptHealing();
            // Aim is bounded but range/damage/cooldowns remain determined by
            // the original local game components on the server.
            Vector3 aim = AimPoint(Mathf.Repeat(yaw + 180f, 360f) - 180f,
                Mathf.Clamp(pitch, -80f, 80f), firstPerson);
            bool accepted = false;
            switch (ability)
            {
                case Technique.RepairBrain:
                    accepted = recovery?.TryRepair() == true;
                    break;
                case Technique.AerialDash:
                    if (detail >= 0 && detail <= 8)
                    {
                        Quaternion orientation = Quaternion.Euler(0f, Mathf.Repeat(yaw + 180f, 360f) - 180f, 0f);
                        accepted = Motor?.TryAerialDash(orientation * new Vector3(detail % 3 - 1, 0f, detail / 3 - 1)) == true;
                    }
                    break;
                case Technique.Domain:
                    accepted = domain?.TryExpand() == true;
                    break;
                case Technique.SimpleDomain:
                    accepted = Gojo && simple?.TryToggle() == true;
                    break;
                case Technique.Punch:
                    if (detail < 0 || detail > 2) break;
                    bool hook = detail == 2 && combo != null && combo.empoweredHook != null;
                    accepted = combo != null && combo.isActiveAndEnabled
                        ? combo.RequestPunch(detail == 1 || hook, hook) : Punch?.TryPunch(detail == 1) == true;
                    break;
                case Technique.Focus:
                    accepted = Punch != null && blackFlash?.TryFocus(Punch.ImpactGrace) == true;
                    break;
                case Technique.Range:
                    accepted = Gojo && detail >= -3 && detail <= 3 && SelectedHeldSpell()?.TryAdjustRange(detail) == true;
                    break;
                case Technique.Primary:
                    accepted = Gojo ? ToggleHeldSpell(Ao, aim) : Dismantle?.TryFire(aim, true) == true;
                    if (!Gojo && accepted) PresentSukunaVoiceRpc(AttackKind.Dismantle);
                    break;
                case Technique.Secondary:
                    accepted = Gojo ? ToggleHeldSpell(Aka, aim) : Cleave?.TryCleave() == true;
                    if (!Gojo && accepted) PresentSukunaVoiceRpc(AttackKind.Cleave);
                    break;
                case Technique.Special:
                    accepted = Gojo ? Fusion?.TryToggle(aim, true) == true
                        : summon?.TrySummon(ClosestOpponent(), ClosestOpponent) == true;
#if DEVELOPMENT_BUILD
                    if (!Gojo && accepted && Diagnostics.NgoAgentDuel.Active)
                        Diagnostics.NgoAgentDuel.RecordSummon(this, summon.Active.Health);
#endif
                    break;
                case Technique.BorrowWheel:
                    accepted = !Gojo && summon?.TryBorrowWheel() == true;
                    break;
                case Technique.Defense:
                    accepted = Gojo ? Infinity?.TryToggle() == true : Amplification?.TryToggle() == true;
                    break;
            }
#if DEVELOPMENT_BUILD
            if (Diagnostics.NgoAgentDuel.Active)
                Diagnostics.NgoAgentDuel.RecordAction(this, ability.ToString(), accepted ? "accepted" : "unavailable");
#endif
        }

        private bool ToggleHeldSpell(HeldSpell spell, Vector3 aim)
        {
            if (spell == null || !spell.TryToggle(aim, true)) return false;
            rangeSelection = spell;
            return true;
        }

        private HeldSpell SelectedHeldSpell()
        {
            if (rangeSelection != null && rangeSelection.State == SpellState.Holding) return rangeSelection;
            if (Ao != null && Ao.State == SpellState.Holding) return Ao;
            return Aka != null && Aka.State == SpellState.Holding ? Aka : null;
        }

        private IEnumerable<Health> DomainTargets()
        {
            foreach (DuelNgoFighter enemy in lobby.Fighters())
            {
                if (enemy == this) continue;
                yield return enemy.Health;
                if (enemy.summon != null && enemy.summon.Active != null) yield return enemy.summon.Active.Health;
            }
        }

        private bool IsUnderDomainPressure(Health actor)
        {
            foreach (DuelNgoFighter enemy in lobby.Fighters())
                if (enemy != this && enemy.domain != null && enemy.domain.Threatens(actor)) return true;
            return false;
        }

        private Health ClosestOpponent()
        {
            Health closest = null;
            float distance = float.PositiveInfinity;
            foreach (DuelNgoFighter enemy in lobby.Fighters())
            {
                if (enemy == this || enemy.Health.IsDefeated || enemy.Health.IsDamageStopped) continue;
                float candidate = (enemy.transform.position - transform.position).sqrMagnitude;
                if (candidate >= distance) continue;
                distance = candidate;
                closest = enemy.Health;
            }
            return closest;
        }

        private void RefreshPunch()
        {
            bool active = Punch != null && Punch.IsAttacking && Round.Value == RoundState.Active;
            int strike = combo != null ? combo.StartedAttacks : 0;
            if (active && (!punchWasActive || strike != lastComboStrike))
            {
                // One host-measured allowance per punch. The client supplies no clock or RTT.
                Punch.ImpactGrace = OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId ? 0f :
                    Mathf.Min(MaxFocusTransit, NetworkManager.NetworkConfig.NetworkTransport
                        .GetCurrentRtt(OwnerClientId) * .0005f);
                double startedAt = NetworkManager.ServerTime.Time - Punch.AttackElapsed;
                punchContact.Value = blackFlash?.CanPromptFocus == true ? startedAt + Punch.WindupDuration : 0;
                focusWindowSeconds.Value = blackFlash != null ? blackFlash.WindowSeconds : 0.07f;
                PresentPunchRpc(combo != null ? combo.Stage : -1, Punch.IsEmpowered,
                    combo != null && combo.UsesEmpoweredClip, combo != null && combo.UsesHookClip,
                    startedAt, Punch.WindupDuration, Punch.RecoveryDuration);
            }
            else if ((!active || blackFlash?.CanPromptFocus != true) && punchContact.Value != 0)
                punchContact.Value = 0;
            punchWasActive = active;
            lastComboStrike = strike;
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        private void PresentDomainSlashRpc(Vector3 point)
        {
            if (pendingDomainSlashes.Count == DomainField.MaxVisibleSlashes) pendingDomainSlashes.Dequeue();
            pendingDomainSlashes.Enqueue(point);
        }

        private void OnBlackFlashLanded(DamageResult result)
        {
            Vector3 position = result.Target.transform.position + Vector3.up * 1.1f;
            position += (transform.position - result.Target.transform.position).normalized * 0.25f;
            if (IsClient) ShowBlackFlash(position);
            PresentBlackFlashRpc(position);
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        private void PresentBlackFlashRpc(Vector3 position) => ShowBlackFlash(position);

        private void ShowBlackFlash(Vector3 position)
        {
            if (BlackFlashContour != null && BlackFlashCore != null)
                BlackFlashBurst.Create(position, BlackFlashContour, BlackFlashCore);
        }

        private void OnCleaveContact(Bounds bounds, Vector3 targetForward)
        {
            PresentCleaveRpc(bounds.center, bounds.size, targetForward);
        }

        private void SetupCombatPresentation()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4f;
            source.maxDistance = 24f;
            punchAudio = gameObject.AddComponent<GojoImpactFeedback>();
            punchAudio.impactSource = source;
            punchAudio.basicImpactClip = BasicImpactClip;
            punchAudio.empoweredImpactClip = EmpoweredImpactClip;
            punchAudio.importedImpactGain = PunchImpactGain;
            punchAudio.hitStopEnabled = false;

            if (!Gojo) return;
            spellHands = GetComponentInChildren<GojoSpellHands>();
            spellAudio = GetComponent<SpellAudioPresentation>();
            spellAudio?.UseSpatialNetworkAudio();
            akaImpact = GetComponent<AkaImpactPresentation>();
            purpleImpact = GetComponent<MurasakiImpactPresentation>();
        }

        private void BindPresentationEvents(bool subscribe)
        {
            if (subscribe)
            {
                if (Punch != null) Punch.ImpactApplied += OnPunchImpact;
                if (!Gojo || Ao == null || Aka == null || Fusion == null) return;
                Ao.Created += ObserveAo;
                Ao.Launched += PresentAoLaunch;
                Aka.Created += ObserveAka;
                Aka.ReleaseQueued += PresentAkaAim;
                Aka.Launched += PresentAkaLaunch;
                if (spellChant != null) spellChant.Cancelled += SendCastCancellation;
                Fusion.Fused += ObservePurple;
                Fusion.ReleaseQueued += PresentPurpleAim;
                Fusion.Launched += PresentPurpleLaunch;
            }
            else
            {
                if (Punch != null) Punch.ImpactApplied -= OnPunchImpact;
                if (!Gojo || Ao == null || Aka == null || Fusion == null) return;
                Ao.Created -= ObserveAo;
                Ao.Launched -= PresentAoLaunch;
                Aka.Created -= ObserveAka;
                Aka.ReleaseQueued -= PresentAkaAim;
                Aka.Launched -= PresentAkaLaunch;
                if (spellChant != null) spellChant.Cancelled -= SendCastCancellation;
                Fusion.Fused -= ObservePurple;
                Fusion.ReleaseQueued -= PresentPurpleAim;
                Fusion.Launched -= PresentPurpleLaunch;
            }
        }

        private void ObserveAo(SpellOrb orb) => ObserveSpell(orb, AttackKind.Ao);

        private void ObserveAka(SpellOrb orb)
        {
            ObserveSpell(orb, AttackKind.Aka);
            orb.RemoteFusionCreated += PresentRemoteFusionRpc;
        }

        private void ObservePurple(SpellOrb orb)
        {
            ObserveSpell(orb, AttackKind.Murasaki);
            orb.FlightResolved += OnPurpleResolved;
        }

        private void ObserveSpell(SpellOrb orb, AttackKind kind)
        {
            orb.HitApplied += OnSpellHit;
            PresentSpellCastRpc(kind, false, orb.transform.position, Vector3.zero, NetworkManager.ServerTime.Time);
        }

        private void PresentAoLaunch(SpellOrb orb) => PresentSpellLaunch(AttackKind.Ao, orb);
        private void PresentAkaAim(Vector3 aimPoint, bool spatialAim) => PresentAkaAimRpc(aimPoint, spatialAim);
        private void PresentAkaLaunch(SpellOrb orb) => PresentSpellLaunch(AttackKind.Aka, orb);
        private void PresentPurpleAim(Vector3 aimPoint, bool spatialAim) => PresentPurpleAimRpc(aimPoint, spatialAim);
        private void PresentPurpleLaunch(SpellOrb orb) => PresentSpellLaunch(AttackKind.Murasaki, orb);
        private void PresentSpellLaunch(AttackKind kind, SpellOrb orb)
        {
#if DEVELOPMENT_BUILD
            if (Diagnostics.NgoAgentDuel.Active) Diagnostics.NgoAgentDuel.RecordAction(this, kind.ToString(), "launched");
#endif
            PresentSpellCastRpc(kind, true, orb.transform.position, orb.transform.forward, 0d);
        }

        private void SendCastCancellation(AttackKind kind)
        {
#if DEVELOPMENT_BUILD
            if (Diagnostics.NgoAgentDuel.Active) Diagnostics.NgoAgentDuel.RecordAction(this, kind.ToString(), "interrupted");
#endif
            if (IsSpawned) CancelSpellPresentationRpc(kind);
        }

        [Rpc(SendTo.NotServer)]
        private void CancelSpellPresentationRpc(AttackKind kind, RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId) return;
            spellHands?.CancelNetworkCast(kind);
            spellChant?.Cancel(kind);
        }

        private void OnSpellHit(SpellImpactResult hit)
        {
            if (!hit.Damage.Applied) return;
            ulong targetId = hit.Damage.Target.TryGetComponent(out NetworkObject target) && target.IsSpawned
                ? target.NetworkObjectId : ulong.MaxValue;
            PresentSpellHitRpc(hit.Damage.Attack.Kind, hit.Point, hit.Damage.Attack.Direction,
                hit.PushDirection, hit.KnockbackAccepted, targetId);
        }

        private void OnPurpleResolved(SpellFlightResolution result)
        {
            if (!result.Damage.Applied) PresentPurpleEndRpc(result.Point, result.Attack.Direction, false);
        }

        private void OnPunchImpact(AttackKind kind)
        {
            punchAudio?.PlayImpactSound(kind);
            PresentPunchImpactRpc(kind);
        }

        [Rpc(SendTo.NotServer)]
        private void PresentSukunaVoiceRpc(AttackKind kind, RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId) return;
            SukunaTechniqueVoice.Play(transform, kind);
        }

        [Rpc(SendTo.NotServer)]
        private void PresentAkaAimRpc(Vector3 aimPoint, bool spatialAim, RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId) return;
            spellHands?.StartAkaAim(aimPoint, spatialAim);
        }

        [Rpc(SendTo.NotServer)]
        private void PresentPurpleAimRpc(Vector3 aimPoint, bool spatialAim, RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId) return;
            spellHands?.StartPurpleAim(aimPoint, spatialAim);
        }

        [Rpc(SendTo.NotServer)]
        private void PresentSpellCastRpc(AttackKind kind, bool launched, Vector3 position, Vector3 direction,
            double startedAt, RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId) return;
            spellHands?.PresentNetworkCast(kind, launched, direction);
            spellAudio?.Play(kind, launched ? SpellAudioCue.Launch : SpellAudioCue.Creation, position);
            if (!launched) spellChant?.Present(kind, Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - startedAt)));
        }

        [Rpc(SendTo.NotServer)]
        private void PresentSpellHitRpc(AttackKind kind, Vector3 point, Vector3 direction, Vector3 push,
            bool knockback, ulong targetId, RpcParams context = default)
        {
            if (context.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId) return;
            spellAudio?.Play(kind, SpellAudioCue.Hit, point);
            if (kind == AttackKind.Murasaki) purpleImpact?.PresentResolution(point, direction, true);
            if (kind != AttackKind.Aka || akaImpact == null) return;
            var targets = NetworkManager.SpawnManager.SpawnedObjects;
            Health target = targets.TryGetValue(targetId, out var actor) ? actor.GetComponent<Health>() : null;
            akaImpact.PresentImpact(point, direction, push, target, knockback);
        }

        [Rpc(SendTo.NotServer)]
        private void PresentPurpleEndRpc(Vector3 point, Vector3 direction, bool hit, RpcParams context = default)
        {
            if (context.Receive.SenderClientId == Unity.Netcode.NetworkManager.ServerClientId)
                purpleImpact?.PresentResolution(point, direction, hit);
        }

        [Rpc(SendTo.NotServer)]
        private void PresentPunchImpactRpc(AttackKind kind, RpcParams context = default)
        {
            if (context.Receive.SenderClientId == Unity.Netcode.NetworkManager.ServerClientId)
                punchAudio?.PlayImpactSound(kind);
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Reliable)]
        private void PresentRemoteFusionRpc(Vector3 point)
        {
            if (AkaVisualSource == null || AkaVisualSource.RemoteFusionSource == null) return;
            remoteFusionViews.RemoveAll(view => view == null);
            var view = Instantiate(AkaVisualSource.RemoteFusionSource, point, Quaternion.identity);
            if (view.Initialize(transform, true)) remoteFusionViews.Add(view);
            else Destroy(view.gameObject);
        }

        private void ClearRemoteFusionViews()
        {
            foreach (RemoteMurasaki view in remoteFusionViews)
                if (view != null) Destroy(view.gameObject);
            remoteFusionViews.Clear();
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        private void PresentCleaveRpc(Vector3 center, Vector3 size, Vector3 targetForward)
        {
            CleaveHitVisual.Show(new Bounds(center, size), targetForward, transform.position);
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Reliable)]
        private void PresentPunchRpc(int stage, bool empowered, bool heavy, bool hook,
            double serverStart, float windup, float recovery)
        {
            // Presentation only. The hit and resource cost were resolved on the server.
            if (stage >= 0 && punchMotion != null && punchMotion.isActiveAndEnabled)
            {
                float elapsed = (float)Math.Max(0, NetworkManager.ServerTime.Time - serverStart);
                punchMotion.PresentNetworkStrike(stage, empowered, heavy, hook, elapsed, windup, recovery);
                return;
            }
            foreach (var presenter in GetComponentsInChildren<GojoMotionPresenter>(true))
            {
                if (presenter.isActiveAndEnabled) presenter.PlayOnlinePunch();
            }
        }

        private Vector3 AimPoint(float yaw, float pitch, bool firstPerson = false)
        {
            return DuelCameraOrbit.NetworkAimPoint(transform.position, yaw, pitch, firstPerson,
                DuelNgoCamera.EyeHeight(GetComponent<CharacterController>()));
        }

        private void RefreshAuthoritativeState()
        {
            if (Health != null && HealthPoints.Value != Health.CurrentHealth)
                HealthPoints.Value = Health.CurrentHealth;
            if (Energy != null && EnergyPoints.Value != Energy.CurrentEnergy)
                EnergyPoints.Value = Energy.CurrentEnergy;

            ReadOrb(Ao, AoPhase, AoPosition);
            ReadAoFlights();
            ReadOrb(Aka, AkaPhase, AkaPosition);
            akaStatus.Value = Aka?.AkaStatus ?? AkaAimStatus.None;
            ReadFusion(Fusion, PurplePhase, PurplePosition);
            RefreshDismantlePositions();
            heldRange.Value = SelectedHeldSpell()?.SelectedRange ?? 0f;
            if (domain != null && (domain.IsActive || domain.IsCasting))
            {
                domainCenter.Value = domain.Center;
                if (domain.IsActive && !domain.HasClosedBarrier)
                {
                    shrinePosition.Value = domain.ShrinePosition;
                    shrineYaw.Value = domain.ShrineYaw;
                }
            }
            domainActive.Value = domain != null && domain.IsActive;
            ClashProgress.Value = domainActive.Value ? domain.ClashProgress : 0;
            domainCasting.Value = domain != null && domain.IsCasting;
            domainProgress.Value = domain != null ? (byte)Mathf.RoundToInt(domain.CastProgress * 100f) : (byte)0;
            burnoutSeconds.Value = domain != null ? (byte)domain.BurnoutSeconds : (byte)0;
            healingOutput.Value = recovery != null ? (byte)recovery.OutputPercent : (byte)100;
            domainLocked.Value = recovery != null && recovery.DomainLocked;
            brainRepairs.Value = recovery != null ? (byte)recovery.RepairCount : (byte)0;
            actionsLocked.Value = Health != null && Health.ActionsLocked;
            dashActive.Value = Round.Value == RoundState.Active && Health != null && !Health.IsDefeated
                && !Health.ActionsLocked && Motor != null && (Motor.IsDashing || Motor.DashedThisTick);
            defenseActive.Value = (Infinity != null && Infinity.IsActive) ||
                (Amplification != null && Amplification.IsActive);
            simpleIntegrity.Value = simple != null ? simple.Integrity : (byte)0;
            simpleMovementLocked.Value = simple != null && simple.BlocksMovement;
            simplePressure.Value = simple != null && simple.UnderPressure;
            blackFlashCount.Value = blackFlash != null ? blackFlash.LandedCount : 0;

            MahoragaCombat active = summon != null ? summon.Active : null;
            ulong snapshot = summon?.AdaptationSnapshot ?? 0UL;
            if (mahoragaAdaptation.Value != snapshot)
                mahoragaAdaptation.Value = snapshot;
            if (summon != null)
            {
                borrowedWheelStatus.Value = new FixedString64Bytes(summon.BorrowedStatus);
                borrowedWheelAngle.Value = summon.BorrowedAngle;
            }
            summonHealth.Value = active != null && active.isActiveAndEnabled ? active.Health.CurrentHealth : 0;
            if (summonHealth.Value > 0)
            {
                summonPosition.Value = active.transform.position;
                summonYaw.Value = active.transform.eulerAngles.y;
                summonPose.Value = active.PoseHash;
                summonPoseRevision.Value = active.PoseRevision;
                summonLandingRevision.Value = active.LandingRevision;
                summonWheel.Value = active.WheelAngle;
                summonInfinityAdapted.Value = active.BypassesInfinity;
                summonWarning.Value = active.WarnsSlam;
            }
        }

        private void RefreshDismantlePositions()
        {
            if (Gojo || Dismantle == null) return;
            int count = 0;
            bool hasWorldSlash = false;
            foreach (SpellOrb shot in Dismantle.Shots)
            {
                if (shot == null || !shot.IsAvailable || !shot.IsLaunched) continue;
                Vector3 point = shot.transform.position;
                if (shot.Kind == AttackKind.MahoragaWorldSlash)
                {
                    hasWorldSlash = true;
                    worldSlashPosition.Value = point;
                    continue;
                }
                if (count == dismantlePositions.Count) dismantlePositions.Add(point);
                else if ((dismantlePositions[count] - point).sqrMagnitude > .001f)
                    dismantlePositions[count] = point;
                count++;
            }
            while (dismantlePositions.Count > count)
                dismantlePositions.RemoveAt(dismantlePositions.Count - 1);
            worldSlashVisible.Value = hasWorldSlash;
        }

        private void RefreshTechniqueViews()
        {
            bool burnedOut = BurnoutSeconds > 0;
            if (burnedOut && !burnoutPresented) spellHands?.ClearNetworkHeldSpells();
            burnoutPresented = burnedOut;
            float progress = domainProgress.Value / 100f;
            punchMotion?.SetDomainCastProgress(domainCasting.Value ? domain?.CastMotionProgress(progress) ?? progress : -1f);
            if (Round.Value == RoundState.Active) domain?.PresentCastVoice(domainCasting.Value, progress, DomainActive);
            else domain?.StopCastAudio();
            float growth = domainCasting.Value && domain != null ? domain.BarrierGrowth(progress) : 0f;
            if (growth > 0f)
            {
                if (domainPreview == null) domainPreview = domain.CreatePreview(domainCenter.Value);
                domainPreview.SetGrowth(growth);
            }
            else if (domainPreview != null)
            {
                Destroy(domainPreview.gameObject);
                domainPreview = null;
            }
            Infinity?.ShowIndicator(Defending);
            Amplification?.ShowIndicator(Defending);
            if (DomainActive && domainView == null && domain != null)
                domainView = domain.CreatePresentation(domainCenter.Value, shrinePosition.Value, shrineYaw.Value);
            if (!DomainActive && domainView != null)
            {
                domainView.gameObject.SetActive(false);
                Destroy(domainView.gameObject);
                domainView = null;
                pendingDomainSlashes.Clear();
            }
            if (domainView != null)
            {
                while (pendingDomainSlashes.TryDequeue(out Vector3 point)) domainView.FlashSlash(point);
            }
            if (simpleIntegrity.Value > 0 && simpleView == null && simple != null)
            {
                simpleView = simple.CreatePresentation();
                simple.PresentActivation();
            }
            if (simpleView != null)
            {
                if (simpleIntegrity.Value > 0)
                    simpleView.ShowIntegrity(simpleIntegrity.Value / 100f, simplePressure.Value);
                else
                {
                    simpleView.Collapse();
                    simpleView = null;
                }
            }

            summon?.PresentBorrowedWheel(Round.Value == RoundState.Active && borrowedWheelStatus.Value.Length != 0,
                borrowedWheelAngle.Value);
            if (summonHealth.Value <= 0)
            {
                if (summonView != null) Destroy(summonView.gameObject);
                summonView = null;
                return;
            }
            Quaternion facing = Quaternion.Euler(0f, summonYaw.Value, 0f);
            if (summonView == null) summonView = summon.CreatePresentation(summonPosition.Value, facing);
            float blend = 1f - Mathf.Exp(-20f * Time.deltaTime);
            summonView.transform.SetPositionAndRotation(Vector3.Lerp(summonView.transform.position,
                summonPosition.Value, blend), Quaternion.Slerp(summonView.transform.rotation, facing, blend));
            summonView.Present(summonPose.Value, summonPoseRevision.Value, summonLandingRevision.Value,
                summonWheel.Value, summonWarning.Value);
            summonView.PresentAdaptedEnergy(summonInfinityAdapted.Value);
        }

        private static void ReadFusion(MurasakiSpell fusion, NetworkVariable<byte> phase,
            NetworkVariable<Vector3> position)
        {
            byte next = fusion != null ? (byte)fusion.State : (byte)0;
            if (phase.Value != next) phase.Value = next;
            SpellOrb orb = fusion != null ? fusion.ActiveOrb : null;
            if (orb != null && Vector3.Distance(position.Value, orb.transform.position) >= .035f)
                position.Value = orb.transform.position;
        }

        private static void ReadOrb(HeldSpell spell, NetworkVariable<byte> phase, NetworkVariable<Vector3> position)
        {
            byte next = spell != null ? (byte)spell.State : (byte)0;
            if (phase.Value != next) phase.Value = next;
            SpellOrb orb = spell != null ? spell.ActiveOrb : null;
            if (orb != null && Vector3.Distance(position.Value, orb.transform.position) >= .035f)
                position.Value = orb.transform.position;
        }

        private void ReadAoFlights()
        {
            if (Ao == null) return;
            int index = 0;
            foreach (SpellOrb flight in Ao.AoFlights)
            {
                if (flight == null || !flight.IsAvailable) continue;
                while (index < aoFlights.Count && aoFlights[index].Id != flight.FlightId)
                    aoFlights.RemoveAt(index);

                var state = new AoFlightState
                {
                    Id = flight.FlightId,
                    Phase = flight.FlightState,
                    Position = flight.transform.position
                };
                if (index == aoFlights.Count) aoFlights.Add(state);
                else
                {
                    AoFlightState previous = aoFlights[index];
                    if (state.Phase != previous.Phase || (state.Position - previous.Position).sqrMagnitude >= .035f * .035f)
                        aoFlights[index] = state;
                }
                index++;
            }
            while (aoFlights.Count > index) aoFlights.RemoveAt(aoFlights.Count - 1);
        }

        private void RefreshAoProxies()
        {
            bool holding = AoPhase.Value == (byte)SpellState.Holding;
            if (holding && heldBlueProxy == null)
                heldBlueProxy = new DuelNgoOrbProxy(AoVisualSource, "Held Ao", Color.cyan, false);
            heldBlueProxy?.Render(holding ? (byte)SpellState.Holding : (byte)SpellState.Empty, AoPosition.Value,
                spellHands?.AoHeldAnchor, spellHands?.AoHeldScale ?? 1f);

            shownBlueFlights.Clear();
            foreach (AoFlightState flight in aoFlights)
            {
                shownBlueFlights.Add(flight.Id);
                if (!launchedBlueProxies.TryGetValue(flight.Id, out DuelNgoOrbProxy proxy))
                {
                    proxy = new DuelNgoOrbProxy(AoVisualSource, "Ao", Color.cyan, true);
                    launchedBlueProxies.Add(flight.Id, proxy);
                }
                proxy.Render((byte)flight.Phase, flight.Position, null, 1f);
            }

            expiredBlueFlights.Clear();
            foreach (var flight in launchedBlueProxies)
            {
                if (shownBlueFlights.Contains(flight.Key)) continue;
                flight.Value.Dispose();
                expiredBlueFlights.Add(flight.Key);
            }
            foreach (long id in expiredBlueFlights) launchedBlueProxies.Remove(id);
        }

        private void RefreshProxyOrbs()
        {
            if (!Gojo) return;
            RefreshAoProxies();
            if (AkaPhase.Value != (byte)SpellState.Empty && redProxy == null)
                redProxy = new DuelNgoOrbProxy(AkaVisualSource, "Aka", Color.red, false);
            if (PurplePhase.Value != (byte)SpellState.Empty && purpleProxy == null)
                purpleProxy = new DuelNgoOrbProxy(PurpleVisualSource, "Murasaki", Color.magenta, false);

            redProxy?.Render(AkaPhase.Value, AkaPosition.Value, spellHands?.AkaHeldAnchor, spellHands?.AkaHeldScale ?? 1f);
            purpleProxy?.Render(PurplePhase.Value, PurplePosition.Value, spellHands?.PurpleHeldAnchor, spellHands?.PurpleHeldScale ?? 1f);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
