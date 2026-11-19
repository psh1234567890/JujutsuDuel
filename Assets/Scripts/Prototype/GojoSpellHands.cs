using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum AoCastPhase { Neutral, Creating, Holding, Releasing, Recovering }
    public enum AkaCastPhase { Neutral, Creating, Holding, Releasing, Recovering, Aiming }
    public enum MurasakiCastPhase { Neutral, Fusing, Holding, Releasing, Recovering, Aiming }

    // Presentation only. Spell creation, costs, flight, hits and fusion stay in their existing owners.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(180)]
    public sealed class GojoSpellHands : MonoBehaviour
    {
        public Animator animator;
        public Transform actor, aimMarker;
        public GojoTwoHitMotion motion;
        public HeldSpell ao, aka;
        public MurasakiSpell murasaki;
        public Transform aoSocket, akaSocket, fusionSocket;
        public LineRenderer aoAim, akaAim, fusionAim;
        public float blendSeconds = 0.15f;
        public Vector3 orbOffset = new Vector3(0f, 0.025f, 0.16f);
        public float fusionForwardOffset = 0.20f;
        public float aimLength = 1.6f;
        [Range(0.3f, 1f)] public float heldIngredientScale = 0.60f;
        [Range(0.3f, 1f)] public float heldFusionScale = 0.60f;

        [Header("Opt-in Ao presentation; no gameplay timing changes")]
        public bool animateAoCast;
        [Min(0.01f)] public float aoCreateSeconds = 0.22f;
        [Min(0.01f)] public float aoReleaseSeconds = 0.12f;
        [Min(0.01f)] public float aoRecoverSeconds = 0.20f;
        public Vector3 aoHoldOffset = new Vector3(-0.29f, 0.01f, 0.34f);
        public Vector3 aoReleaseOffset = new Vector3(-0.22f, 0.035f, 0.47f);

        [Header("Opt-in Aka presentation")]
        public bool animateAkaCast;
        [Min(0.01f)] public float akaCreateSeconds = 0.20f;
        [Min(0.01f)] public float akaReleaseSeconds = 0.12f;
        [Min(0.01f)] public float akaRecoverSeconds = 0.20f;
        public Vector3 akaHoldOffset = new Vector3(0.28f, 0.14f, 0.34f);
        public Vector3 akaReleaseOffset = new Vector3(0.22f, 0.13f, 0.48f);

        [Header("Opt-in Murasaki presentation")]
        public bool animateMurasakiCast;
        [Min(0.01f)] public float murasakiFuseSeconds = 0.28f;
        [Min(0.01f)] public float murasakiReleaseSeconds = 0.14f;
        [Min(0.01f)] public float murasakiRecoverSeconds = 0.24f;
        public Vector3 murasakiLeftHoldOffset = new Vector3(-0.15f, 0.025f, 0.40f);
        public Vector3 murasakiRightHoldOffset = new Vector3(0.15f, 0.025f, 0.40f);
        public Vector3 murasakiLeftReleaseOffset = new Vector3(-0.13f, 0.03f, 0.55f);
        public Vector3 murasakiRightReleaseOffset = new Vector3(0.13f, 0.03f, 0.55f);

        private sealed class HeldVisual
        {
            public SpellOrb orb;
            public Transform visual;
            public Vector3 originalScale;
            public LineRenderer firstRing, secondRing;
        }
        private HeldVisual blueVisual, redVisual, purpleVisual;

        private Transform chest, leftUpper, leftLower, leftHand, rightUpper, rightLower, rightHand;
        private Health health;
        private CombatantDefeat life;
        private PunchAttack punch;
        private PlayerInputReader aimInput;
        private float leftWeight, rightWeight;
        private Vector3 leftOffset = new Vector3(-0.28f, -0.04f, 0.30f);
        private Vector3 rightOffset = new Vector3(0.28f, -0.04f, 0.30f);
        private readonly Quaternion[] raw = new Quaternion[6];
        private bool poseApplied;
        private Quaternion rawChest, aoPalmBasis;
        private bool hasAoPalmBasis;
        private float aoElapsed, aoWeight, aoStartWeight;
        private Vector3 aoOffset, aoStartOffset, aoChestEuler, aoStartChest;
        private Quaternion akaPalmBasis;
        private bool hasAkaPalmBasis;
        private readonly Transform[] akaFingerBones = new Transform[12];
        private readonly Quaternion[] akaFingerRest = new Quaternion[12], akaFingerRaw = new Quaternion[12];
        private readonly Vector3[] akaFingerCurlAxes = new Vector3[12];
        private bool akaFingersPosed;
        private GojoV10SpellHand aoV10Hand, akaV10Hand;
        private SimpleDomain simple;
        private SimpleDomainPose simplePose;
        private LineRenderer akaCharge;
        private float akaChantSeconds;
        private Vector3 akaReleaseDirection;
        private Vector3 akaForearmPalm;
        private Vector3 akaAimPoint;
        private bool akaSpatialAim;
        private float akaFingerExtension, akaStartFingerExtension;
        private float akaElapsed, akaWeight, akaStartWeight;
        private Vector3 akaOffset, akaStartOffset, akaChestEuler, akaStartChest;
        private float murasakiElapsed, murasakiLeftWeight, murasakiRightWeight, murasakiStartLeftWeight, murasakiStartRightWeight;
        private Vector3 murasakiLeftOffset, murasakiRightOffset, murasakiStartLeftOffset, murasakiStartRightOffset;
        private Quaternion murasakiChest = Quaternion.identity, murasakiStartChest = Quaternion.identity;
        private Quaternion murasakiLeftWrist = Quaternion.identity, murasakiRightWrist = Quaternion.identity;
        private Quaternion murasakiStartLeftWrist = Quaternion.identity, murasakiStartRightWrist = Quaternion.identity;
        private Vector3 fusionBlueStart, fusionRedStart;
        private Vector3 purpleAim;
        private bool purpleSpatialAim, purpleWasAimed;
        private LineRenderer fusionBlueRing, fusionRedRing;
        private bool convergencePending;
        private bool networkPresentation, networkStopped, networkAo, networkAka, networkFusion;

        public AoCastPhase AoPhase { get; private set; }
        public float AoPhaseElapsed => aoElapsed;
        public float AoPoseWeight => aoWeight;
        public AkaCastPhase AkaPhase { get; private set; }
        public float AkaPhaseElapsed => akaElapsed;
        public float AkaPoseWeight => akaWeight;
        public MurasakiCastPhase MurasakiPhase { get; private set; }
        public float MurasakiPhaseElapsed => murasakiElapsed;
        public float MurasakiPoseWeight => Mathf.Max(murasakiLeftWeight, murasakiRightWeight);
        public int ConvergenceRingCount => (fusionBlueRing != null && fusionBlueRing.gameObject.activeSelf ? 1 : 0)
            + (fusionRedRing != null && fusionRedRing.gameObject.activeSelf ? 1 : 0);

        public Transform LeftHand => leftHand;
        public Transform RightHand => rightHand;
        public float LeftPoseWeight => leftWeight;
        public float RightPoseWeight => rightWeight;
        public bool IsHoldingFusion => networkPresentation ? networkFusion : murasaki != null && murasaki.State == SpellState.Holding;
        private bool HoldsAo => networkPresentation ? networkAo : ao.State == SpellState.Holding;
        private bool HoldsAka => networkPresentation ? networkAka : aka.State == SpellState.Holding;
        private bool UsesAkaPreparation => akaChantSeconds > 0f;
        private float AkaCreateSeconds => UsesAkaPreparation ? akaChantSeconds : akaCreateSeconds;
        internal float AoHeldScale => aoV10Hand != null ? heldIngredientScale * .8f : heldIngredientScale;
        internal float AkaHeldScale => akaV10Hand != null && UsesAkaPreparation
            ? heldIngredientScale * (AkaPhase == AkaCastPhase.Creating
                ? Mathf.Lerp(.18f, .55f, Mathf.Clamp01(akaElapsed / AkaCreateSeconds)) : .55f)
            : heldIngredientScale;
        internal Transform AoHeldAnchor => aoV10Hand != null ? aoSocket : null;
        internal Transform AkaHeldAnchor => akaV10Hand != null && UsesAkaPreparation ? akaSocket : null;
        internal Transform PurpleHeldAnchor => animateMurasakiCast ? fusionSocket : null;
        internal float PurpleHeldScale
        {
            get
            {
                if (MurasakiPhase == MurasakiCastPhase.Aiming)
                    return Mathf.Lerp(heldFusionScale, .19f, Mathf.SmoothStep(0f, 1f, murasakiElapsed / .19f));
                if (MurasakiPhase == MurasakiCastPhase.Fusing)
                    return heldFusionScale * Mathf.Lerp(.45f, 1f,
                        Mathf.SmoothStep(0f, 1f, murasakiElapsed / Mathf.Max(.01f, murasakiFuseSeconds)));
                return heldFusionScale;
            }
        }
        public int LastUpdatedFrame { get; private set; }

        internal void UseNetworkPresentation() => networkPresentation = true;

        internal void StopNetworkPresentation() => networkStopped = true;
        internal void CancelNetworkCast(AttackKind kind)
        {
            if (kind == AttackKind.Ao) networkAo = false;
            else if (kind == AttackKind.Aka) networkAka = false;
            else if (kind == AttackKind.Murasaki) networkFusion = false;
        }
        internal void ClearNetworkHeldSpells() => networkAo = networkAka = networkFusion = false;

        internal void PresentNetworkCast(AttackKind kind, bool launched, Vector3 direction)
        {
            if (!isActiveAndEnabled || leftHand == null || rightHand == null) return;
            networkStopped = false;
            switch (kind)
            {
                case AttackKind.Ao:
                    networkAo = !launched;
                    if (launched) OnAoLaunched(null);
                    else OnAoCreated(null);
                    break;
                case AttackKind.Aka:
                    networkAka = !launched;
                    if (launched) StartAkaRelease(direction);
                    else OnAkaCreated(null);
                    break;
                case AttackKind.Murasaki:
                    networkFusion = !launched;
                    if (launched) OnMurasakiLaunched(null);
                    else
                    {
                        networkAo = networkAka = false;
                        OnMurasakiFused(null);
                    }
                    break;
            }
        }

        private void Awake()
        {
            if (animator == null || actor == null || motion == null || ao == null || aka == null || murasaki == null
                || aoSocket == null || akaSocket == null || fusionSocket == null || !animator.isHuman)
            {
                Debug.LogError("Spell hand presentation references are incomplete.", this);
                enabled = false;
                return;
            }
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null) chest = animator.GetBoneTransform(HumanBodyBones.Spine);
            leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            health = actor.GetComponent<Health>();
            life = actor.GetComponent<CombatantDefeat>();
            punch = actor.GetComponent<PunchAttack>();
            aimInput = actor.GetComponent<PlayerInputReader>();
            if (chest == null || leftUpper == null || leftLower == null || leftHand == null
                || rightUpper == null || rightLower == null || rightHand == null)
            {
                Debug.LogError("Required arm bones are unavailable.", this);
                enabled = false;
                return;
            }
            if (animator.transform.Find("Gojo_Rodin_Rig/mixamorig:Hips") != null)
            {
                aoV10Hand = GojoV10SpellHand.Bind(leftHand, false);
                akaV10Hand = GojoV10SpellHand.Bind(rightHand, true);
                if (akaV10Hand != null)
                    akaForearmPalm = rightLower.InverseTransformDirection(rightHand.TransformDirection(akaV10Hand.PalmNormal));
                akaChantSeconds = GojoSpellChant.ClipFor(AttackKind.Aka)?.length ?? 0f;
                akaHoldOffset = new Vector3(.24f, .10f, .34f);
                akaReleaseOffset = new Vector3(.19f, .08f, .51f);
            }
            simple = actor.GetComponent<SimpleDomain>();
            if (simple != null) simplePose = new SimpleDomainPose(actor, animator, simple.PoseSettings);
            UpdateSockets();
            HideAim();
            var middle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var index = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            var little = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
            if (middle != null && index != null && little != null)
            {
                Vector3 fingers = middle.position - leftHand.position;
                Vector3 palm = Vector3.Cross(fingers, index.position - little.position);
                hasAoPalmBasis = fingers.sqrMagnitude > 0.000001f && palm.sqrMagnitude > 0.00000001f;
                if (hasAoPalmBasis)
                    aoPalmBasis = Quaternion.Inverse(leftHand.rotation) * Quaternion.LookRotation(fingers, palm);
            }
            middle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            if (middle != null && index != null && little != null)
            {
                Vector3 fingers = middle.position - rightHand.position;
                // Mirrored anatomical palm normal, independent of imported bone axes.
                Vector3 palm = -Vector3.Cross(fingers, index.position - little.position);
                hasAkaPalmBasis = fingers.sqrMagnitude > 0.000001f && palm.sqrMagnitude > 0.00000001f;
                if (hasAkaPalmBasis)
                {
                    akaPalmBasis = Quaternion.Inverse(rightHand.rotation) * Quaternion.LookRotation(fingers, palm);
                    if (akaV10Hand == null) CacheAkaFingers(fingers, palm);
                }
            }
        }

        private void CacheAkaFingers(Vector3 fingers, Vector3 palm)
        {
            var firstBones = new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal,
                HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal };
            Vector3 curlAxis = Vector3.Cross(fingers, palm).normalized;
            for (int finger = 0; finger < firstBones.Length; finger++)
            {
                for (int joint = 0; joint < 3; joint++)
                {
                    var bone = animator.GetBoneTransform((HumanBodyBones)((int)firstBones[finger] + joint));
                    if (bone == null) continue;
                    int index = finger * 3 + joint;
                    akaFingerBones[index] = bone;
                    akaFingerRest[index] = bone.localRotation;
                    akaFingerCurlAxes[index] = bone.InverseTransformDirection(curlAxis);
                }
            }
        }

        private void ApplyAkaFingers(bool release)
        {
            for (int i = 0; i < akaFingerBones.Length; i++)
            {
                var bone = akaFingerBones[i];
                if (bone == null) continue;
                if (!akaFingersPosed) akaFingerRaw[i] = bone.localRotation;
                int finger = i / 3;
                float curl = finger == 0 || (release && finger == 1) ? 0f : i % 3 == 2 ? 42f : 66f;
                Quaternion target = akaFingerRest[i] * Quaternion.AngleAxis(curl, akaFingerCurlAxes[i]);
                bone.localRotation = Quaternion.Slerp(bone.localRotation, target, akaWeight);
            }
            akaFingersPosed = true;
        }

        private void RestoreAkaFingers()
        {
            if (!akaFingersPosed) return;
            for (int i = 0; i < akaFingerBones.Length; i++)
                if (akaFingerBones[i] != null) akaFingerBones[i].localRotation = akaFingerRaw[i];
            akaFingersPosed = false;
        }

        private void OnEnable()
        {
            if (ao != null)
            {
                ao.Created += OnAoCreated;
                ao.Launched += OnAoLaunched;
            }
            if (aka != null)
            {
                aka.Created += OnAkaCreated;
                aka.ReleaseQueued += StartAkaAim;
                aka.Launched += OnAkaLaunched;
            }
            if (murasaki != null)
            {
                murasaki.Fused += OnMurasakiFused;
                murasaki.ReleaseQueued += StartPurpleAim;
                murasaki.Launched += OnMurasakiLaunched;
            }
            ResetAoCast();
            ResetAkaCast();
            ResetMurasakiCast();
        }

        private void OnMurasakiFused(SpellOrb orb)
        {
            if (!animateMurasakiCast) return;
            purpleWasAimed = false;
            StartMurasakiPhase(MurasakiCastPhase.Fusing);
            fusionBlueStart = actor.InverseTransformPoint(aoSocket.position);
            fusionRedStart = actor.InverseTransformPoint(akaSocket.position);
            convergencePending = true;
        }

        private void OnMurasakiLaunched(SpellOrb orb)
        {
            if (animateMurasakiCast) StartMurasakiPhase(MurasakiCastPhase.Releasing);
        }

        internal void StartPurpleAim(Vector3 aim, bool spatialAim)
        {
            if (!animateMurasakiCast || leftHand == null || rightHand == null) return;
            purpleWasAimed = true;
            purpleAim = aim;
            purpleSpatialAim = spatialAim;
            StartMurasakiPhase(MurasakiCastPhase.Aiming);
        }

        private Vector3 PurpleDirection(Vector3 origin) =>
            SpellOrb.DirectionTo(origin, purpleAim, purpleSpatialAim, actor.forward).normalized;

        private void StartMurasakiPhase(MurasakiCastPhase phase)
        {
            bool continuing = MurasakiPhase != MurasakiCastPhase.Neutral;
            murasakiStartChest = continuing ? murasakiChest
                : poseApplied ? Quaternion.Inverse(rawChest) * chest.localRotation : Quaternion.identity;
            murasakiStartLeftWrist = continuing ? murasakiLeftWrist : Quaternion.Inverse(actor.rotation) * leftHand.rotation;
            murasakiStartRightWrist = continuing ? murasakiRightWrist : Quaternion.Inverse(actor.rotation) * rightHand.rotation;
            murasakiChest = murasakiStartChest;
            murasakiLeftWrist = murasakiStartLeftWrist;
            murasakiRightWrist = murasakiStartRightWrist;
            MurasakiPhase = phase;
            murasakiElapsed = 0f;
            murasakiStartLeftWeight = leftWeight;
            murasakiStartRightWeight = rightWeight;
            murasakiStartLeftOffset = leftOffset;
            murasakiStartRightOffset = rightOffset;
            if (phase != MurasakiCastPhase.Fusing) ClearConvergence();
        }

        private void ResetMurasakiCast()
        {
            MurasakiPhase = MurasakiCastPhase.Neutral;
            murasakiElapsed = murasakiLeftWeight = murasakiRightWeight = 0f;
            murasakiChest = Quaternion.identity;
            ClearConvergence();
        }

        private void AdvanceMurasakiCast(bool punching)
        {
            if (!animateMurasakiCast || punching)
            {
                ResetMurasakiCast();
                return;
            }
            bool holding = IsHoldingFusion;
            if (!holding && (HoldsAo || HoldsAka))
            {
                // A newly accepted ingredient must not wait for the old recovery.
                ResetMurasakiCast();
                return;
            }
            if (holding && MurasakiPhase == MurasakiCastPhase.Neutral)
                StartMurasakiPhase(MurasakiCastPhase.Holding);
            else if (!holding && MurasakiPhase is MurasakiCastPhase.Fusing or MurasakiCastPhase.Holding or MurasakiCastPhase.Aiming)
                StartMurasakiPhase(MurasakiCastPhase.Recovering);
            if (MurasakiPhase == MurasakiCastPhase.Neutral) return;
            murasakiElapsed += Time.deltaTime;
            if (MurasakiPhase == MurasakiCastPhase.Fusing && murasakiElapsed >= Mathf.Max(0.01f, murasakiFuseSeconds))
            {
                murasakiElapsed -= Mathf.Max(0.01f, murasakiFuseSeconds);
                MurasakiPhase = MurasakiCastPhase.Holding;
                ClearConvergence();
            }
            if (MurasakiPhase == MurasakiCastPhase.Releasing && murasakiElapsed >= Mathf.Max(0.01f, murasakiReleaseSeconds))
            {
                murasakiElapsed -= Mathf.Max(0.01f, murasakiReleaseSeconds);
                MurasakiPhase = MurasakiCastPhase.Recovering;
                murasakiStartLeftWeight = murasakiStartRightWeight = 1f;
                murasakiStartLeftOffset = murasakiLeftOffset;
                murasakiStartRightOffset = murasakiRightOffset;
                murasakiStartChest = murasakiChest;
                murasakiStartLeftWrist = murasakiLeftWrist;
                murasakiStartRightWrist = murasakiRightWrist;
            }
            if (MurasakiPhase == MurasakiCastPhase.Recovering && murasakiElapsed >= Mathf.Max(0.01f, murasakiRecoverSeconds))
            {
                ResetMurasakiCast();
                return;
            }
            bool releasing = MurasakiPhase == MurasakiCastPhase.Releasing;
            bool aiming = MurasakiPhase == MurasakiCastPhase.Aiming;
            bool recovering = MurasakiPhase == MurasakiCastPhase.Recovering;
            if (MurasakiPhase == MurasakiCastPhase.Holding)
            {
                murasakiLeftWeight = murasakiRightWeight = 1f;
                murasakiLeftOffset = murasakiLeftHoldOffset;
                murasakiRightOffset = murasakiRightHoldOffset;
                murasakiChest = Quaternion.Euler(-1f, 0f, 0f);
                return;
            }
            float duration = recovering ? murasakiRecoverSeconds : aiming ? .21f
                : releasing ? murasakiReleaseSeconds : murasakiFuseSeconds;
            float t = Mathf.SmoothStep(0f, 1f, murasakiElapsed / Mathf.Max(0.01f, duration));
            murasakiLeftWeight = recovering ? murasakiStartLeftWeight * (1f - t) : Mathf.Lerp(murasakiStartLeftWeight, 1f, t);
            murasakiRightWeight = recovering ? murasakiStartRightWeight * (1f - t) : Mathf.Lerp(murasakiStartRightWeight, 1f, t);
            murasakiLeftOffset = recovering ? murasakiStartLeftOffset : Vector3.Lerp(murasakiStartLeftOffset,
                aiming ? new Vector3(-.24f, -.11f, .24f)
                    : releasing ? purpleWasAimed ? murasakiStartLeftOffset : murasakiLeftReleaseOffset : murasakiLeftHoldOffset, t);
            Vector3 aimedRight = new Vector3(.22f, .03f, .59f);
            if (aiming)
            {
                Vector3 heading = actor.InverseTransformDirection(PurpleDirection(chest.position));
                aimedRight.x += Mathf.Clamp(heading.x * .25f, -.19f, .19f);
                aimedRight.y += Mathf.Clamp(heading.y * .52f, -.23f, .32f);
            }
            murasakiRightOffset = recovering ? murasakiStartRightOffset : Vector3.Lerp(murasakiStartRightOffset,
                aiming ? aimedRight : releasing ? purpleWasAimed
                    ? murasakiStartRightOffset + new Vector3(0f, .025f, .04f) : murasakiRightReleaseOffset : murasakiRightHoldOffset, t);
            murasakiChest = recovering ? Quaternion.Slerp(murasakiStartChest, Quaternion.identity, t)
                : Quaternion.Slerp(murasakiStartChest, Quaternion.Euler(releasing ? 6f : aiming ? -5f : -1f,
                    releasing || aiming ? -16f : 0f, 0f), t);
        }

        private void ClearConvergence()
        {
            convergencePending = false;
            if (fusionBlueRing != null) { fusionBlueRing.gameObject.SetActive(false); Destroy(fusionBlueRing.gameObject); }
            if (fusionRedRing != null) { fusionRedRing.gameObject.SetActive(false); Destroy(fusionRedRing.gameObject); }
            fusionBlueRing = fusionRedRing = null;
        }

        private void UpdateConvergence()
        {
            if (MurasakiPhase != MurasakiCastPhase.Fusing || !IsHoldingFusion) { ClearConvergence(); return; }
            if (convergencePending)
            {
                convergencePending = false;
                if (aoAim != null && aoAim.sharedMaterial != null)
                    fusionBlueRing = Ring(actor, aoAim.sharedMaterial, "Fusion presentation blue ring");
                if (akaAim != null && akaAim.sharedMaterial != null)
                    fusionRedRing = Ring(actor, akaAim.sharedMaterial, "Fusion presentation red ring");
            }
            float t = Mathf.SmoothStep(0f, 1f, murasakiElapsed / Mathf.Max(0.01f, murasakiFuseSeconds));
            UpdateConvergingRing(fusionBlueRing, fusionBlueStart, t, -1f);
            UpdateConvergingRing(fusionRedRing, fusionRedStart, t, 1f);
        }

        private void UpdateConvergingRing(LineRenderer ring, Vector3 start, float t, float side)
        {
            if (ring == null) return;
            ring.transform.position = Vector3.Lerp(actor.TransformPoint(start), fusionSocket.position, t)
                + actor.up * Mathf.Sin(t * Mathf.PI) * 0.07f;
            ring.transform.rotation = Quaternion.LookRotation(actor.forward, actor.up)
                * Quaternion.Euler(0f, side * 30f * (1f - t), side * t * 180f);
            float radius = Mathf.Lerp(0.12f, 0.025f, t);
            for (int i = 0; i < 48; i++)
            {
                float angle = i * Mathf.PI * 2f / 48f;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
        }

        private void OnAoCreated(SpellOrb orb)
        {
            if (!animateAoCast) return;
            StartAoPhase(AoCastPhase.Creating);
        }

        private void OnAoLaunched(SpellOrb orb)
        {
            if (!animateAoCast) return;
            StartAoPhase(AoCastPhase.Releasing);
        }

        private void StartAoPhase(AoCastPhase phase)
        {
            AoPhase = phase;
            aoElapsed = 0f;
            aoStartWeight = leftWeight;
            aoStartOffset = leftOffset;
            aoStartChest = aoChestEuler;
        }

        private void ResetAoCast()
        {
            AoPhase = AoCastPhase.Neutral;
            aoElapsed = aoWeight = 0f;
            aoChestEuler = Vector3.zero;
        }

        private void OnAkaCreated(SpellOrb orb)
        {
            if (animateAkaCast) StartAkaPhase(AkaCastPhase.Creating);
        }

        internal void StartAkaAim(Vector3 aimPoint, bool spatialAim)
        {
            if (!animateAkaCast || networkStopped) return;
            akaAimPoint = aimPoint;
            akaSpatialAim = spatialAim;
            StartAkaPhase(AkaCastPhase.Aiming);
        }

        private Vector3 AkaAimDirectionFrom(Vector3 origin) =>
            SpellOrb.DirectionTo(origin, akaAimPoint, akaSpatialAim, actor.forward);

        private void OnAkaLaunched(SpellOrb orb) => StartAkaRelease(orb.transform.forward);

        private void StartAkaRelease(Vector3 direction)
        {
            akaReleaseDirection = direction;
            if (animateAkaCast) StartAkaPhase(AkaCastPhase.Releasing);
        }

        private void StartAkaPhase(AkaCastPhase phase)
        {
            AkaPhase = phase;
            akaElapsed = 0f;
            akaStartWeight = rightWeight;
            akaStartOffset = rightOffset;
            akaStartChest = akaChestEuler;
            akaStartFingerExtension = akaFingerExtension;
        }

        private void ResetAkaCast()
        {
            AkaPhase = AkaCastPhase.Neutral;
            akaElapsed = akaWeight = 0f;
            akaChestEuler = Vector3.zero;
            akaFingerExtension = 0f;
        }

        private void AdvanceAkaCast(bool fusion, bool punching)
        {
            if (!animateAkaCast || fusion || punching)
            {
                ResetAkaCast();
                return;
            }
            bool holding = HoldsAka;
            if (holding && AkaPhase == AkaCastPhase.Neutral)
                StartAkaPhase(AkaCastPhase.Holding);
            else if (!holding && AkaPhase is (AkaCastPhase.Creating or AkaCastPhase.Holding or AkaCastPhase.Aiming))
                StartAkaPhase(AkaCastPhase.Recovering);
            if (AkaPhase == AkaCastPhase.Neutral) return;
            akaElapsed += Time.deltaTime;
            if (AkaPhase == AkaCastPhase.Creating && akaElapsed >= Mathf.Max(0.01f, AkaCreateSeconds))
            {
                akaElapsed -= Mathf.Max(0.01f, akaCreateSeconds);
                AkaPhase = AkaCastPhase.Holding;
            }
            if (AkaPhase == AkaCastPhase.Releasing && akaElapsed >= Mathf.Max(0.01f, akaReleaseSeconds))
            {
                akaElapsed -= Mathf.Max(0.01f, akaReleaseSeconds);
                AkaPhase = AkaCastPhase.Recovering;
                akaStartWeight = 1f;
                akaStartOffset = akaReleaseOffset;
                akaStartChest = new Vector3(-3f, -14f, -2f);
                akaStartFingerExtension = 1f;
            }
            if (AkaPhase == AkaCastPhase.Recovering && akaElapsed >= Mathf.Max(0.01f, akaRecoverSeconds))
                ResetAkaCast();

            if (AkaPhase == AkaCastPhase.Creating)
            {
                float t = Mathf.SmoothStep(0f, 1f, akaElapsed / Mathf.Max(0.01f, akaCreateSeconds));
                akaWeight = Mathf.Lerp(akaStartWeight, 1f, t);
                akaOffset = Vector3.Lerp(akaStartOffset, akaHoldOffset, t);
                akaChestEuler = Vector3.Lerp(akaStartChest, new Vector3(-2f, -9f, -2f), t);
                akaFingerExtension = 0f;
            }
            else if (AkaPhase == AkaCastPhase.Holding)
            {
                akaWeight = 1f;
                akaOffset = akaHoldOffset;
                akaChestEuler = new Vector3(-2f, -9f, -2f);
                akaFingerExtension = 0f;
            }
            else if (AkaPhase == AkaCastPhase.Aiming)
            {
                akaWeight = 1f;
                akaOffset = akaReleaseOffset;
                akaChestEuler = new Vector3(-3f, -14f, -2f);
                akaFingerExtension = 1f;
            }
            else if (AkaPhase == AkaCastPhase.Releasing)
            {
                float t = Mathf.SmoothStep(0f, 1f, akaElapsed / Mathf.Max(0.01f, akaReleaseSeconds));
                akaWeight = Mathf.Lerp(akaStartWeight, 1f, t);
                akaOffset = Vector3.Lerp(akaStartOffset, akaReleaseOffset, t);
                akaChestEuler = Vector3.Lerp(akaStartChest, new Vector3(-3f, -14f, -2f), t);
                akaFingerExtension = Mathf.Lerp(akaStartFingerExtension, 1f, t);
            }
            else if (AkaPhase == AkaCastPhase.Recovering)
            {
                float t = Mathf.SmoothStep(0f, 1f, akaElapsed / Mathf.Max(0.01f, akaRecoverSeconds));
                akaWeight = akaStartWeight * (1f - t);
                akaOffset = akaStartOffset;
                akaChestEuler = akaStartChest;
                akaFingerExtension = akaStartFingerExtension;
            }
        }

        private void AdvanceAoCast(bool fusion, bool punching)
        {
            if (!animateAoCast || fusion || punching)
            {
                ResetAoCast();
                return;
            }
            bool holding = HoldsAo;
            if (holding && AoPhase == AoCastPhase.Neutral)
                StartAoPhase(AoCastPhase.Holding); // Re-enable never invents another cast.
            else if (!holding && (AoPhase == AoCastPhase.Creating || AoPhase == AoCastPhase.Holding))
                StartAoPhase(AoCastPhase.Recovering); // Consumed/destroyed is not a launch.

            if (AoPhase == AoCastPhase.Neutral) return;
            aoElapsed += Time.deltaTime;
            if (AoPhase == AoCastPhase.Creating && aoElapsed >= Mathf.Max(0.01f, aoCreateSeconds))
            {
                aoElapsed -= Mathf.Max(0.01f, aoCreateSeconds);
                AoPhase = AoCastPhase.Holding;
            }
            if (AoPhase == AoCastPhase.Releasing && aoElapsed >= Mathf.Max(0.01f, aoReleaseSeconds))
            {
                aoElapsed -= Mathf.Max(0.01f, aoReleaseSeconds);
                AoPhase = AoCastPhase.Recovering;
                aoStartWeight = 1f;
                aoStartOffset = aoReleaseOffset;
                aoStartChest = new Vector3(-3f, 12f, 2f);
            }
            if (AoPhase == AoCastPhase.Recovering && aoElapsed >= Mathf.Max(0.01f, aoRecoverSeconds))
                ResetAoCast();

            if (AoPhase == AoCastPhase.Creating)
            {
                float t = Mathf.SmoothStep(0f, 1f, aoElapsed / Mathf.Max(0.01f, aoCreateSeconds));
                aoWeight = Mathf.Lerp(aoStartWeight, 1f, t);
                aoOffset = Vector3.Lerp(aoStartOffset, aoHoldOffset, t);
                aoChestEuler = Vector3.Lerp(aoStartChest, new Vector3(-2f, 7f, 2f), t);
            }
            else if (AoPhase == AoCastPhase.Holding)
            {
                aoWeight = 1f;
                aoOffset = aoHoldOffset;
                aoChestEuler = new Vector3(-2f, 7f, 2f);
            }
            else if (AoPhase == AoCastPhase.Releasing)
            {
                float t = Mathf.SmoothStep(0f, 1f, aoElapsed / Mathf.Max(0.01f, aoReleaseSeconds));
                aoWeight = Mathf.Lerp(aoStartWeight, 1f, t);
                aoOffset = Vector3.Lerp(aoStartOffset, aoReleaseOffset, t);
                aoChestEuler = Vector3.Lerp(aoStartChest, new Vector3(-3f, 12f, 2f), t);
            }
            else if (AoPhase == AoCastPhase.Recovering)
            {
                float t = Mathf.SmoothStep(0f, 1f, aoElapsed / Mathf.Max(0.01f, aoRecoverSeconds));
                aoWeight = aoStartWeight * (1f - t);
                aoOffset = aoStartOffset;
                aoChestEuler = aoStartChest;
            }
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this))
            {
                if (aimInput != null && aimInput.SpatialAimView != null) HideAim();
                return;
            }
            if (leftHand == null || rightHand == null) return;
            if (motion.ShowingDomainCast)
            {
                // The motion graph has already sampled the current fingers this frame.
                akaFingersPosed = false;
                aoV10Hand?.BeginFrame();
                akaV10Hand?.BeginFrame();
                ResetAkaCast();
                UpdateAkaCharge();
                UpdateSockets();
                HideAim();
                return;
            }
            bool stopped = (life != null && life.IsStopped) || (health != null && (health.IsDefeated || health.IsDamageStopped));
            if (stopped || networkStopped)
            {
                ResetAoCast();
                ResetAkaCast();
                UpdateAkaCharge();
                ResetMurasakiCast();
                // The base graph also freezes: leave its final corrected pose intact.
                UpdateSockets();
                HideAim();
                ReleaseVisual(ref blueVisual); ReleaseVisual(ref redVisual); ReleaseVisual(ref purpleVisual);
                return;
            }
            bool fusion = IsHoldingFusion;
            bool left = fusion || HoldsAo;
            bool right = fusion || HoldsAka;
            if (motion.isActiveAndEnabled && motion.GraphReady && Time.deltaTime > 0f)
            {
                // GojoTwoHitMotion sampled the raw animation earlier this same LateUpdate.
                // Never add our previous result to itself and never alter an accepted punch.
                poseApplied = false;
                aoV10Hand?.BeginFrame();
                akaV10Hand?.BeginFrame();
                bool punching = networkPresentation ? motion.IsNetworkStriking : punch != null && punch.IsAttacking;
                AdvanceMurasakiCast(punching);
                bool fusionPose = animateMurasakiCast && MurasakiPhase != MurasakiCastPhase.Neutral;
                AdvanceAoCast(fusion || fusionPose, punching);
                AdvanceAkaCast(fusion || fusionPose, punching);
                bool aoPose = animateAoCast && AoPhase != AoCastPhase.Neutral;
                bool akaPose = animateAkaCast && AkaPhase != AkaCastPhase.Neutral;
                if (punching) leftWeight = rightWeight = 0f;
                else
                {
                    float step = Time.deltaTime / Mathf.Max(0.01f, blendSeconds);
                    leftWeight = fusionPose ? murasakiLeftWeight : aoPose ? aoWeight : Mathf.MoveTowards(leftWeight, left ? 1f : 0f, step);
                    rightWeight = fusionPose ? murasakiRightWeight : akaPose ? akaWeight : Mathf.MoveTowards(rightWeight, right ? 1f : 0f, step);
                }
                float blend = 1f - Mathf.Exp(-Time.deltaTime / 0.08f);
                Vector3 targetLeft = new Vector3(fusion ? -0.17f : -0.28f, fusion ? 0.01f : -0.04f, fusion ? 0.36f : 0.30f);
                leftOffset = Vector3.Lerp(leftOffset, fusionPose ? murasakiLeftOffset : aoPose ? aoOffset : targetLeft, blend);
                Vector3 targetRight = new Vector3(fusion ? 0.17f : 0.28f, fusion ? 0.01f : -0.04f, fusion ? 0.36f : 0.30f);
                rightOffset = Vector3.Lerp(rightOffset, fusionPose ? murasakiRightOffset : akaPose ? akaOffset : targetRight, blend);
                CacheRawPose();
                if (fusionPose) chest.localRotation = rawChest * murasakiChest;
                else if (aoPose || akaPose)
                {
                    Quaternion delta = aoPose
                        ? Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(aoChestEuler), aoWeight)
                        : Quaternion.identity;
                    if (akaPose)
                    {
                        Quaternion rightDelta = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(akaChestEuler), akaWeight);
                        // Both hands share ONE chest result from the raw pose. Never
                        // multiply two corrections or let the last-updated hand win.
                        delta = aoPose ? Quaternion.Slerp(delta, rightDelta,
                            akaWeight / Mathf.Max(0.0001f, aoWeight + akaWeight)) : rightDelta;
                    }
                    chest.localRotation = rawChest * delta;
                }
                ApplyArm(leftUpper, leftLower, leftHand, leftOffset, -1f, leftWeight);
                ApplyArm(rightUpper, rightLower, rightHand, rightOffset, 1f, rightWeight);
                if (aoPose && hasAoPalmBasis)
                {
                    Vector3 fingers = actor.forward + actor.up * .12f;
                    Quaternion wrist = aoV10Hand?.WristRotation(fingers, actor.up)
                        ?? (Quaternion.LookRotation(fingers, actor.up) * Quaternion.Inverse(aoPalmBasis));
                    leftHand.rotation = Quaternion.Slerp(leftHand.rotation, wrist, aoWeight);
                    aoV10Hand?.Apply(aoWeight, 0f);
                }
                if (akaPose && hasAkaPalmBasis)
                {
                    if (AkaPhase == AkaCastPhase.Aiming) akaReleaseDirection = AkaAimDirectionFrom(rightHand.position);
                    Vector3 fire = akaReleaseDirection.sqrMagnitude > .01f ? akaReleaseDirection : actor.forward;
                    if (akaV10Hand != null)
                    {
                        Quaternion raised = akaV10Hand.WristRotation(actor.up + actor.forward * .12f,
                            -actor.right - actor.forward * .22f);
                        Vector3 palm = Vector3.ProjectOnPlane(-actor.right - actor.up * .36f, fire);
                        Quaternion aimed = akaV10Hand.WristRotation(fire, palm.sqrMagnitude > .01f ? palm : actor.up);
                        Quaternion wrist = Quaternion.Slerp(rightHand.rotation, Quaternion.Slerp(raised, aimed, akaFingerExtension), akaWeight);
                        Vector3 axis = (rightHand.position - rightLower.position).normalized;
                        Vector3 forearmPalm = Vector3.ProjectOnPlane(rightLower.TransformDirection(akaForearmPalm), axis);
                        Vector3 wristPalm = Vector3.ProjectOnPlane(wrist * akaV10Hand.PalmNormal, axis);
                        float roll = Vector3.SignedAngle(forearmPalm, wristPalm, axis);
                        rightLower.rotation = Quaternion.AngleAxis(roll * .45f * akaWeight, axis) * rightLower.rotation;
                        rightHand.rotation = wrist;
                        akaV10Hand.Apply(akaWeight, akaFingerExtension);
                    }
                    else
                    {
                        bool aiming = akaFingerExtension > .5f;
                        Vector3 direction = aiming ? fire : !UsesAkaPreparation ? actor.forward : actor.up;
                        Quaternion wrist = Quaternion.LookRotation(direction, -actor.right) * Quaternion.Inverse(akaPalmBasis);
                        rightHand.rotation = Quaternion.Slerp(rightHand.rotation, wrist, akaWeight);
                        if (UsesAkaPreparation) ApplyAkaFingers(aiming);
                    }
                }
                else akaFingersPosed = false;
                if (fusionPose && hasAoPalmBasis && hasAkaPalmBasis)
                {
                    // Blend from the actual previous wrist pose; a held ingredient
                    // already has weight 1, which must not cause a 90-degree snap.
                    bool releasing = MurasakiPhase == MurasakiCastPhase.Releasing;
                    bool aiming = MurasakiPhase == MurasakiCastPhase.Aiming;
                    bool recovering = MurasakiPhase == MurasakiCastPhase.Recovering;
                    Quaternion leftTarget = Quaternion.LookRotation(Vector3.up, releasing ? Vector3.forward : Vector3.right) * Quaternion.Inverse(aoPalmBasis);
                    Quaternion rightTarget = Quaternion.LookRotation(Vector3.up, releasing ? Vector3.forward : -Vector3.right) * Quaternion.Inverse(akaPalmBasis);
                    if (aiming || releasing && purpleWasAimed)
                    {
                        Vector3 forward = PurpleDirection(rightHand.position);
                        Vector3 fingers = Vector3.ProjectOnPlane(actor.up + actor.right * .22f, forward);
                        if (fingers.sqrMagnitude < .01f) fingers = actor.right;
                        if (akaV10Hand != null)
                            rightTarget = Quaternion.Inverse(actor.rotation) * akaV10Hand.WristRotation(fingers, forward);
                        akaV10Hand?.ApplyOpen(Mathf.Clamp01(MurasakiPhaseElapsed / (aiming ? .16f : .07f)) * murasakiRightWeight);
                    }
                    float t = MurasakiPhase == MurasakiCastPhase.Holding ? 1f : Mathf.SmoothStep(0f, 1f,
                        murasakiElapsed / Mathf.Max(0.01f, aiming ? .19f : releasing ? murasakiReleaseSeconds : murasakiFuseSeconds));
                    murasakiLeftWrist = recovering ? murasakiStartLeftWrist : Quaternion.Slerp(murasakiStartLeftWrist, leftTarget, t);
                    murasakiRightWrist = recovering ? murasakiStartRightWrist : Quaternion.Slerp(murasakiStartRightWrist, rightTarget, t);
                    leftHand.rotation = Quaternion.Slerp(leftHand.rotation, actor.rotation * murasakiLeftWrist, murasakiLeftWeight);
                    rightHand.rotation = Quaternion.Slerp(rightHand.rotation, actor.rotation * murasakiRightWrist, murasakiRightWeight);
                }
                if (!punching && MurasakiPhase != MurasakiCastPhase.Aiming)
                    simplePose?.Apply(simple.ActivationPoseWeight);
                poseApplied = leftWeight > 0f || rightWeight > 0f;
            }
            UpdateSockets();
            UpdateAkaCharge();
            if (networkPresentation)
            {
                UpdateConvergence();
                LastUpdatedFrame = Time.frameCount;
                return;
            }
            DrawAim(aoAim, ao.ActiveOrb, left && !fusion);
            DrawAim(akaAim, aka.ActiveOrb, right && !fusion);
            DrawAim(fusionAim, murasaki.ActiveOrb, fusion);
            UpdateVisual(ref blueVisual, ao.ActiveOrb, left && !fusion, AoHeldScale);
            UpdateVisual(ref redVisual, aka.ActiveOrb, right && !fusion, AkaHeldScale);
            UpdateVisual(ref purpleVisual, murasaki.ActiveOrb, fusion, PurpleHeldScale);
            UpdateConvergence();
            LastUpdatedFrame = Time.frameCount;
        }

        private void ApplyArm(Transform upper, Transform lower, Transform hand, Vector3 offset, float side, float weight)
        {
            if (weight <= 0f) return;
            Quaternion upperRaw = upper.localRotation, lowerRaw = lower.localRotation, handRaw = hand.localRotation;
            Quaternion handWorld = hand.rotation;
            Vector3 target = chest.position + actor.right * offset.x + actor.up * offset.y + actor.forward * offset.z;
            Vector3 hint = upper.position + actor.right * (side * 0.35f) - actor.up * 0.28f;
            SolveArm(upper, lower, hand, target, hint);
            hand.rotation = handWorld;
            upper.localRotation = Quaternion.Slerp(upperRaw, upper.localRotation, weight);
            lower.localRotation = Quaternion.Slerp(lowerRaw, lower.localRotation, weight);
            hand.localRotation = Quaternion.Slerp(handRaw, hand.localRotation, weight);
        }

        internal static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 hint,
            float reachScale = .94f)
        {
            Vector3 shoulder = upper.position;
            float a = Vector3.Distance(shoulder, lower.position), b = Vector3.Distance(lower.position, hand.position);
            Vector3 toTarget = target - shoulder;
            if (a < 0.001f || b < 0.001f || toTarget.sqrMagnitude < 0.000001f) return;
            Vector3 direction = toTarget.normalized;
            float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(a - b) + 0.001f, (a + b) * reachScale);
            target = shoulder + direction * distance;
            Vector3 bend = Vector3.ProjectOnPlane(hint - shoulder, direction);
            if (bend.sqrMagnitude < 0.000001f) bend = Vector3.ProjectOnPlane(upper.forward, direction);
            bend.Normalize();
            float along = (a * a - b * b + distance * distance) / (2f * distance);
            Vector3 elbow = shoulder + direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
        }

        private void CacheRawPose()
        {
            rawChest = chest.localRotation;
            raw[0] = leftUpper.localRotation; raw[1] = leftLower.localRotation; raw[2] = leftHand.localRotation;
            raw[3] = rightUpper.localRotation; raw[4] = rightLower.localRotation; raw[5] = rightHand.localRotation;
        }

        private void RestorePose()
        {
            if (!poseApplied || leftHand == null || rightHand == null) return;
            chest.localRotation = rawChest;
            leftUpper.localRotation = raw[0]; leftLower.localRotation = raw[1]; leftHand.localRotation = raw[2];
            rightUpper.localRotation = raw[3]; rightLower.localRotation = raw[4]; rightHand.localRotation = raw[5];
            poseApplied = false;
        }

        private void UpdateSockets()
        {
            // Root-owned, unit-scale sockets follow world-space bones: FBX import scale
            // must not shrink the original projectile visual size or gameplay sphere radius.
            Vector3 offset = actor.right * orbOffset.x + actor.up * orbOffset.y + actor.forward * orbOffset.z;
            aoSocket.position = leftHand.position + offset;
            akaSocket.position = rightHand.position + offset;
            const float IngredientVisualRadius = .24f;
            if (aoV10Hand != null && HoldsAo && aoWeight > 0f)
                aoSocket.position = Vector3.Lerp(aoSocket.position,
                    aoV10Hand.CupCenter(IngredientVisualRadius * AoHeldScale), aoWeight);
            if (UsesAkaPreparation && HoldsAka)
            {
                if (akaV10Hand != null && akaWeight > 0f)
                    akaSocket.position = Vector3.Lerp(akaSocket.position,
                        akaV10Hand.IndexOrbCenter(IngredientVisualRadius * AkaHeldScale), akaWeight);
                else if (akaFingerBones[2] != null && akaFingerBones[1] != null)
                    akaSocket.position = akaFingerBones[2].position
                        + (akaFingerBones[2].position - akaFingerBones[1].position).normalized * .12f;
            }
            fusionSocket.position = (leftHand.position + rightHand.position) * 0.5f
                + actor.forward * fusionForwardOffset + actor.up * orbOffset.y;
            if (MurasakiPhase == MurasakiCastPhase.Aiming)
                fusionSocket.position = Vector3.Lerp(fusionSocket.position, rightHand.position +
                    PurpleDirection(rightHand.position) * .23f, Mathf.SmoothStep(0f, 1f, murasakiElapsed / .20f));
            Quaternion rotation = Quaternion.LookRotation(actor.forward, actor.up);
            aoSocket.rotation = akaSocket.rotation = fusionSocket.rotation = rotation;
        }

        private void DrawAim(LineRenderer line, SpellOrb orb, bool holding)
        {
            if (line == null) return;
            line.enabled = holding && orb != null && orb.IsAvailable && !orb.IsLaunched;
            if (!line.enabled) return;
            bool purple = orb == murasaki.ActiveOrb;
            float radius = purple ? 0.40f * PurpleHeldScale
                : 0.26f * (orb == ao.ActiveOrb ? AoHeldScale : AkaHeldScale);
            Vector3 lockedDirection = purple && MurasakiPhase == MurasakiCastPhase.Aiming ? PurpleDirection(orb.transform.position)
                : orb == aka.ActiveOrb && AkaPhase == AkaCastPhase.Aiming ? AkaAimDirectionFrom(orb.transform.position) : Vector3.zero;
            bool lockedAim = lockedDirection.sqrMagnitude > .001f;
            Camera view = aimInput != null ? aimInput.SpatialAimView : null;
            if (view != null)
            {
                line.enabled = aimInput.isActiveAndEnabled && aimInput.ShowsAim && !aimInput.IsFirstPerson;
                if (line.enabled)
                {
                    Vector3 guideDirection = lockedAim ? lockedDirection
                        : aimInput.AimDirectionFrom(orb.transform.position);
                    DuelAimVisuals.DrawGuide(line, view, orb.transform.position, guideDirection, radius, orb.MaximumDistance);
                }
                return;
            }
            Vector3 direction = lockedAim ? lockedDirection
                : aimMarker != null ? Vector3.ProjectOnPlane(aimMarker.position - orb.transform.position, Vector3.up) : actor.forward;
            // Match HeldSpell/MurasakiSpell's near-origin launch fallback exactly.
            if (direction.sqrMagnitude < 0.01f) direction = actor.forward;
            direction.Normalize();
            Vector3 start = orb.transform.position + direction * radius;
            Vector3 end = start + direction * aimLength;
            Vector3 wing = Vector3.Cross(Vector3.up, direction) * 0.09f;
            line.SetPosition(0, start); line.SetPosition(1, end);
            line.SetPosition(2, end - direction * 0.18f + wing);
            line.SetPosition(3, end); line.SetPosition(4, end - direction * 0.18f - wing);
        }

        private void UpdateAkaCharge()
        {
            bool charging = UsesAkaPreparation && AkaPhase == AkaCastPhase.Creating && akaAim != null;
            if (!charging)
            {
                if (akaCharge != null) akaCharge.enabled = false;
                return;
            }
            if (akaCharge == null)
            {
                akaCharge = Ring(akaSocket, akaAim.sharedMaterial, "Aka charge spiral");
                akaCharge.loop = false;
                akaCharge.startColor = new Color(1f, 0.05f, 0.12f, 0.1f);
                akaCharge.endColor = new Color(1f, 0.10f, 0.18f);
                akaCharge.startWidth = 0.016f;
            }
            akaCharge.enabled = true;
            float progress = Mathf.Clamp01(akaElapsed / AkaCreateSeconds);
            for (int i = 0; i < akaCharge.positionCount; i++)
            {
                float along = i / (akaCharge.positionCount - 1f);
                float angle = (along * 2.2f + progress * 1.4f) * Mathf.PI * 2f;
                float radius = Mathf.Lerp(0.95f, 0.08f, progress) * (1f - along);
                akaCharge.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, radius * 0.4f,
                    Mathf.Sin(angle) * radius));
            }
        }

        private void HideAim()
        {
            if (aoAim != null) aoAim.enabled = false;
            if (akaAim != null) akaAim.enabled = false;
            if (fusionAim != null) fusionAim.enabled = false;
        }

        private void UpdateVisual(ref HeldVisual state, SpellOrb orb, bool holding, float scale)
        {
            if (!holding || orb == null || !orb.IsAvailable || orb.IsLaunched)
            {
                ReleaseVisual(ref state);
                return;
            }
            if (state == null || state.orb != orb)
            {
                ReleaseVisual(ref state);
                var visual = orb.transform.Find("Visual");
                var renderer = visual != null ? visual.GetComponent<Renderer>() : null;
                if (renderer == null) return;
                state = new HeldVisual { orb = orb, visual = visual, originalScale = visual.localScale };
                state.firstRing = Ring(orb.transform, renderer.sharedMaterial, "Held charge ring A");
                state.secondRing = Ring(orb.transform, renderer.sharedMaterial, "Held charge ring B");
            }
            state.visual.localScale = state.originalScale * scale;
            float radius = Mathf.Max(state.originalScale.x, state.originalScale.y, state.originalScale.z) * scale * 0.64f;
            radius *= 1f + Mathf.Sin(Time.time * 4f) * 0.045f;
            for (int i = 0; i < 48; i++)
            {
                float angle = i * Mathf.PI * 2f / 48f;
                Vector3 point = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * radius;
                state.firstRing.SetPosition(i, point); state.secondRing.SetPosition(i, point);
            }
            state.firstRing.transform.localRotation = Quaternion.Euler(25f, Time.time * 65f, 30f);
            state.secondRing.transform.localRotation = Quaternion.Euler(85f, -Time.time * 45f, -20f);
        }

        private static LineRenderer Ring(Transform parent, Material material, string name)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false; line.positionCount = 48; line.loop = true;
            line.startWidth = line.endWidth = 0.007f;
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static void ReleaseVisual(ref HeldVisual state)
        {
            if (state == null) return;
            if (state.visual != null) state.visual.localScale = state.originalScale;
            if (state.firstRing != null) { state.firstRing.gameObject.SetActive(false); Destroy(state.firstRing.gameObject); }
            if (state.secondRing != null) { state.secondRing.gameObject.SetActive(false); Destroy(state.secondRing.gameObject); }
            state = null;
        }

        private void OnDisable()
        {
            if (ao != null)
            {
                ao.Created -= OnAoCreated;
                ao.Launched -= OnAoLaunched;
            }
            if (aka != null)
            {
                aka.Created -= OnAkaCreated;
                aka.ReleaseQueued -= StartAkaAim;
                aka.Launched -= OnAkaLaunched;
            }
            if (murasaki != null)
            {
                murasaki.Fused -= OnMurasakiFused;
                murasaki.ReleaseQueued -= StartPurpleAim;
                murasaki.Launched -= OnMurasakiLaunched;
            }
            RestorePose();
            aoV10Hand?.Restore();
            akaV10Hand?.Restore();
            RestoreAkaFingers();
            if (akaCharge != null) akaCharge.enabled = false;
            ResetAoCast();
            ResetAkaCast();
            ResetMurasakiCast();
            leftWeight = rightWeight = 0;
            HideAim();
            ReleaseVisual(ref blueVisual); ReleaseVisual(ref redVisual); ReleaseVisual(ref purpleVisual);
        }
    }
}
