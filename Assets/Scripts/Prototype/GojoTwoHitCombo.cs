using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PunchAttack))]
    [DefaultExecutionOrder(50)]
    public sealed class GojoTwoHitCombo : MonoBehaviour
    {
        public AnimationClip jab, straight;
        // Optional current-scene single heavy strike. Null retains the legacy empowered jab.
        public AnimationClip empoweredPunch;
        public AnimationClip empoweredHook;
        public bool useOriginalStrikePlayback;
        public bool trimDuelStrikes;
        public AnimationClip leftKickOverride, rightKickOverride;
        public AnimationClip hookOverride;
        [Range(0.05f, 0.95f)] public float kickContact = 0.44f;
        [Range(0.05f, 0.95f)] public float fifthStrikeContact = 0.38f;
        [Range(0.05f, 0.95f)] public float hookContact = 0.55f;
        [Min(0.1f)] public float empoweredPlaybackSpeed = 1f;
        [Min(0.1f)] public float empoweredRecoveryMultiplier = 1f;
        [Range(0.05f, 0.95f)] public float empoweredContact = 0.55f;
        [Min(0.1f)] public float playbackSpeed = 1.25f;
        // Defaults preserve older scenes. The current practice scene opts into
        // faster return phases without cutting frames from the original clips.
        [Min(0.1f)] public float straightSpeedMultiplier = 1f;
        [Min(0.1f)] public float jabRecoveryMultiplier = 1f;
        [Min(0.1f)] public float straightRecoveryMultiplier = 1f;
        [Range(0.05f, 0.95f)] public float jabContact = 0.60f;
        [Range(0.05f, 0.95f)] public float straightContact = 0.50f;
        [Range(0f, 0.5f)] public float followupGrace = 0.20f;

        private PunchAttack punch;
        private Health health;
        private CombatantDefeat life;
        private bool waitingForEnd;
        private float followupUntil = -1f;
        private bool lastEmpowered;
        private AnimationClip activeClip;
        private Vector3 activeSourceWindow;
        private AnimationClip leftKick, rightKick, leftHook;
        private CombatMotion combatMotion;
        // One early input slot per strike. Use game time (the same clock
        // as PunchAttack) so slow-motion/pause cannot age or accelerate it.
        internal const float EarlyBufferAllowance = .12f;
        internal static float BufferWindow(float grace)
        {
            if (grace <= 0f) return 0f;
            return Mathf.Max(grace, Mathf.Min(.45f, grace + EarlyBufferAllowance));
        }

        internal static bool InsideBufferWindow(float remaining, float grace)
            => grace > 0f && remaining <= BufferWindow(grace);

        private const float TrimmedStrikeSpeed = 1.5f;
        private const float TrimmedKickSpeed = 1.8f;
        private static readonly int[] DuelStrikeDamage = { 20, 24, 26, 28, 32, 40 };
        // Source frames removed from preparation and recovery, in combo order.
        private static readonly Vector2Int[] TrimmedFrames =
        {
            new(5, 5), new(3, 4), new(8, 25), new(8, 25), new(4, 6), new(11, 10)
        };

        public int Stage { get; private set; } = -1;
        public int StartedAttacks { get; private set; }
        public bool FollowupBuffered { get; private set; }
        public bool UsesEmpoweredClip { get; private set; }
        public bool UsesHookClip => activeClip != null && activeClip == empoweredHook;
        public PunchAttack Punch => punch;
        public float ActivePlaybackSpeed { get; private set; } = 1.25f;
        public float ActiveRecoverySpeed { get; private set; } = 1.25f;
        public float SourceTime
        {
            get
            {
                var clip = CurrentClip;
                if (clip == null) return 0f;
                if (punch == null || !punch.IsAttacking) return activeClip != null ? activeSourceWindow.z : clip.length;
                float elapsed = punch.AttackElapsed;
                // Both phases meet at the exact sampled contact pose. Snapshot
                // rates are immutable until the next accepted strike, including
                // when Inspector values change while the current strike plays.
                float preparation = Mathf.Min(elapsed, punch.WindupDuration) * ActivePlaybackSpeed;
                float recovery = Mathf.Max(0f, elapsed - punch.WindupDuration) * ActiveRecoverySpeed;
                return Mathf.Min(activeSourceWindow.z, activeSourceWindow.x + preparation + recovery);
            }
        }
        public AnimationClip CurrentClip => Stage >= 0 && activeClip != null ? activeClip : Stage == 1 ? straight : jab;
        internal float ImpactSourceTime => activeSourceWindow.y;
        internal bool SixHitEnabled => DuelClip(2) != null && DuelClip(3) != null && DuelClip(4) != null && empoweredPunch != null;
        private int LastStage => SixHitEnabled ? DuelStrikeDamage.Length - 1 : 1;
        private bool CanAct => isActiveAndEnabled && punch != null && punch.isActiveAndEnabled
            && health != null && !health.IsDefeated && !health.IsDamageStopped && !health.ActionsLocked
            && (!SixHitEnabled || combatMotion == null || !combatMotion.IsKnockedBack)
            && (life == null || !life.IsStopped);

        private void Awake()
        {
            punch = GetComponent<PunchAttack>();
            health = GetComponent<Health>();
            life = GetComponent<CombatantDefeat>();
            combatMotion = GetComponent<CombatMotion>();
        }

        internal void EnableDuelCombo()
        {
            if (SixHitEnabled) return;
            foreach (var clip in Resources.LoadAll<AnimationClip>("DuelCombat/DuelRoundhouse"))
            {
                if (clip.name == "LeftKick") leftKick = clip;
                else if (clip.name == "RightKick") rightKick = clip;
            }
            foreach (var clip in Resources.LoadAll<AnimationClip>("DuelCombat/DuelHook"))
                if (clip.name == "LeftHook") leftHook = clip;
        }

        internal AnimationClip DuelClip(int stage) => stage switch
        {
            0 => jab,
            1 => straight,
            2 => leftKickOverride != null ? leftKickOverride : leftKick,
            3 => rightKickOverride != null ? rightKickOverride : rightKick,
            4 => hookOverride != null ? hookOverride : leftHook,
            5 => empoweredPunch,
            _ => null
        };

        internal float DuelContact(int stage) => stage switch
        {
            0 => jabContact,
            1 => straightContact,
            2 or 3 => kickContact,
            4 => fifthStrikeContact,
            _ => empoweredContact
        };

        // x/y/z are source seconds for the first frame, contact, and last frame.
        internal Vector3 StrikeWindow(AnimationClip clip, int stage, float contact)
        {
            float impact = clip.length * contact;
            if (!trimDuelStrikes || !SixHitEnabled || stage < 0 || stage >= TrimmedFrames.Length || clip.frameRate <= 0f)
                return new Vector3(0f, impact, clip.length);

            Vector2Int trim = TrimmedFrames[stage];
            float frameSeconds = 1f / clip.frameRate;
            float start = Mathf.Clamp(impact - frameSeconds, 0f, trim.x * frameSeconds);
            float end = Mathf.Min(clip.length, Mathf.Max(impact + frameSeconds, clip.length - trim.y * frameSeconds));
            return new Vector3(start, impact, end);
        }

        internal static float SampleStrikeWindow(Vector3 window, float elapsed, float windup, float recovery)
        {
            if (elapsed <= windup)
                return Mathf.Lerp(window.x, window.y, elapsed / Mathf.Max(.001f, windup));
            return Mathf.Lerp(window.y, window.z, (elapsed - windup) / Mathf.Max(.001f, recovery));
        }

        public bool RequestPunch(bool empowered = false, bool hook = false)
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return false;
            if (!CanAct) { CancelChain(); return false; }
            if (SixHitEnabled) empowered = false;
            int previousStarts = StartedAttacks;
            Synchronize();
            // A queued input may just have started its next strike. Do not
            // let the same new request also queue a further strike.
            if (StartedAttacks != previousStarts) return false;
            if (punch.IsAttacking)
            {
                if (empowered || Stage < 0 || Stage >= LastStage || lastEmpowered || FollowupBuffered) return false;
                if (SixHitEnabled && !InsideBufferWindow(
                    punch.WindupDuration + punch.RecoveryDuration - punch.AttackElapsed, followupGrace))
                    return false;
                FollowupBuffered = true;
                return true;
            }
            if (empowered) return Begin(0, true, hook);
            return Begin(Stage >= 0 && Stage < LastStage && !lastEmpowered && Time.time <= followupUntil ? Stage + 1 : 0, false);
        }

        private bool Begin(int stage, bool empowered, bool hook = false)
        {
            AnimationClip heavyClip = hook ? empoweredHook : empoweredPunch;
            bool heavy = empowered && heavyClip != null;
            AnimationClip clip = SixHitEnabled ? DuelClip(stage) : heavy ? heavyClip : stage == 1 ? straight : jab;
            bool trimmed = trimDuelStrikes && SixHitEnabled;
            bool uniformSpeed = trimmed || useOriginalStrikePlayback;
            bool kick = SixHitEnabled && (stage == 2 || stage == 3);
            float baseSpeed = trimmed ? (kick ? TrimmedKickSpeed : TrimmedStrikeSpeed)
                : useOriginalStrikePlayback ? 1f : SixHitEnabled && stage >= 2 && stage <= 4 ? 2.8f
                : heavy || (SixHitEnabled && stage == 5) ? empoweredPlaybackSpeed : playbackSpeed;
            if (!CanAct || clip == null || clip.length <= 0f || float.IsNaN(baseSpeed) || float.IsInfinity(baseSpeed)
                || (heavy && baseSpeed <= 0f)) return false;
            float strikeMultiplier = uniformSpeed || heavy ? 1f : stage == 1 ? straightSpeedMultiplier : 1f;
            float recoveryMultiplier = uniformSpeed ? 1f : heavy ? empoweredRecoveryMultiplier : stage == 1 ? straightRecoveryMultiplier : jabRecoveryMultiplier;
            if (!ValidMultiplier(strikeMultiplier) || !ValidMultiplier(recoveryMultiplier)) return false;
            float acceptedSpeed = Mathf.Max(0.1f, baseSpeed) * strikeMultiplier;
            float acceptedRecoverySpeed = acceptedSpeed * recoveryMultiplier;
            if (!ValidMultiplier(acceptedSpeed) || !ValidMultiplier(acceptedRecoverySpeed)) return false;
            Vector3 window = StrikeWindow(clip, stage, SixHitEnabled ? DuelContact(stage)
                : heavy ? (hook ? hookContact : empoweredContact) : stage == 1 ? straightContact : jabContact);
            float contact = (window.y - window.x) / acceptedSpeed;
            float recovery = (window.z - window.y) / acceptedRecoverySpeed;
            bool accepted = SixHitEnabled
                ? punch.TryDuelStrike(contact, recovery, DuelStrikeDamage[stage], kick)
                : punch.TryPunchTimed(empowered, contact, recovery);
            if (!accepted) return false;
            Stage = stage;
            UsesEmpoweredClip = heavy;
            activeClip = clip;
            activeSourceWindow = window;
            ActivePlaybackSpeed = acceptedSpeed;
            ActiveRecoverySpeed = acceptedRecoverySpeed;
            lastEmpowered = empowered;
            waitingForEnd = true;
            FollowupBuffered = false;
            followupUntil = -1f;
            StartedAttacks++;
            return true;
        }

        private static bool ValidMultiplier(float value)
        {
            return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            Synchronize();
        }

        private void Synchronize()
        {
            if (!CanAct) { CancelChain(); return; }
            if (waitingForEnd && !punch.IsAttacking)
            {
                waitingForEnd = false;
                if (!punch.LastAttackCompleted) { ResetChain(); return; }
                if (Stage >= 0 && Stage < LastStage && !lastEmpowered)
                {
                    if (FollowupBuffered)
                    {
                        FollowupBuffered = false;
                        if (!Begin(Stage + 1, false)) ResetChain();
                    }
                    else followupUntil = Time.time + followupGrace;
                }
                else ResetChain();
            }
            if (!waitingForEnd && Stage >= 0 && Time.time > followupUntil) ResetChain();
        }

        private void CancelChain()
        {
            if (waitingForEnd && punch != null && punch.IsAttacking) punch.CancelAttack();
            ResetChain();
        }

        private void ResetChain()
        {
            Stage = -1;
            UsesEmpoweredClip = false;
            activeClip = null;
            waitingForEnd = false;
            FollowupBuffered = false;
            followupUntil = -1f;
        }

        private void OnDisable()
        {
            if (waitingForEnd && punch != null) punch.CancelAttack();
            ResetChain();
        }
    }
}
