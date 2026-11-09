using System;
using JujutsuDuel.Prototype;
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

        private Vector3 serverMove;
        private float serverYaw;
        private float serverPitch;
        private byte serverFlags;
        private float lastMovementAt = -10f;
        // Per-ability throttle: simultaneous distinct Q/E/F/C input is legal locally.
        private readonly float[] lastActionAt = { -10f, -10f, -10f, -10f, -10f };
        private float lastStepAt = -10f;
        private bool pendingServerStep;
        private float nextInputAt;
        private DuelNgoOrbProxy blueProxy;
        private DuelNgoOrbProxy redProxy;
        private DuelNgoOrbProxy purpleProxy;

        private const byte Ascend = 1, Descend = 2;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            // Original PlayerInputReader must NEVER read keyboard for proxies.
            var localInput = GetComponent<PlayerInputReader>();
            if (localInput != null)
            {
                localInput.enabled = false;
            }

            if (IsServer)
            {
                if (Motor != null)
                {
                    Motor.EnableAerialCombat(Gojo ? CombatCharacter.Gojo : CombatCharacter.Sukuna);
                }
                serverYaw = transform.eulerAngles.y;
                RefreshAuthoritativeState();
            }
            else
            {
                // Non-authoritative clients render the rig; Unity local combat methods
                // must not also simulate, spend energy or apply damage on those peers.
                DisableProxySimulation();
            }

            Debug.Log("[NGO LAN] PLAYER_SPAWN id=" + OwnerClientId +
                " gojo=" + Gojo + " server=" + IsServer + " owner=" + IsOwner +
                " health=" + HealthPoints.Value + " energy=" + EnergyPoints.Value);
            if (IsOwner && IsClient)
            {
                DuelNgoCamera.AttachTo(this);
            }

            if (!IsServer)
            {
                HealthPoints.OnValueChanged += OnProxyHealthChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) StopCombat();
            HealthPoints.OnValueChanged -= OnProxyHealthChanged;
            blueProxy?.Dispose();
            redProxy?.Dispose();
            purpleProxy?.Dispose();
            blueProxy = redProxy = purpleProxy = null;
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
            if (TryGetComponent(out CombatantDefeat life) && !life.IsStopped)
            {
                life.StopCombat();
            }
        }

        private void OnProxyHealthChanged(int previous, int next)
        {
            if (next >= previous) return;
            var hitMotion = GetComponentInChildren<SukunaHitMotion>(true);
            if (hitMotion != null) hitMotion.PlayNetworkHit();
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
            if (IsSpawned && IsOwner && IsClient && Round.Value == RoundState.Active && HealthPoints.Value > 0)
            {
                CollectLocalInput();
            }
        }

        private void LateUpdate()
        {
            if (IsSpawned && IsClient && !IsServer)
            {
                RefreshProxyOrbs();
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
                pendingServerStep = false;
                RefreshAuthoritativeState();
                return;
            }

            if (Time.unscaledTime - lastMovementAt > .30f)
            {
                serverMove = Vector3.zero;
                serverFlags = 0;
            }

            Vector3 aim = AimPoint(serverYaw, serverPitch);
            Vector3? orbTarget = null;
            if (Gojo)
            {
                // The local X-to-blue dash is intentionally excluded from this first test.
                // We must not fabricate a different ability in the network adapter.
            }
            // Consume a reliable Sukuna step exactly once on the authoritative tick.
            bool step = pendingServerStep;
            pendingServerStep = false;
            Motor.TickAerial(serverMove, aim, Time.fixedDeltaTime,
                (serverFlags & Ascend) != 0,
                step,
                (serverFlags & Descend) != 0, orbTarget);
            RefreshAuthoritativeState();
        }

        private void CollectLocalInput()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            Camera camera = Camera.main;
            Vector3 look = camera != null ? camera.transform.forward : transform.forward;
            Vector3 planar = Vector3.ProjectOnPlane(look, Vector3.up).normalized;
            if (planar.sqrMagnitude < .01f) planar = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, planar);

            float x = (keyboard.dKey.isPressed ? 1f : 0f) -
                      (keyboard.aKey.isPressed ? 1f : 0f);
            float z = (keyboard.wKey.isPressed ? 1f : 0f) -
                      (keyboard.sKey.isPressed ? 1f : 0f);
            Vector3 worldMove = Vector3.ClampMagnitude(right * x + planar * z, 1f);
            float yaw = Mathf.Atan2(planar.x, planar.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(Mathf.Clamp(look.normalized.y, -.99f, .99f)) * Mathf.Rad2Deg;

            byte flags = 0;
            if (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed) flags |= Descend;
            else if (Gojo && keyboard.spaceKey.isPressed) flags |= Ascend;

            // Unlike 30 Hz replaceable movement, Sukuna's one-frame air step
            // must use a reliable edge-triggered command, not a sampled flag.
            if (!Gojo && keyboard.spaceKey.wasPressedThisFrame)
            {
                SubmitStepRpc();
            }

            if (Time.unscaledTime >= nextInputAt)
            {
                nextInputAt = Time.unscaledTime + 1f / 30f;
                SubmitMotionRpc(new Vector2(worldMove.x, worldMove.z), yaw, pitch, flags);
            }

            // Edge-triggered actions go reliably; hold/release movement is replaceable.
            if (keyboard.qKey.wasPressedThisFrame) SubmitActionRpc(0, yaw, pitch);
            if (keyboard.eKey.wasPressedThisFrame) SubmitActionRpc(1, yaw, pitch);
            if (keyboard.fKey.wasPressedThisFrame) SubmitActionRpc(2, yaw, pitch);
            if (keyboard.cKey.wasPressedThisFrame) SubmitActionRpc(3, yaw, pitch);

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                SubmitActionRpc(4, yaw, pitch);
            }
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        private void SubmitMotionRpc(Vector2 horizontalMove, float yaw, float pitch, byte flags, RpcParams context = default)
        {
            if (!IsServer || Round.Value != RoundState.Active || context.Receive.SenderClientId != OwnerClientId ||
                !Finite(horizontalMove.x) || !Finite(horizontalMove.y) ||
                !Finite(yaw) || !Finite(pitch))
            {
                return;
            }

            // No client-controlled teleport, HP, damage, movement delta-time or speed.
            serverMove = Vector3.ClampMagnitude(
                new Vector3(horizontalMove.x, 0f, horizontalMove.y), 1f);
            serverYaw = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            serverPitch = Mathf.Clamp(pitch, -80f, 80f);
            serverFlags = (byte)(flags & (Ascend | Descend));
            if (!Gojo) serverFlags = (byte)(serverFlags & ~Ascend);
            lastMovementAt = Time.unscaledTime;
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable)]
        private void SubmitStepRpc(RpcParams context = default)
        {
            if (!IsServer || Round.Value != RoundState.Active || Gojo || context.Receive.SenderClientId != OwnerClientId ||
                Motor == null || Health == null || Health.IsDefeated || Health.ActionsLocked ||
                Time.unscaledTime - lastStepAt < .10f)
            {
                return;
            }
            lastStepAt = Time.unscaledTime;
            pendingServerStep = true;
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable)]
        private void SubmitActionRpc(byte ability, float yaw, float pitch, RpcParams context = default)
        {
            if (!IsServer || Round.Value != RoundState.Active || context.Receive.SenderClientId != OwnerClientId ||
                !Finite(yaw) || !Finite(pitch) || ability > 4 ||
                Health == null || Health.IsDefeated || Health.ActionsLocked ||
                Time.unscaledTime - lastActionAt[ability] < .08f)
            {
                return;
            }

            lastActionAt[ability] = Time.unscaledTime;
            // Aim is bounded but range/damage/cooldowns remain determined by
            // the original local game components on the server.
            Vector3 aim = AimPoint(Mathf.Repeat(yaw + 180f, 360f) - 180f,
                Mathf.Clamp(pitch, -80f, 80f));
            if (ability == 4)
            {
                if (Punch != null && Punch.TryPunch())
                    PresentPunchRpc();
                return;
            }
            if (Gojo)
            {
                if (ability == 0 && Ao != null) Ao.TryToggle(aim, true);
                else if (ability == 1 && Aka != null) Aka.TryToggle(aim, true);
                else if (ability == 2 && Fusion != null) Fusion.TryToggle(aim, true);
                else if (ability == 3 && Infinity != null) Infinity.TryToggle();
            }
            else
            {
                if (ability == 0 && Dismantle != null) Dismantle.TryFire(aim, true);
                else if (ability == 1 && Cleave != null) Cleave.TryCleave();
                else if (ability == 3 && Amplification != null) Amplification.TryToggle();
            }
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Reliable)]
        private void PresentPunchRpc()
        {
            // Presentation only. The hit and resource cost were resolved on the server.
            foreach (var presenter in GetComponentsInChildren<GojoMotionPresenter>(true))
            {
                if (presenter.isActiveAndEnabled) presenter.PlayOnlinePunch();
            }
        }

        private Vector3 AimPoint(float yaw, float pitch)
        {
            float y = yaw * Mathf.Deg2Rad;
            float p = pitch * Mathf.Deg2Rad;
            var direction = new Vector3(Mathf.Sin(y) * Mathf.Cos(p),
                Mathf.Sin(p), Mathf.Cos(y) * Mathf.Cos(p));
            return transform.position + Vector3.up * 1.4f + direction * 22f;
        }

        private void RefreshAuthoritativeState()
        {
            if (Health != null && HealthPoints.Value != Health.CurrentHealth)
                HealthPoints.Value = Health.CurrentHealth;
            if (Energy != null && EnergyPoints.Value != Energy.CurrentEnergy)
                EnergyPoints.Value = Energy.CurrentEnergy;

            ReadOrb(Ao, AoPhase, AoPosition);
            ReadOrb(Aka, AkaPhase, AkaPosition);
            ReadFusion(Fusion, PurplePhase, PurplePosition);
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

        private void RefreshProxyOrbs()
        {
            if (!Gojo) return;
            if (AoPhase.Value != (byte)SpellState.Empty && blueProxy == null)
                blueProxy = new DuelNgoOrbProxy(AoVisualSource, "Ao", Color.cyan, true);
            if (AkaPhase.Value != (byte)SpellState.Empty && redProxy == null)
                redProxy = new DuelNgoOrbProxy(AkaVisualSource, "Aka", Color.red, false);
            if (PurplePhase.Value != (byte)SpellState.Empty && purpleProxy == null)
                purpleProxy = new DuelNgoOrbProxy(PurpleVisualSource, "Murasaki", Color.magenta, false);

            blueProxy?.Render(AoPhase.Value, AoPosition.Value);
            redProxy?.Render(AkaPhase.Value, AkaPosition.Value);
            purpleProxy?.Render(PurplePhase.Value, PurplePosition.Value);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
