using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Prototype
{
    // Full-clip viewer, or an explicitly selected pose-only adapter in a trial scene.
    [DisallowMultipleComponent]
    public sealed class GojoPunchReview : MonoBehaviour
    {
        public Animator animator;
        public Camera previewCamera;
        public AnimationClip[] punches;
        public string[] punchLabels;
        [Min(0.1f)] public float playbackSpeed = 1f;
        [Range(0, 5)] public int selectedPunch;
        public bool showOriginalRootMovement = true;
        [Tooltip("Pose-correction adapter only; no keyboard, controller playback or camera control.")]
        public bool externalPoseOnly;
        public bool externalJabMirrored;
        [Tooltip("T toggles this non-destructive correction for punch 2 only.")]
        public bool jabArmCorrection = true;
        [Range(0f, 2f)] public float jabCorrectionStrength = 1f;
        [Tooltip("T toggles this left-hand guard correction while punch 3 is selected.")]
        public bool rightHookGuardCorrection = true;
        [Range(0f, 2f)] public float rightHookGuardStrength = 1f;
        [Tooltip("T toggles this left-hand guard correction while punch 4 is selected.")]
        public bool rightStraightGuardCorrection = true;
        [Range(0f, 2f)] public float rightStraightGuardStrength = 1f;
        [Tooltip("T toggles the extra forward reach during punch 6's swing only.")]
        public bool leftHookReachCorrection = true;
        [Range(0f, 2f)] public float leftHookReachStrength = 1f;
        [Range(0.2f, 0.55f)] public float leftHookDesiredForward = 0.40f;

        private Vector3 origin;
        private Quaternion rotation;
        private static readonly Vector3 CameraOffset = new Vector3(2.9f, 0.6f, 4f);
        private Transform leftUpperArm, leftForearm, leftHand, head;
        private Quaternion rawUpperArm, rawForearm, rawHand;
        private bool jabPoseWasCorrected;
        private bool cachedRightArm;

        public float LastJabCorrectionWeight { get; private set; }
        public bool JabCorrectionApplied => jabPoseWasCorrected;

        public int CurrentIndex { get; private set; } = -1;
        public bool ControlsEnabled { get; set; } = true;
        public float NormalizedTime => animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
        public string CurrentLabel => CurrentIndex < 0 ? "Idle" : punchLabels[CurrentIndex];

        private void Awake()
        {
            if (externalPoseOnly) return;
            origin = animator.transform.position;
            rotation = animator.transform.rotation;
            animator.applyRootMotion = showOriginalRootMovement;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PlayIdle();
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            // Undo our last additive result before the Animator samples again.
            // This also prevents accumulation when an ended clip holds its pose.
            RestoreJabPose();
            if (externalPoseOnly) return;
            animator.speed = Mathf.Max(0.1f, playbackSpeed);
            if (!ControlsEnabled || Keyboard.current == null)
            {
                return;
            }
            var keyboard = Keyboard.current;
            if (keyboard.tKey.wasPressedThisFrame)
            {
                if (CurrentIndex == 5) leftHookReachCorrection = !leftHookReachCorrection;
                else if (CurrentIndex == 3) rightStraightGuardCorrection = !rightStraightGuardCorrection;
                else if (CurrentIndex == 2) rightHookGuardCorrection = !rightHookGuardCorrection;
                else jabArmCorrection = !jabArmCorrection;
            }
            if (keyboard.digit1Key.wasPressedThisFrame) PlayPunch(0);
            else if (keyboard.digit2Key.wasPressedThisFrame) PlayPunch(1);
            else if (keyboard.digit3Key.wasPressedThisFrame) PlayPunch(2);
            else if (keyboard.digit4Key.wasPressedThisFrame) PlayPunch(3);
            else if (keyboard.digit5Key.wasPressedThisFrame) PlayPunch(4);
            else if (keyboard.digit6Key.wasPressedThisFrame) PlayPunch(5);
            else if (keyboard.digit0Key.wasPressedThisFrame) PlayIdle();
            else if (keyboard.spaceKey.wasPressedThisFrame) PlaySelectedPunch();
        }

        [ContextMenu("Play selected punch (Play mode only)")]
        public void PlaySelectedPunch()
        {
            if (Application.isPlaying)
            {
                PlayPunch(selectedPunch);
            }
        }

        public void PlayPunch(int index)
        {
            if (index < 0 || index >= punches.Length)
            {
                throw new System.ArgumentOutOfRangeException(nameof(index));
            }
            selectedPunch = CurrentIndex = index;
            ResetAt("Punch" + (index + 1));
        }

        public void PlayIdle()
        {
            CurrentIndex = -1;
            ResetAt("Idle");
        }

        private void ResetAt(string state)
        {
            RestoreJabPose();
            // No CrossFade, shortened window, transition or temporal resampling.
            animator.Rebind();
            animator.transform.SetPositionAndRotation(origin, rotation);
            animator.speed = Mathf.Max(0.1f, playbackSpeed);
            animator.Play(state, 0, 0f);
            animator.Update(0f);
            UpdateCamera();
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (externalPoseOnly) return;
            ApplyJabPoseCorrection();
            UpdateCamera();
        }

        public void ApplyExternalPoseCorrection(int originalPunchIndex)
        {
            if (!externalPoseOnly) return;
            CurrentIndex = originalPunchIndex;
            ApplyJabPoseCorrection();
        }

        public void RestoreJabPose()
        {
            if (!jabPoseWasCorrected) return;
            if (leftUpperArm != null) leftUpperArm.localRotation = rawUpperArm;
            if (leftForearm != null) leftForearm.localRotation = rawForearm;
            if (leftHand != null) leftHand.localRotation = rawHand;
            jabPoseWasCorrected = false;
            LastJabCorrectionWeight = 0f;
        }

        public void ApplyJabPoseCorrection()
        {
            if (CurrentIndex == 5)
            {
                ApplyLeftHookReachCorrection();
                return;
            }
            // Keep this API name for existing review tools; punches 3 and 4 use
            // the same reversible left-arm solver with independent profiles.
            bool hook = CurrentIndex == 2;
            bool straight = CurrentIndex == 3;
            bool guard = hook || straight;
            bool mirrorGuard = externalPoseOnly && externalJabMirrored && CurrentIndex == 1;
            if (CurrentIndex != 1 && !guard) return;
            bool correctionEnabled = straight ? rightStraightGuardCorrection : hook ? rightHookGuardCorrection : jabArmCorrection;
            float strength = straight ? rightStraightGuardStrength : hook ? rightHookGuardStrength : jabCorrectionStrength;
            if (!correctionEnabled || jabPoseWasCorrected || strength <= 0f) return;
            if (leftUpperArm == null || cachedRightArm != mirrorGuard)
            {
                leftUpperArm = animator.GetBoneTransform(mirrorGuard ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                leftForearm = animator.GetBoneTransform(mirrorGuard ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                leftHand = animator.GetBoneTransform(mirrorGuard ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                cachedRightArm = mirrorGuard;
            }
            if (leftUpperArm == null || leftForearm == null || leftHand == null || head == null) return;

            Vector3 centre = head.position + animator.transform.up * 0.08f;
            float distance = PointSegmentDistance(centre, leftForearm.position, leftHand.position);
            // Feather the adjustment away as the left hand moves from the face.
            float weight = 1f - Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(guard ? 0.24f : 0.13f, guard ? 0.40f : 0.30f, distance));
            weight *= strength;
            if (weight < 0.0001f) return;
            Vector3 outward = (mirrorGuard ? 1f : -1f) * animator.transform.right;
            Vector3 shift = outward * ((guard ? 0.10f : 0.14f) * weight)
                + animator.transform.forward * ((guard ? 0.04f : 0.05f) * weight);
            Vector3 target = leftHand.position + shift;
            Vector3 hint = leftForearm.position + outward * ((guard ? 0.05f : 0.07f) * weight);
            rawUpperArm = leftUpperArm.localRotation;
            rawForearm = leftForearm.localRotation;
            rawHand = leftHand.localRotation;
            Quaternion handWorldRotation = leftHand.rotation;
            SolveArm(leftUpperArm, leftForearm, leftHand, target, hint);
            leftHand.rotation = handWorldRotation;
            jabPoseWasCorrected = true;
            LastJabCorrectionWeight = weight;
        }

        private void ApplyLeftHookReachCorrection()
        {
            if (!leftHookReachCorrection || jabPoseWasCorrected || leftHookReachStrength <= 0f) return;
            float time = Mathf.Clamp01(NormalizedTime);
            // Measured source swing: only augment the middle of the clip.
            // Keep the original starting guard, recovery and full clip timing.
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.42f, time))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.60f, time)))
                * leftHookReachStrength;
            if (weight < 0.0001f) return;
            if (leftUpperArm == null || cachedRightArm)
            {
                leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                leftForearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                cachedRightArm = false;
            }
            if (leftUpperArm == null || leftForearm == null || leftHand == null) return;
            Vector3 forward = animator.transform.forward;
            float originalForward = Vector3.Dot(leftHand.position - leftUpperArm.position, forward);
            float extra = Mathf.Max(0f, leftHookDesiredForward - originalForward) * weight;
            if (extra < 0.0001f) return;
            rawUpperArm = leftUpperArm.localRotation;
            rawForearm = leftForearm.localRotation;
            rawHand = leftHand.localRotation;
            Quaternion handWorldRotation = leftHand.rotation;
            Vector3 target = leftHand.position + forward * extra;
            Vector3 hint = leftForearm.position - animator.transform.right * (0.06f * weight);
            // Limit reach below full extension so a hook stays bent, not a jab.
            SolveArm(leftUpperArm, leftForearm, leftHand, target, hint, 0.88f);
            leftHand.rotation = handWorldRotation;
            jabPoseWasCorrected = true;
            LastJabCorrectionWeight = weight;
        }

        private static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 hint, float maxReachRatio = 1f)
        {
            Vector3 shoulder = upper.position;
            float upperLength = Vector3.Distance(shoulder, lower.position);
            float lowerLength = Vector3.Distance(lower.position, hand.position);
            Vector3 direction = target - shoulder;
            float minimum = Mathf.Abs(upperLength - lowerLength) + 0.001f;
            float maximum = Mathf.Max(minimum, (upperLength + lowerLength) * maxReachRatio - 0.001f);
            float distance = Mathf.Clamp(direction.magnitude, minimum, maximum);
            direction.Normalize();
            target = shoulder + direction * distance;
            Vector3 bend = Vector3.ProjectOnPlane(hint - shoulder, direction);
            if (bend.sqrMagnitude < 0.000001f) bend = Vector3.ProjectOnPlane(upper.forward, direction);
            bend.Normalize();
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 elbow = shoulder + direction * along + bend * height;
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
        }

        public static float PointSegmentDistance(Vector3 point, Vector3 start, Vector3 end)
        {
            Vector3 delta = end - start;
            float t = delta.sqrMagnitude < 0.000001f ? 0f : Mathf.Clamp01(Vector3.Dot(point - start, delta) / delta.sqrMagnitude);
            return Vector3.Distance(point, start + delta * t);
        }

        private void OnDisable()
        {
            RestoreJabPose();
        }

        private void UpdateCamera()
        {
            if (previewCamera == null)
            {
                return;
            }
            Vector3 focus = animator.transform.position + Vector3.up * 0.96f;
            previewCamera.transform.position = focus + CameraOffset;
            previewCamera.transform.LookAt(focus);
        }
    }
}
