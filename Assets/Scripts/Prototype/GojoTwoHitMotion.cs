using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(150)]
    public sealed class GojoTwoHitMotion : MonoBehaviour
    {
        public Animator animator;
        public Transform actor;
        public GojoTwoHitCombo combo;
        public PlayerMotor motor;
        public Health health;
        public CombatantDefeat life;
        public GojoPunchReview corrections;
        public AnimationClip idle, walk;
        public RuntimeAnimatorController jabController;
        public GameObject leftEmpoweredFist, rightEmpoweredFist;
        internal const float GroundRunPlaybackScale = .5f;

        public float referenceWalkSpeed = 5.5f, blendSeconds = 0.15f;
        // Opt-in for the current practice scene; older comparison scenes retain
        // their original full-body presentation and source timing.
        public bool keepMovingLegs;
        public bool correctAttackFacing = true;
        [Min(0.01f)] public float movingLegBlendSeconds = 0.1f;
        [Min(0.25f)] public float maxDashWalkRate = 2f;

        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable idlePlayable, walkPlayable, straightPlayable, empoweredPlayable;
        private AnimationClipPlayable hookPlayable;
        private AnimationClipPlayable domainCastPlayable;
        private AnimationClip domainCastClip;
        private GojoV10DomainPose domainPose;
        private SukunaEnmatenPose enmatenPose;
        private float domainProgress = -1f, domainWeight;
        private Transform chest, leftThigh, rightThigh, leftShin, rightShin;
        private Transform leftFoot, rightFoot, leftToes, rightToes;
        private CombatMotion combatMotion;
        private bool isGojo;
        private Vector3 airVelocity;
        private float groundDashWeight;
        private const float GroundDashBlendIn = .045f;
        private const float GroundDashBlendOut = .10f;
        private const float GroundDashLift = .16f;
        private const int DomainInput = 6;
        private const int FirstDuelStrikeInput = 7;
        private readonly AnimationClipPlayable[] duelStrikes = new AnimationClipPlayable[4];
        private SukunaHitMotion hitMotion;
        private GojoV10FingerMotion fingerMotion;
        private MixamoRigMotion mixamoMotion, runMotion;
        private AnimationClipPlayable movingLegPlayable;
        private AnimationLayerMixerPlayable legMixer;
        private AvatarMask movingLegMask;
        private Transform hips;
        private Transform heavyHead;
        private Vector3 heavyHeadForwardAxis;
        private AnimatorControllerPlayable jabPlayable;
        private Vector3 previous;
        private double idleTime, walkTime;
        private float attackWeight, walkWeight, straightWeight, empoweredWeight;
        private Quaternion neutralVisualRotation;
        private bool hasVisualBasis;
        private const float V10DomainFacingYaw = -14f;
        private const float HeavyEntryBlendSeconds = 0.1f;
        private const float HeavyPullbackRightYaw = 15f;
        private bool networkPresentation;
        private bool networkStrike;
        private int networkStage;
        private bool networkEmpowered, networkHeavy, networkHook;
        private float networkStart, networkWindup, networkRecovery;
        private Vector3 networkSourceWindow;

        internal void UseNetworkPresentation() => networkPresentation = true;

        internal void PresentNetworkStrike(int stage, bool empowered, bool heavy, bool hook,
            float elapsed, float windup, float recovery)
        {
            AnimationClip clip = combo.SixHitEnabled ? combo.DuelClip(stage) : heavy ? hook ? combo.empoweredHook : combo.empoweredPunch :
                stage == 1 ? combo.straight : combo.jab;
            if (clip == null) return;
            float contact = combo.SixHitEnabled ? combo.DuelContact(stage) : heavy ? hook ? combo.hookContact : combo.empoweredContact :
                stage == 1 ? combo.straightContact : combo.jabContact;
            networkStage = stage;
            networkEmpowered = empowered;
            networkHeavy = heavy;
            networkHook = hook;
            networkStart = Time.time - elapsed;
            networkWindup = windup;
            networkRecovery = recovery;
            networkSourceWindow = combo.StrikeWindow(clip, stage, contact);
            networkStrike = true;
        }

        internal void CancelNetworkStrike() => networkStrike = false;
        internal bool IsNetworkStriking => networkStrike && Time.time - networkStart < networkWindup + networkRecovery;
        internal bool ShowingDomainCast => (domainPose != null || enmatenPose != null || domainCastPlayable.IsValid())
            && (domainProgress >= 0f || domainWeight > 0f);
        internal void SetDomainCastProgress(float progress) => domainProgress = progress;
        internal Vector3? NetworkPresentationPosition { get; set; }
        internal bool NetworkDashActive { get; set; }
        internal float AerialPoseWeight { get; private set; }

        internal bool TrySampleKickContact(out Vector3 heel, out Vector3 toe)
        {
            heel = toe = default;
            if (!isActiveAndEnabled || mixamoMotion == null || !combo.useOriginalStrikePlayback
                || combo.Stage is not (2 or 3)) return false;
            bool left = combo.Stage == 2;
            return mixamoMotion.TrySampleFoot(combo.CurrentClip, combo.ImpactSourceTime, left ? leftFoot : rightFoot,
                left ? leftToes : rightToes, out heel, out toe);
        }

        public bool GraphReady => graph.IsValid();
        public float SourceTime { get; private set; }
        public float AttackBlendWeight => attackWeight;
        public float HeavyLookYaw => heavyHead != null ? Vector3.SignedAngle(actor.forward,
            Vector3.ProjectOnPlane(heavyHead.rotation * heavyHeadForwardAxis, actor.up), actor.up) : 0f;
        public int VisibleStage { get; private set; } = -1;
        public bool VisibleEmpoweredPunch { get; private set; }
        public bool VisibleHook { get; private set; }
        private AnimationClipPlayable VisibleHeavyPlayable => VisibleHook ? hookPlayable : empoweredPlayable;
        private AnimationClip VisibleHeavyClip => VisibleHook ? combo.empoweredHook : combo.empoweredPunch;
        public float JabFacingYaw { get; private set; }
        public float StraightFacingYaw { get; private set; }
        public float EmpoweredFacingYaw { get; private set; }
        private float hookFacingYaw;
        public float AppliedFacingYaw { get; private set; }
        public float MovingLegWeight { get; private set; }
        public float WalkSourceTime => walk != null ? (float)Wrap(walkTime, walk.length) : 0f;
        public float DisplayWalkRate { get; private set; }
        public bool DashPoseFrame { get; private set; }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            if (animator == null || actor == null || combo == null || combo.jab == null || combo.straight == null
                || idle == null || walk == null || jabController == null
                || animator.avatar == null || !animator.avatar.isValid)
            {
                Debug.LogError("Two-hit motion references are incomplete.", this);
                enabled = false;
                return;
            }
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            previous = actor.position;
            idleTime = walkTime = 0;
            attackWeight = walkWeight = straightWeight = empoweredWeight = 0f;
            VisibleStage = -1;
            VisibleEmpoweredPunch = VisibleHook = false;
            SourceTime = 0f;
            neutralVisualRotation = animator.transform.localRotation;
            hasVisualBasis = true;
            AppliedFacingYaw = 0f;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            heavyHead = animator.GetBoneTransform(HumanBodyBones.Head);
            MovingLegWeight = DisplayWalkRate = 0f;
            DashPoseFrame = false;
            graph = PlayableGraph.Create("Gojo two-hit full source presentation");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            isGojo = actor.TryGetComponent(out PlayerInputReader input) && input.Character == CombatCharacter.Gojo;
            if (combo.SixHitEnabled)
            {
                combatMotion = actor.GetComponent<CombatMotion>();
                chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
                leftThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                rightThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                leftShin = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                rightShin = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
            }
            AerialPoseWeight = 0f;
            groundDashWeight = 0f;
            airVelocity = Vector3.zero;
            if (isGojo)
            {
                domainPose = GojoV10DomainPose.Bind(animator.transform);
                if (domainPose == null)
                {
                    foreach (AnimationClip clip in Resources.LoadAll<AnimationClip>("DuelCombat/GojoUnlimitedVoid"))
                    {
                        if (clip.humanMotion && !clip.name.StartsWith("__preview__", System.StringComparison.Ordinal))
                        {
                            domainCastClip = clip;
                            break;
                        }
                    }
                }
            }
            else if (idle.name == "SukunaV22_MixamoIdle")
                enmatenPose = SukunaEnmatenPose.Bind(actor, animator);
            domainProgress = -1f;
            domainWeight = 0f;
            int inputs = combo.SixHitEnabled ? FirstDuelStrikeInput + duelStrikes.Length
                : domainCastClip != null ? DomainInput + 1 : combo.empoweredHook != null ? 6 : 5;
            mixer = AnimationMixerPlayable.Create(graph, inputs);
            idlePlayable = AddClip(idle, 0);
            walkPlayable = AddClip(walk, 1);
            jabPlayable = AnimatorControllerPlayable.Create(graph, jabController);
            graph.Connect(jabPlayable, 0, mixer, 2);
            jabPlayable.Play("Jab", 0, 0f);
            straightPlayable = AddClip(combo.straight, 3);
            if (combo.empoweredPunch != null) empoweredPlayable = AddClip(combo.empoweredPunch, 4);
            if (combo.empoweredHook != null) hookPlayable = AddClip(combo.empoweredHook, 5);
            if (domainCastClip != null) domainCastPlayable = AddClip(domainCastClip, DomainInput);
            if (combo.SixHitEnabled)
                for (int i = 0; i < duelStrikes.Length; i++)
                    duelStrikes[i] = AddClip(combo.DuelClip(i + 2), FirstDuelStrikeInput + i);
            var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
            if (keepMovingLegs && !combo.useOriginalStrikePlayback)
            {
                // Only the two leg chains are overridden. Hips, torso, arms,
                // original strike correction and full visual-root yaw stay intact.
                movingLegMask = new AvatarMask { name = "Runtime moving punch legs", hideFlags = HideFlags.HideAndDontSave };
                for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                    movingLegMask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
                movingLegMask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, true);
                movingLegMask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, true);
                legMixer = AnimationLayerMixerPlayable.Create(graph, 2);
                graph.Connect(mixer, 0, legMixer, 0);
                movingLegPlayable = AnimationClipPlayable.Create(graph, walk);
                movingLegPlayable.SetApplyFootIK(false);
                movingLegPlayable.SetApplyPlayableIK(false);
                graph.Connect(movingLegPlayable, 0, legMixer, 1);
                legMixer.SetLayerAdditive(1, false);
                legMixer.SetLayerMaskFromAvatarMask(1, movingLegMask);
                legMixer.SetInputWeight(0, 1f);
                legMixer.SetInputWeight(1, 0f);
                output.SetSourcePlayable(legMixer);
            }
            else output.SetSourcePlayable(mixer);
            hitMotion = GetComponent<SukunaHitMotion>();
            hitMotion?.Bind(graph, output, health);
            mixer.SetInputWeight(0, 1f);
            graph.Play();
            graph.Evaluate(0f);
            if (correctAttackFacing) CalibrateWholeBodyFacing();
            fingerMotion = GojoV10FingerMotion.Bind(animator.transform, idle);
            fingerMotion?.Add(idle, 0f, 1f);
            fingerMotion?.Apply();
            mixamoMotion = MixamoRigMotion.Bind(animator.transform, idle);
            runMotion = MixamoRigMotion.BindRun(animator.transform, walk);
            mixamoMotion?.Apply(idle, 0f, 1f);
        }

        private AnimationClipPlayable AddClip(AnimationClip clip, int input)
        {
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            graph.Connect(playable, 0, mixer, input);
            return playable;
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!graph.IsValid()) return;
            if ((life != null && life.IsStopped) || (health != null && (health.IsDefeated || health.IsDamageStopped)))
            {
                // The adapter restores its additive pose in Update. Reapply the same
                // frozen correction without sampling animation or advancing time.
                ApplyCorrection();
                ShowFists(false, false);
                return;
            }
            float dt = Time.deltaTime;
            Vector3 position = NetworkPresentationPosition ?? actor.position;
            Vector3 delta = position - previous;
            previous = position;
            if (dt <= 0f) return;
            Vector3 velocity = delta / dt;
            delta.y = 0f;
            float speed = delta.magnitude / dt;
            float elapsed = networkPresentation ? Time.time - networkStart : combo.Punch.AttackElapsed;
            bool attacking = networkPresentation ? networkStrike && elapsed < networkWindup + networkRecovery
                : combo.Punch.IsAttacking && combo.Stage >= 0;
            int stage = networkPresentation ? networkStage : combo.Stage;
            bool empowered = networkPresentation ? networkEmpowered : combo.Punch.IsEmpowered;
            DashPoseFrame = networkPresentation ? NetworkDashActive
                : motor != null && (motor.IsDashing || ((keepMovingLegs || combo.SixHitEnabled) && motor.DashedThisTick));
            bool airborne = networkPresentation ? PlayerMotor.IsAboveSurface(position) : motor != null && motor.IsAirborne;
            bool groundDash = combo.SixHitEnabled && DashPoseFrame && !airborne;
            bool aerialDomain = airborne && domainPose != null;
            bool moving = speed > 0.05f && !airborne;
            bool walking = moving && !DashPoseFrame;
            float blend = dt / Mathf.Max(0.01f, blendSeconds);
            // Ease from idle into the original heavy guard pose without changing
            // its source clock or borrowing another punch/walking animation.
            bool heavyStrike = attacking && (networkPresentation ? networkHeavy : combo.UsesEmpoweredClip);
            bool originalStrike = combo.useOriginalStrikePlayback;
            if (originalStrike && combo.SixHitEnabled && combo.trimDuelStrikes)
                attackWeight = attacking ? TrimmedStrikeBlend(elapsed,
                    networkPresentation ? networkWindup : combo.Punch.WindupDuration,
                    networkPresentation ? networkRecovery : combo.Punch.RecoveryDuration) : 0f;
            else
                attackWeight = originalStrike ? (attacking ? 1f : 0f)
                    : heavyStrike ? Mathf.SmoothStep(0f, 1f, elapsed / HeavyEntryBlendSeconds)
                    : Mathf.MoveTowards(attackWeight, attacking ? 1f : 0f, blend);
            walkWeight = Mathf.MoveTowards(walkWeight, walking ? 1f : 0f, groundDash ? dt / GroundDashBlendIn : blend);
            // During fade-out retain the last strike, not the preceding jab input.
            int displayStage = attacking ? stage : VisibleStage;
            bool extraStrike = IsExtraStrike(displayStage);
            if (attacking)
            {
                VisibleEmpoweredPunch = heavyStrike;
                VisibleHook = networkPresentation ? networkHook : combo.UsesHookClip;
            }
            empoweredWeight = VisibleEmpoweredPunch ? 1f : 0f;
            float targetStraightWeight = displayStage == 1 ? 1f : 0f;
            straightWeight = originalStrike ? targetStraightWeight : Mathf.MoveTowards(straightWeight, targetStraightWeight, dt / 0.08f);
            idleTime += dt;
            float strideRate = Mathf.Clamp(speed / referenceWalkSpeed, 0.25f, 3.2f);
            if (combo.SixHitEnabled && !airborne && !DashPoseFrame) strideRate *= GroundRunPlaybackScale;
            if (keepMovingLegs && DashPoseFrame) strideRate = Mathf.Min(strideRate, Mathf.Max(0.25f, maxDashWalkRate));
            DisplayWalkRate = (Vector3.Dot(delta, actor.forward) < 0 ? -1 : 1) * strideRate;
            if (!keepMovingLegs || moving) walkTime += dt * DisplayWalkRate;
            else DisplayWalkRate = 0f;
            idlePlayable.SetTime(Wrap(idleTime, idle.length));
            walkPlayable.SetTime(Wrap(walkTime, walk.length));
            if (attacking)
            {
                VisibleStage = stage;
                SourceTime = networkPresentation ? NetworkSourceTime(elapsed) : combo.SourceTime;
                SampleStrike(stage, SourceTime);
            }
            else if (VisibleStage >= 0 && (networkPresentation ? networkStrike : combo.Punch.LastAttackCompleted))
            {
                SourceTime = networkPresentation ? networkSourceWindow.z : StrikeEndTime(VisibleStage);
                SampleStrike(VisibleStage, SourceTime);
            }
            float locomotionWalkWeight = heavyStrike ? 0f : walkWeight;
            mixer.SetInputWeight(0, (1f - attackWeight) * (1f - locomotionWalkWeight));
            mixer.SetInputWeight(1, (1f - attackWeight) * locomotionWalkWeight);
            float basicAttackWeight = extraStrike ? 0f : attackWeight;
            mixer.SetInputWeight(2, basicAttackWeight * (1f - empoweredWeight) * (1f - straightWeight));
            mixer.SetInputWeight(3, basicAttackWeight * (1f - empoweredWeight) * straightWeight);
            mixer.SetInputWeight(4, VisibleHook ? 0f : basicAttackWeight * empoweredWeight);
            if (hookPlayable.IsValid()) mixer.SetInputWeight(5, VisibleHook ? basicAttackWeight * empoweredWeight : 0f);
            if (combo.SixHitEnabled)
                for (int i = 0; i < duelStrikes.Length; i++)
                    mixer.SetInputWeight(FirstDuelStrikeInput + i, displayStage == i + 2 ? attackWeight : 0f);
            if (domainPose != null || enmatenPose != null || domainCastPlayable.IsValid())
                domainWeight = Mathf.MoveTowards(domainWeight, domainProgress >= 0f ? 1f : 0f, dt / 0.12f);
            if (domainCastPlayable.IsValid())
            {
                if (domainProgress >= 0f)
                    domainCastPlayable.SetTime(Mathf.Clamp01(domainProgress) * domainCastClip.length);
                for (int index = 0; index < mixer.GetInputCount(); index++)
                    if (index != DomainInput)
                        mixer.SetInputWeight(index, mixer.GetInputWeight(index) * (1f - domainWeight));
                mixer.SetInputWeight(DomainInput, domainWeight);
            }
            if (legMixer.IsValid())
            {
                bool steppingDuringStrike = keepMovingLegs && moving && attackWeight > 0.001f && !ShowingDomainCast;
                // Keep the heavy punch's own hips/legs, including its weight
                // transfer. A previous moving jab must not bleed into this clip.
                MovingLegWeight = VisibleEmpoweredPunch || extraStrike || ShowingDomainCast ? 0f : Mathf.MoveTowards(MovingLegWeight,
                    steppingDuringStrike ? 1f : 0f, dt / Mathf.Max(0.01f, movingLegBlendSeconds));
                movingLegPlayable.SetTime(Wrap(walkTime, walk.length));
                legMixer.SetInputWeight(1, MovingLegWeight);
            }
            if ((!correctAttackFacing || ShowingDomainCast || extraStrike) && hasVisualBasis)
            {
                AppliedFacingYaw = domainPose != null && domainWeight > 0f && !aerialDomain ? V10DomainFacingYaw * domainWeight
                    : correctAttackFacing && extraStrike && displayStage == 5 ? EmpoweredFacingYaw * attackWeight : 0f;
                animator.transform.localRotation = Quaternion.AngleAxis(AppliedFacingYaw, Vector3.up) * neutralVisualRotation;
            }
            else ApplyWholeBodyFacing();
            hitMotion?.Sample(networkPresentation ? attacking : combo.Punch.IsAttacking);
            EvaluatePose();
            if (fingerMotion != null)
            {
                float baseWeight = 1f - (hitMotion?.ActiveWeight ?? 0f);
                fingerMotion.Add(idle, (float)idlePlayable.GetTime(), mixer.GetInputWeight(0) * baseWeight);
                fingerMotion.Add(combo.jab, SourceTime, mixer.GetInputWeight(2) * baseWeight);
                fingerMotion.Add(combo.straight, (float)straightPlayable.GetTime(), mixer.GetInputWeight(3) * baseWeight);
                if (extraStrike)
                    fingerMotion.Add(combo.DuelClip(displayStage), SourceTime, mixer.GetInputWeight(FirstDuelStrikeInput + displayStage - 2) * baseWeight);
                fingerMotion.Add(hitMotion?.ActiveClip, hitMotion?.ActiveTime ?? 0f, 1f - baseWeight);
                fingerMotion.Apply();
            }
            float locomotionWeight = 1f - (hitMotion?.ActiveWeight ?? 0f);
            if (!attacking || !originalStrike || attackWeight < 1f)
            {
                mixamoMotion?.Apply(idle, (float)idlePlayable.GetTime(), mixer.GetInputWeight(0) * locomotionWeight);
                runMotion?.Apply(walk, (float)walkPlayable.GetTime(), mixer.GetInputWeight(1) * locomotionWeight);
            }
            if (attacking && originalStrike)
                mixamoMotion?.Apply(combo.SixHitEnabled ? combo.DuelClip(stage) : combo.CurrentClip, SourceTime, attackWeight);
            if (domainWeight > 0f)
                domainPose?.Apply(domainProgress, domainWeight, rightArmOnly: aerialDomain);
            if (combo.SixHitEnabled)
                ApplyAerialPose(airborne, groundDash, velocity, dt, aerialDomain || enmatenPose != null);
            enmatenPose?.Apply(domainProgress, domainWeight);
            if (!originalStrike && !ShowingDomainCast && !extraStrike)
            {
                ApplyCorrection();
                if (correctAttackFacing) AlignHeavyWholeBody();
            }
            if (!attacking && attackWeight <= 0.001f) { VisibleStage = -1; VisibleEmpoweredPunch = VisibleHook = false; }
            ShowFists(attacking && empowered && stage == 0 && !VisibleEmpoweredPunch,
                attacking && empowered && (VisibleEmpoweredPunch || stage == 1));
        }

        internal static float TrimmedStrikeBlend(float elapsed, float windup, float recovery)
        {
            // Ease only the edges. The sampled Mixamo contact pose is still full weight.
            float entry = Mathf.Min(.045f, windup * .65f);
            float exit = Mathf.Min(.055f, recovery * .4f);
            float entering = entry > 0f ? Mathf.Clamp01(elapsed / entry) : 1f;
            float leaving = exit > 0f ? Mathf.Clamp01((windup + recovery - elapsed) / exit) : 1f;
            return Mathf.SmoothStep(0f, 1f, Mathf.Min(entering, leaving));
        }

        private void ApplyAerialPose(bool airborne, bool groundDash, Vector3 velocity, float dt, bool retainAerialPoseDuringCast)
        {
            bool casting = domainProgress >= 0f || ShowingDomainCast || health != null && health.CastingDomain;
            bool interrupted = (casting && !retainAerialPoseDuringCast) || attackWeight > .01f
                || combatMotion != null && combatMotion.IsKnockedBack;
            AerialPoseWeight = interrupted ? 0f :
                Mathf.MoveTowards(AerialPoseWeight, airborne ? 1f : 0f, dt / .16f);
            groundDashWeight = interrupted || casting ? 0f : Mathf.MoveTowards(groundDashWeight, groundDash ? 1f : 0f,
                dt / (groundDash ? GroundDashBlendIn : GroundDashBlendOut));
            airVelocity = Vector3.Lerp(airVelocity, actor.InverseTransformDirection(velocity), dt * 10f);
            float weight = Mathf.Max(AerialPoseWeight, groundDashWeight);
            if (weight <= 0f) return;

            float forward = Mathf.Clamp(airVelocity.z / 8f, -1f, 1f);
            float sideways = Mathf.Clamp(airVelocity.x / 8f, -1f, 1f);
            float rising = Mathf.Clamp(airVelocity.y / 8f, -1f, 1f);
            if (idle.name is "GojoV10_MixamoIdle" or "SukunaV22_MixamoIdle")
            {
                float poseVisibility = 1f - (hitMotion?.ActiveWeight ?? 0f);
                weight *= poseVisibility;
                float directionalWeight = casting || groundDash ? 0f : AerialPoseWeight * poseVisibility;
                float reverseLean = Mathf.Max(0f, -forward) * directionalWeight;
                if (hips != null)
                    hips.position += actor.up * (GroundDashLift * groundDashWeight * poseVisibility - .065f * weight);
                Turn(chest, actor.right, (12f + 5f * Mathf.Max(0f, forward) - 2f * rising) * weight);
                Turn(chest, actor.forward, -sideways * 5f * (weight - directionalWeight));
                const float leftShinBackSlope = 1.40f;
                AimBone(leftThigh, leftShin, new Vector3(-.06f, -1f, .76f), weight);
                AimBone(leftShin, leftFoot, new Vector3(-.06f, -1f, -leftShinBackSlope), weight);
                AimBone(rightThigh, rightShin, new Vector3(.06f, -1f, .02f), weight);
                AimBone(rightShin, rightFoot, new Vector3(.06f, -1f, -.04f), weight);
                // Keep the foot perpendicular to the shin as seen from the side.
                AimBone(leftFoot, leftToes, new Vector3(0f, -leftShinBackSlope, 1f), weight);
                AimBone(rightFoot, rightToes, new Vector3(.09f, -.24f, 1f), weight);
                // Tilt at the pelvis after posing the limbs so the whole rig follows.
                Turn(hips, actor.right, 8f * weight - 42f * reverseLean);
                Turn(hips, actor.forward, -sideways * 14f * directionalWeight);
                return;
            }
            float sway = Mathf.Sin(Time.time * 3.5f) * 3f;
            Turn(chest, actor.right, (forward * (isGojo ? 16f : 10f) - rising * 4f) * weight);
            Turn(chest, actor.forward, -sideways * 10f * weight);
            Turn(leftThigh, actor.right, (isGojo ? -15f + sway : -35f - rising * 10f) * weight);
            Turn(rightThigh, actor.right, (isGojo ? 8f - sway : -12f + rising * 8f) * weight);
            Turn(leftShin, actor.right, (isGojo ? 18f : 32f) * weight);
            Turn(rightShin, actor.right, (isGojo ? 12f : 26f) * weight);
        }

        private void AimBone(Transform bone, Transform child, Vector3 direction, float weight) =>
            AimBoneInWorld(bone, child, actor.TransformDirection(direction), weight);

        internal static void AimBoneInWorld(Transform bone, Transform child, Vector3 direction, float weight)
        {
            if (bone == null || child == null) return;
            Quaternion rotation = Quaternion.FromToRotation(child.position - bone.position, direction);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, rotation, weight) * bone.rotation;
        }

        private static void Turn(Transform bone, Vector3 axis, float degrees)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }

        private float NetworkSourceTime(float elapsed) =>
            GojoTwoHitCombo.SampleStrikeWindow(networkSourceWindow, elapsed, networkWindup, networkRecovery);

        private bool IsExtraStrike(int stage) => combo.SixHitEnabled && stage >= 2 && stage < 2 + duelStrikes.Length;

        private float StrikeEndTime(int stage)
        {
            if (combo.SixHitEnabled)
                return combo.StrikeWindow(combo.DuelClip(stage), stage, combo.DuelContact(stage)).z;
            return VisibleEmpoweredPunch ? VisibleHeavyClip.length : stage == 1 ? combo.straight.length : combo.jab.length;
        }

        private void SampleStrike(int stage, float time)
        {
            if (IsExtraStrike(stage)) duelStrikes[stage - 2].SetTime(time);
            else if (VisibleEmpoweredPunch) VisibleHeavyPlayable.SetTime(time);
            else if (stage == 0) jabPlayable.Play("Jab", 0, time / combo.jab.length);
            else if (stage == 1) straightPlayable.SetTime(time);
        }

        private static double Wrap(double time, float length) => (time % length + length) % length;

        private void EvaluatePose()
        {
            float legWeight = legMixer.IsValid() ? legMixer.GetInputWeight(1) : 0f;
            if (hips == null || legWeight <= 0f)
            {
                graph.Evaluate(0f);
                return;
            }
            // Humanoid leg masking also retargets body translation (observed
            // ~8.7cm on this avatar), despite excluding Root/Body in the mask.
            // Preserve the original full-body mix's hips position, not a guessed
            // fixed offset. The second zero-time sample changes only the gait.
            legMixer.SetInputWeight(1, 0f);
            graph.Evaluate(0f);
            Vector3 originalHips = hips.localPosition;
            legMixer.SetInputWeight(1, legWeight);
            if (VisibleStage >= 0) SampleStrike(VisibleStage, SourceTime);
            graph.Evaluate(0f);
            hips.localPosition = originalHips;
        }

        private void ApplyCorrection()
        {
            if (!combo.useOriginalStrikePlayback && corrections != null && VisibleStage >= 0 && attackWeight > 0.001f)
                corrections.ApplyExternalPoseCorrection(VisibleEmpoweredPunch ? 0 : VisibleStage == 0 ? 1 : 3);
        }

        private void CalibrateWholeBodyFacing()
        {
            // Basic strikes keep their accepted alignment. Heavy uses whole-body
            // look alignment while drawing back, then brings the right fist
            // ahead of the body's centre by turning the entire model left.
            JabFacingYaw = MeasureSourceFacing(0);
            StraightFacingYaw = MeasureSourceFacing(1);
            EmpoweredFacingYaw = combo.empoweredPunch != null ? MeasureSourceFacing(2) : 0f;
            if (combo.empoweredHook != null)
            {
                hookFacingYaw = MeasureSourceFacing(3);
                mixer.SetInputWeight(5, 0f);
            }
            animator.transform.localRotation = neutralVisualRotation;
            idlePlayable.SetTime(0f);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, 0f);
            mixer.SetInputWeight(2, 0f);
            mixer.SetInputWeight(3, 0f);
            mixer.SetInputWeight(4, 0f);
            graph.Evaluate(0f);
            if (heavyHead != null) heavyHeadForwardAxis = Quaternion.Inverse(heavyHead.rotation) * actor.forward;
        }

        private void AlignHeavyWholeBody()
        {
            if (VisibleHook || !VisibleEmpoweredPunch || attackWeight <= 0.001f || heavyHead == null || combo.empoweredPunch == null) return;
            float phase = Mathf.Clamp01(SourceTime / combo.empoweredPunch.length);
            Vector3 look = Vector3.ProjectOnPlane(heavyHead.rotation * heavyHeadForwardAxis, actor.up);
            float lookFacing = look.sqrMagnitude > 0.000001f ? Vector3.SignedAngle(look, actor.forward, actor.up) : 0f;
            // Raw pose was evaluated with the neutral visual root. Turn that
            // entire model, never the head/spine/arms individually. During the
            // pullback an extra right turn brings the left guard hand forward.
            // Ease it in with the entry and remove it before the forward strike;
            // do not add the guard turn again during the recovery.
            float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.525f, phase));
            float strike = release
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.8f, phase)));
            float guardTurn = HeavyPullbackRightYaw * attackWeight * (1f - release);
            AppliedFacingYaw = Mathf.Clamp(Mathf.LerpAngle(lookFacing, EmpoweredFacingYaw, strike) + guardTurn, -75f, 75f);
            animator.transform.localRotation = Quaternion.AngleAxis(AppliedFacingYaw, Vector3.up) * neutralVisualRotation;
        }

        private float MeasureSourceFacing(int strike)
        {
            bool jab = strike == 0, heavy = strike >= 2, hook = strike == 3;
            corrections?.RestoreJabPose();
            animator.transform.localRotation = neutralVisualRotation;
            mixer.SetInputWeight(0, 0f);
            mixer.SetInputWeight(1, 0f);
            mixer.SetInputWeight(2, jab ? 1f : 0f);
            mixer.SetInputWeight(3, !jab && !heavy ? 1f : 0f);
            mixer.SetInputWeight(4, strike == 2 ? 1f : 0f);
            if (hookPlayable.IsValid()) mixer.SetInputWeight(5, hook ? 1f : 0f);
            if (jab) jabPlayable.Play("Jab", 0, combo.jabContact);
            else if (hook) hookPlayable.SetTime(combo.empoweredHook.length * combo.hookContact);
            else if (heavy) empoweredPlayable.SetTime(combo.empoweredPunch.length * combo.empoweredContact);
            else straightPlayable.SetTime(combo.straight.length * combo.straightContact);
            graph.Evaluate(0f);
            corrections?.ApplyExternalPoseCorrection(heavy ? 0 : jab ? 1 : 3);
            var upper = animator.GetBoneTransform(jab ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var hand = animator.GetBoneTransform(jab ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            // Heavy follows through with the right shoulder instead of leaving
            // the fist offset beside the body. Only the visual model root turns;
            // the source joints, arm extension and gameplay heading are intact.
            var origin = heavy ? animator.GetBoneTransform(HumanBodyBones.Hips) : upper;
            Vector3 direction = origin != null && hand != null
                ? Vector3.ProjectOnPlane(hand.position - origin.position, Vector3.up) : Vector3.zero;
            float yaw = direction.sqrMagnitude > 0.000001f
                ? Vector3.SignedAngle(direction, actor.forward, Vector3.up) : 0f;
            corrections?.RestoreJabPose();
            return yaw;
        }

        private void ApplyWholeBodyFacing()
        {
            // Measure this frame's raw heavy look before applying a full-model
            // turn in AlignHeavyWholeBody; never feed the previous turn back in.
            if (VisibleEmpoweredPunch && !VisibleHook)
            {
                AppliedFacingYaw = 0f;
                animator.transform.localRotation = neutralVisualRotation;
                return;
            }
            float yaw = VisibleHook ? hookFacingYaw : Mathf.LerpAngle(JabFacingYaw, StraightFacingYaw, straightWeight);
            AppliedFacingYaw = Mathf.LerpAngle(0f, yaw, attackWeight);
            animator.transform.localRotation = Quaternion.AngleAxis(AppliedFacingYaw, Vector3.up) * neutralVisualRotation;
        }

        private void ShowFists(bool left, bool right)
        {
            if (leftEmpoweredFist != null) leftEmpoweredFist.SetActive(left);
            if (rightEmpoweredFist != null) rightEmpoweredFist.SetActive(right);
        }

        private void OnDisable()
        {
            ShowFists(false, false);
            corrections?.RestoreJabPose();
            if (hasVisualBasis && animator != null) animator.transform.localRotation = neutralVisualRotation;
            hasVisualBasis = false;
            AppliedFacingYaw = 0f;
            hitMotion?.Unbind();
            if (graph.IsValid()) graph.Destroy();
            domainPose = null;
            enmatenPose?.Clear();
            enmatenPose = null;
            domainCastClip = null;
            if (movingLegMask != null)
            {
                if (Application.isPlaying) Destroy(movingLegMask);
                else DestroyImmediate(movingLegMask);
                movingLegMask = null;
            }
            MovingLegWeight = DisplayWalkRate = 0f;
            VisibleEmpoweredPunch = VisibleHook = false;
            DashPoseFrame = false;
        }
    }
}
