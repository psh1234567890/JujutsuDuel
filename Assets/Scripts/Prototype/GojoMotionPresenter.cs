using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace JujutsuDuel.Prototype
{
    public enum GojoMotion
    {
        Idle,
        Walk,
        Punch,
        Stopped
    }

    [DisallowMultipleComponent]
    [DefaultExecutionOrder(150)]
    public sealed class GojoMotionPresenter : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform actor;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PunchAttack punch;
        [SerializeField] private Health health;
        [SerializeField] private CombatantDefeat life;
        [SerializeField] private AnimationClip idleClip;
        [SerializeField] private AnimationClip walkClip;
        [SerializeField] private AnimationClip punchClip;
        [SerializeField] private GameObject empoweredFistVisual;
        [SerializeField, Min(0.01f)] private float referenceWalkSpeed = 1.8f;
        [SerializeField, Min(0.01f)] private float blendSeconds = 0.08f;
        [SerializeField] private bool useOriginalPunchPlayback;
        [Tooltip("Start, contact, and end of the punch in source seconds.")]
        [SerializeField] private Vector3 punchWindow = new Vector3(0.75f, 0.866667f, 1.066667f);

        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable idlePlayable, walkPlayable, punchPlayable;
        private SukunaHitMotion hitMotion;
        private GojoV10FingerMotion fingerMotion;
        private MixamoRigMotion mixamoMotion, runMotion;
        private DuelDomain duelDomain;
        private GojoV10DomainPose gojoSeal;
        private SimpleDomain simple;
        private SimpleDomainPose simplePose;
        private SukunaEnmatenPose sukunaSeal;
        private Transform leftThigh, leftShin, leftFoot;
        private Vector3 previousPosition;
        private double idleTime, walkTime;
        private float walkWeight, punchWeight, hoverWeight, sealWeight;
        private float onlinePunchStarted, onlinePunchUntil;

        public GojoMotion CurrentMotion { get; private set; }
        public float CurrentSpeed { get; private set; }
        public float PunchSourceTime { get; private set; }
        public bool GraphReady => graph.IsValid();
        public Animator Animator => animator;
        public bool EmpoweredFistVisible => empoweredFistVisual != null && empoweredFistVisual.activeSelf;

        internal void ConfigureDuel(DuelDomain domain)
        {
            if (animator == null || !animator.isHuman) return;
            duelDomain = domain;
            if (domain.HasClosedBarrier)
            {
                gojoSeal = GojoV10DomainPose.Bind(animator.transform);
                simple = actor.GetComponent<SimpleDomain>();
                if (simple != null) simplePose = new SimpleDomainPose(actor, animator, simple.PoseSettings);
            }
            else sukunaSeal = SukunaEnmatenPose.Bind(actor, animator);
            leftThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            leftShin = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        }

        // Online combat only drives this visual. Hit timing and damage stay on the C++ server.
        public void PlayOnlinePunch()
        {
            onlinePunchStarted = Time.time;
            onlinePunchUntil = Time.time + 0.45f;
        }

        private void OnEnable()
        {
            if (!Application.isPlaying)
            {
                return;
            }
            if (animator == null || actor == null || idleClip == null || walkClip == null || punchClip == null
                || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
            {
                Debug.LogError("Gojo motion presentation is missing valid Humanoid references.", this);
                enabled = false;
                return;
            }
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            previousPosition = actor.position;
            ShowEmpoweredFist(false);
            idleTime = walkTime = 0;
            walkWeight = punchWeight = 0;
            onlinePunchStarted = onlinePunchUntil = 0;
            graph = PlayableGraph.Create("Gojo presentation only");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            idlePlayable = CreateClip(idleClip, 0);
            walkPlayable = CreateClip(walkClip, 1);
            punchPlayable = CreateClip(punchClip, 2);
            var output = AnimationPlayableOutput.Create(graph, "Gojo pose", animator);
            output.SetSourcePlayable(mixer);
            hitMotion = GetComponent<SukunaHitMotion>();
            hitMotion?.Bind(graph, output, health);
            mixer.SetInputWeight(0, 1);
            graph.Play();
            graph.Evaluate(0);
            fingerMotion = GojoV10FingerMotion.Bind(animator.transform, idleClip);
            fingerMotion?.Add(idleClip, 0f, 1f);
            fingerMotion?.Apply();
            mixamoMotion = MixamoRigMotion.Bind(animator.transform, idleClip);
            runMotion = MixamoRigMotion.BindRun(animator.transform, walkClip);
            mixamoMotion?.Apply(idleClip, 0f, 1f);
        }

        private AnimationClipPlayable CreateClip(AnimationClip clip, int input)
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
            if (!graph.IsValid())
            {
                return;
            }
            var delta = actor.position - previousPosition;
            previousPosition = actor.position;
            if ((life != null && life.IsStopped) || (health != null && (health.IsDefeated || health.IsDamageStopped)))
            {
                CurrentMotion = GojoMotion.Stopped;
                CurrentSpeed = 0;
                ShowEmpoweredFist(false);
                // Freeze only the visual pose; no movement, damage, or combat-state writes.
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0)
            {
                return;
            }
            delta.y = 0;
            CurrentSpeed = delta.magnitude / dt;
            bool localPunch = punch != null && punch.IsAttacking;
            bool attacking = localPunch || Time.time < onlinePunchUntil;
            ShowEmpoweredFist(localPunch && punch.IsEmpowered);
            bool airborne = duelDomain != null && motor != null && motor.IsAirborne;
            bool walking = CurrentSpeed > 0.05f && !airborne && (motor == null || !motor.IsDashing);
            CurrentMotion = attacking ? GojoMotion.Punch : walking ? GojoMotion.Walk : GojoMotion.Idle;
            float step = dt / Mathf.Max(0.01f, blendSeconds);
            punchWeight = useOriginalPunchPlayback ? (attacking ? 1f : 0f)
                : Mathf.MoveTowards(punchWeight, attacking ? 1 : 0, step);
            walkWeight = Mathf.MoveTowards(walkWeight, walking ? 1 : 0, step);
            idleTime += dt;
            float direction = Vector3.Dot(delta, actor.forward) < -0.00001f ? -1 : 1;
            float strideRate = Mathf.Clamp(CurrentSpeed / referenceWalkSpeed, 0.25f, 3.2f);
            if (duelDomain != null && walking) strideRate *= GojoTwoHitMotion.GroundRunPlaybackScale;
            walkTime += dt * direction * strideRate;
            idlePlayable.SetTime(Wrapped(idleTime, idleClip.length));
            walkPlayable.SetTime(Wrapped(walkTime, walkClip.length));
            if (attacking)
            {
                float windup = localPunch ? Mathf.Max(0.001f, punch.WindupDuration) : 7f / 60f;
                float recovery = localPunch ? Mathf.Max(0.001f, punch.RecoveryDuration) : 20f / 60f;
                float elapsed = localPunch ? punch.AttackElapsed : Time.time - onlinePunchStarted;
                PunchSourceTime = GojoTwoHitCombo.SampleStrikeWindow(punchWindow, elapsed, windup, recovery);
                punchPlayable.SetTime(Mathf.Clamp(PunchSourceTime, 0, punchClip.length));
            }
            mixer.SetInputWeight(0, (1 - punchWeight) * (1 - walkWeight));
            mixer.SetInputWeight(1, (1 - punchWeight) * walkWeight);
            mixer.SetInputWeight(2, punchWeight);
            hitMotion?.Sample(attacking);
            graph.Evaluate(0);
            if (fingerMotion != null)
            {
                float baseWeight = 1f - (hitMotion?.ActiveWeight ?? 0f);
                fingerMotion.Add(idleClip, (float)idlePlayable.GetTime(), mixer.GetInputWeight(0) * baseWeight);
                fingerMotion.Add(punchClip, (float)punchPlayable.GetTime(), mixer.GetInputWeight(2) * baseWeight);
                fingerMotion.Add(hitMotion?.ActiveClip, hitMotion?.ActiveTime ?? 0f, 1f - baseWeight);
                fingerMotion.Apply();
            }
            if (mixamoMotion != null)
            {
                if (attacking && useOriginalPunchPlayback)
                    mixamoMotion.Apply(punchClip, PunchSourceTime, 1f);
                else
                    mixamoMotion.Apply(idleClip, (float)idlePlayable.GetTime(), mixer.GetInputWeight(0) * (1f - (hitMotion?.ActiveWeight ?? 0f)));
            }
            if (!attacking || !useOriginalPunchPlayback)
                runMotion?.Apply(walkClip, (float)walkPlayable.GetTime(),
                    mixer.GetInputWeight(1) * (1f - (hitMotion?.ActiveWeight ?? 0f)));
            if (duelDomain != null) ApplyDuelPose(airborne, dt);
        }

        private void ApplyDuelPose(bool airborne, float dt)
        {
            bool casting = duelDomain.IsCasting;
            sealWeight = Mathf.MoveTowards(sealWeight, casting ? 1f : 0f, dt / .12f);
            hoverWeight = Mathf.MoveTowards(hoverWeight, airborne ? 1f : 0f, dt / .12f);
            if (hoverWeight > 0f)
            {
                GojoTwoHitMotion.AimBoneInWorld(leftThigh, leftShin, actor.TransformDirection(new Vector3(-.06f, -1f, .76f)), hoverWeight);
                GojoTwoHitMotion.AimBoneInWorld(leftShin, leftFoot, actor.TransformDirection(new Vector3(-.06f, -1f, -1.4f)), hoverWeight);
            }
            if (sealWeight <= 0f)
            {
                if (punch == null || !punch.IsAttacking) simplePose?.Apply(simple.ActivationPoseWeight);
                return;
            }
            float progress = casting ? duelDomain.CastMotionProgress(duelDomain.CastProgress) : -1f;
            gojoSeal?.Apply(progress, sealWeight, rightArmOnly: airborne);
            sukunaSeal?.Apply(progress, sealWeight);
        }

        private static double Wrapped(double value, float length)
        {
            double duration = Mathf.Max(0.001f, length);
            return (value % duration + duration) % duration;
        }

        private void OnDisable()
        {
            ShowEmpoweredFist(false);
            hitMotion?.Unbind();
            sukunaSeal?.Clear();
            if (graph.IsValid())
            {
                graph.Destroy();
            }
        }

        private void ShowEmpoweredFist(bool visible)
        {
            if (empoweredFistVisual != null && empoweredFistVisual.activeSelf != visible)
            {
                empoweredFistVisual.SetActive(visible);
            }
        }
    }
}
