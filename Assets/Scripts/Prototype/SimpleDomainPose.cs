using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [System.Serializable]
    internal sealed class SimpleDomainPoseSettings
    {
        [Tooltip("Pelvis height at full weight as a fraction of standing height.")]
        [Range(.25f, .75f)] public float hipsDropRatio = .375f;
        [Range(0f, 45f)] public float spineLeanAngle = 25f;
        [Range(.10f, .28f)] public float handForwardOffset = .18f;
        [Range(-.20f, .05f)] public float handHeightOffset = -.04f;
        [Range(0f, 30f)] public float headTuckAngle = 9f;
    }

    internal sealed class SimpleDomainPose
    {
        private readonly struct Limb
        {
            private const float ArmReachLimit = .94f;
            private readonly Transform upper, lower, end;
            internal Vector3 Position => end.position;

            internal Limb(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end)
            {
                this.upper = animator.GetBoneTransform(upper);
                this.lower = animator.GetBoneTransform(lower);
                this.end = animator.GetBoneTransform(end);
            }

            internal void Reach(Vector3 point, Vector3 hint, Vector3 up, float weight, Quaternion rotation)
            {
                Quaternion fromUpper = upper.rotation, fromLower = lower.rotation;
                Quaternion fromEnd = end.rotation;
                GojoSpellHands.SolveArm(upper, lower, end, point, LevelElbowHint(point, hint, up), ArmReachLimit);
                Quaternion solvedLower = lower.rotation;
                upper.rotation = Quaternion.Slerp(fromUpper, upper.rotation, weight);
                lower.rotation = Quaternion.Slerp(fromLower, solvedLower, weight);
                end.rotation = Quaternion.Slerp(fromEnd, rotation, weight);
            }

            private Vector3 LevelElbowHint(Vector3 wrist, Vector3 hint, Vector3 up)
            {
                Vector3 shoulder = upper.position;
                Vector3 aim = wrist - shoulder;
                Vector3 axis = aim.normalized;
                Vector3 planeUp = Vector3.ProjectOnPlane(up, axis);
                if (aim.sqrMagnitude < .0001f || planeUp.sqrMagnitude < .0001f) return hint;

                float upperLength = Vector3.Distance(shoulder, lower.position);
                float forearmLength = Vector3.Distance(lower.position, end.position);
                if (upperLength < .001f || forearmLength < .001f) return hint;
                float distance = Mathf.Clamp(aim.magnitude, Mathf.Abs(upperLength - forearmLength) + .001f,
                    (upperLength + forearmLength) * ArmReachLimit);
                float along = (upperLength * upperLength - forearmLength * forearmLength + distance * distance) / (2f * distance);
                float radius = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
                if (radius < .001f) return hint;

                Vector3 center = shoulder + axis * along;
                float wristHeight = Vector3.Dot(shoulder + axis * distance, up);
                float height = Mathf.Min(wristHeight, Vector3.Dot(shoulder, up) - .035f);
                float rise = Mathf.Clamp((height - Vector3.Dot(center, up)) / (radius * planeUp.magnitude), -.98f, .98f);
                Vector3 side = Vector3.Cross(planeUp.normalized, axis);
                if (Vector3.Dot(hint - center, side) < 0f) side = -side;
                return center + radius * (planeUp.normalized * rise + side * Mathf.Sqrt(1f - rise * rise));
            }

            internal void Plant(Transform actor, Vector3 point, Vector3 hint, Quaternion restingRotation,
                Vector3 restingToes, float weight)
            {
                Quaternion from = end.rotation;
                GojoSpellHands.SolveArm(upper, lower, end, point, hint, .999f);
                Vector3 kneeDirection = Vector3.ProjectOnPlane(lower.position - end.position, actor.up);
                Vector3 toesDirection = actor.TransformDirection(restingToes);
                Quaternion rotation = actor.rotation * restingRotation;
                if (kneeDirection.sqrMagnitude > .001f)
                    rotation = Quaternion.FromToRotation(toesDirection, kneeDirection) * rotation;
                end.rotation = Quaternion.Slerp(from, rotation, weight);
            }
        }

        private readonly struct Foot
        {
            private readonly Limb leg;
            private readonly Quaternion restingRotation;
            private readonly Vector3 restingToes;
            internal Vector3 Position => leg.Position;

            internal Foot(Transform actor, Animator animator, HumanBodyBones thigh, HumanBodyBones shin,
                HumanBodyBones ankle, HumanBodyBones toes)
            {
                leg = new Limb(animator, thigh, shin, ankle);
                Transform foot = animator.GetBoneTransform(ankle);
                Transform toe = animator.GetBoneTransform(toes);
                restingRotation = Quaternion.Inverse(actor.rotation) * foot.rotation;
                restingToes = toe == null ? Vector3.forward
                    : Vector3.ProjectOnPlane(actor.InverseTransformDirection(toe.position - foot.position), Vector3.up);
                if (restingToes.sqrMagnitude < .0001f) restingToes = Vector3.forward;
            }

            internal void Plant(Transform actor, Vector3 point, Vector3 hint, float weight) =>
                leg.Plant(actor, point, hint, restingRotation, restingToes, weight);
        }

        private readonly Transform actor, hips, spine, chest, neck, head, leftEye, rightEye;
        private readonly Vector3 headForward, leftEyeForward, rightEyeForward;
        private readonly Limb leftArm, rightArm;
        private readonly Foot leftFoot, rightFoot;
        private readonly GojoV10SpellHand leftHand, rightHand;
        private readonly SimpleDomainPoseSettings settings;
        private readonly float footHeight, standingHipHeight;

        internal SimpleDomainPose(Transform actor, Animator animator, SimpleDomainPoseSettings settings)
        {
            this.actor = actor;
            this.settings = settings;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? spine;
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            leftEye = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            rightEye = animator.GetBoneTransform(HumanBodyBones.RightEye);
            headForward = head.InverseTransformDirection(actor.forward);
            leftEyeForward = leftEye != null ? leftEye.InverseTransformDirection(actor.forward) : Vector3.zero;
            rightEyeForward = rightEye != null ? rightEye.InverseTransformDirection(actor.forward) : Vector3.zero;

            leftArm = new Limb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            rightArm = new Limb(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            leftFoot = new Foot(actor, animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg,
                HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            rightFoot = new Foot(actor, animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
                HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
            footHeight = Mathf.Min(Vector3.Dot(leftFoot.Position - actor.position, actor.up),
                Vector3.Dot(rightFoot.Position - actor.position, actor.up));
            standingHipHeight = Vector3.Dot(hips.position - actor.position, actor.up);
            leftHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.LeftHand), false);
            rightHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.RightHand), true);
        }

        internal void Apply(float weight)
        {
            if (weight <= .001f) return;

            Vector3 forward = actor.forward, up = actor.up, side = actor.right;
            if (!PlayerMotor.IsAboveSurface(actor.position))
            {
                Vector3 stance = actor.position + up * footHeight;
                Vector3 leftContact = Vector3.Lerp(leftFoot.Position, stance - side * .19f + forward * .14f, weight);
                Vector3 rightContact = Vector3.Lerp(rightFoot.Position, stance + side * .19f - forward * .14f, weight);
                float currentHeight = Vector3.Dot(hips.position - actor.position, up);
                float crouchedHeight = standingHipHeight * settings.hipsDropRatio;
                hips.position += (up * (crouchedHeight - currentHeight) - forward * .10f) * weight;

                Vector3 knee = hips.position + forward * .43f + up * .03f;
                leftFoot.Plant(actor, leftContact, knee - side * .43f, weight);
                rightFoot.Plant(actor, rightContact, knee + side * .43f, weight);
            }

            LeanTorso(Quaternion.AngleAxis(settings.spineLeanAngle, side) * up, weight);
            ApplyHead(weight, forward, up, side);

            Vector3 center = chest.position + forward * settings.handForwardOffset + up * settings.handHeightOffset;
            float headClearance = Vector3.Dot(head.position - center, up);
            center -= up * Mathf.Max(0f, .16f - headClearance);
            Vector3 leftFingers = side + up * .14f;
            Vector3 rightFingers = -side + up * .12f;
            Vector3 leftPalm = -forward - up * .18f;
            Vector3 rightPalm = -forward + up * .35f;
            Quaternion leftWrist = leftHand?.WristRotation(leftFingers, leftPalm) ?? Quaternion.LookRotation(leftFingers, leftPalm);
            Quaternion rightWrist = rightHand?.WristRotation(rightFingers, rightPalm) ?? Quaternion.LookRotation(rightFingers, rightPalm);

            leftArm.Reach(center - side * .081f + forward * .024f, center - side * .40f, up, weight, leftWrist);
            rightArm.Reach(center + side * .078f, center + side * .40f, up, weight, rightWrist);
            leftHand?.ApplySeal(weight);
            rightHand?.ApplySeal(weight);
        }

        private void LeanTorso(Vector3 direction, float weight)
        {
            Vector3 lowerSpine = spine.position - hips.position;
            Vector3 upperSpine = chest.position - spine.position;
            if (upperSpine.sqrMagnitude < .0001f)
            {
                Turn(spine, lowerSpine, direction, weight);
                return;
            }

            // The chest follows a sphere around the spine pivot. Find the point
            // on that sphere that puts it on the requested line from the pelvis.
            Vector3 across = Vector3.ProjectOnPlane(lowerSpine, direction);
            float along = Mathf.Sqrt(Mathf.Max(0f, upperSpine.sqrMagnitude - across.sqrMagnitude));
            Turn(spine, upperSpine, direction * along - across, weight);
        }

        private void ApplyHead(float weight, Vector3 forward, Vector3 up, Vector3 side)
        {
            Vector3 gaze = forward + up * .06f;
            if (Camera.main is Camera view)
            {
                Vector3 toView = (view.transform.position - head.position).normalized;
                if (Vector3.Dot(toView, forward) > .7f)
                    gaze = Vector3.RotateTowards(forward, toView, 20f * Mathf.Deg2Rad, 0f);
            }

            Vector3 levelGaze = Vector3.ProjectOnPlane(gaze, up).normalized;
            Vector3 tucked = Quaternion.AngleAxis(settings.headTuckAngle, side) * levelGaze;
            if (neck != null)
                Turn(neck, head.TransformDirection(headForward), tucked, weight * .4f);
            Turn(head, head.TransformDirection(headForward), tucked, weight);
            if (leftEye != null) Turn(leftEye, leftEye.TransformDirection(leftEyeForward), gaze, weight);
            if (rightEye != null) Turn(rightEye, rightEye.TransformDirection(rightEyeForward), gaze, weight);
        }

        private static void Turn(Transform joint, Vector3 from, Vector3 direction, float weight)
        {
            Quaternion correction = Quaternion.FromToRotation(from, direction);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, correction, weight) * joint.rotation;
        }
    }
}
