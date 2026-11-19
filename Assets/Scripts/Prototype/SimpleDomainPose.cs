using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [System.Serializable]
    internal sealed class SimpleDomainPoseSettings
    {
        [Tooltip("Pelvis height at full weight as a fraction of standing height.")]
        [Range(.25f, .75f)] public float hipsDropRatio = .47408f;
        [Range(-90f, 90f)] public float visualYaw = -45f;
        [Range(0f, 45f)] public float spineLeanAngle = 19f;
        [Range(-70f, 70f)] public float spineTwist = -25f;
        [Range(-.15f, .15f)] public float handForwardOffset;
        [Range(-.15f, .15f)] public float handHeightOffset;
        [Range(-30f, 30f)] public float headTuckAngle = 6f;
        [Range(-80f, 80f)] public float neckYaw = 57f;
        [Range(-40f, 40f)] public float neckTilt = -16f;
    }

    internal sealed class SimpleDomainPose
    {
        private const float SourceStandingHipHeight = .99f;
        private const float FootReach = .999f;

        // Source pose angles in Unity's actor-aligned frame. The editor uses
        // intrinsic XZY for the upper joints and X hinges for elbows and knees.
        private static readonly Quaternion LeftArm = Xzy(-76f, 100f, -35f);
        private static readonly Quaternion RightArm = Xzy(-43f, -20f, 9f);
        private static readonly Quaternion LeftElbow = Quaternion.AngleAxis(-110f, Vector3.right);
        private static readonly Quaternion RightElbow = Quaternion.AngleAxis(-117f, Vector3.right);
        private static readonly Quaternion LeftThigh = Xzy(-72f, 0f, 7f);
        private static readonly Quaternion RightThigh = Xzy(-57f, 9f, 41f);
        private static readonly Quaternion LeftKnee = Quaternion.AngleAxis(146f, Vector3.right);
        private static readonly Quaternion RightKnee = Quaternion.AngleAxis(132f, Vector3.right);

        private readonly struct LimbSample
        {
            internal readonly Quaternion Upper, Lower;
            internal readonly Vector3 Joint, End;

            internal LimbSample(Quaternion upper, Quaternion lower, Vector3 joint, Vector3 end)
            {
                Upper = upper;
                Lower = lower;
                Joint = joint;
                End = end;
            }
        }

        private readonly struct Limb
        {
            private readonly Transform upper, lower, end;
            private readonly Quaternion upperOffset, lowerOffset;
            private readonly float upperLength, lowerLength;
            internal Vector3 Position => end.position;

            internal Limb(Animator animator, Transform actor, HumanBodyBones upperBone, HumanBodyBones lowerBone,
                HumanBodyBones endBone)
            {
                upper = animator.GetBoneTransform(upperBone);
                lower = animator.GetBoneTransform(lowerBone);
                end = animator.GetBoneTransform(endBone);
                upperLength = Vector3.Distance(upper.position, lower.position);
                lowerLength = Vector3.Distance(lower.position, end.position);
                upperOffset = BindSegment(upper, lower, actor);
                lowerOffset = BindSegment(lower, end, actor);
            }

            internal LimbSample Sample(Quaternion frame, Quaternion swing, Quaternion bend)
            {
                Quaternion upperFrame = frame * swing;
                Quaternion lowerFrame = upperFrame * bend;
                Vector3 joint = upper.position + upperFrame * (Vector3.down * upperLength);
                return new LimbSample(SegmentRotation(upperFrame) * upperOffset,
                    SegmentRotation(lowerFrame) * lowerOffset, joint, joint + lowerFrame * (Vector3.down * lowerLength));
            }

            internal void Reach(LimbSample sample, Vector3 target, Quaternion wrist, float weight)
            {
                Quaternion upperFrom = upper.localRotation, lowerFrom = lower.localRotation;
                Quaternion handFrom = end.localRotation;
                upper.rotation = sample.Upper;
                lower.rotation = sample.Lower;
                GojoSpellHands.SolveArm(upper, lower, end, target, sample.Joint);
                end.rotation = wrist;
                upper.localRotation = Quaternion.Slerp(upperFrom, upper.localRotation, weight);
                lower.localRotation = Quaternion.Slerp(lowerFrom, lower.localRotation, weight);
                end.localRotation = Quaternion.Slerp(handFrom, end.localRotation, weight);
            }

            internal void Plant(LimbSample sample, Vector3 target, Vector3 startingJoint, Quaternion ankle, float weight)
            {
                Quaternion ankleFrom = end.rotation;
                upper.rotation = Quaternion.Slerp(upper.rotation, sample.Upper, weight);
                lower.rotation = Quaternion.Slerp(lower.rotation, sample.Lower, weight);
                GojoSpellHands.SolveArm(upper, lower, end, target,
                    Vector3.Lerp(startingJoint, sample.Joint, weight), FootReach);
                end.rotation = Quaternion.Slerp(ankleFrom, ankle, weight);
            }

            internal Vector3 JointPosition => lower.position;

            private static Quaternion BindSegment(Transform bone, Transform child, Transform actor)
            {
                Vector3 direction = (child.position - bone.position).normalized;
                Vector3 front = Mathf.Abs(Vector3.Dot(direction, actor.forward)) > .95f ? actor.up : actor.forward;
                return Quaternion.Inverse(Quaternion.LookRotation(direction, front)) * bone.rotation;
            }

            private static Quaternion SegmentRotation(Quaternion frame) =>
                Quaternion.LookRotation(frame * Vector3.down, frame * Vector3.forward);
        }

        private readonly struct Foot
        {
            private readonly Limb limb;
            private readonly Quaternion neutral;
            private readonly Quaternion direction;
            private readonly Vector3 sourceAnchor;
            private readonly float ankleHeight, heel, toe;
            internal Vector3 Position => limb.Position;
            internal Vector3 KneePosition => limb.JointPosition;

            internal Foot(Animator animator, Transform actor, bool left, float scale)
            {
                HumanBodyBones ankle = left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                limb = new Limb(animator, actor, left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg,
                    left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, ankle);
                Transform bone = animator.GetBoneTransform(ankle);
                neutral = Quaternion.Inverse(actor.rotation) * bone.rotation;
                direction = Quaternion.AngleAxis(left ? -20f : 46f, Vector3.up)
                    * Quaternion.AngleAxis(left ? 40f : 5f, Vector3.right);
                // Ankle XZ from the editor's evaluated pose with the root yaw removed.
                sourceAnchor = left ? new Vector3(-.13961f, 0f, .00442f) : new Vector3(.21347f, 0f, -.04927f);
                ankleHeight = Vector3.Dot(bone.position - actor.position, actor.up);
                Transform toes = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                toe = toes != null ? Mathf.Max(.10f * scale,
                    Vector3.Dot(toes.position - bone.position, actor.forward) + .045f * scale) : .19f * scale;
                heel = .075f * scale;
            }

            internal void Plant(Transform actor, Quaternion facing, Quaternion swing, Quaternion bend,
                Vector3 fromFoot, Vector3 fromKnee, float scale, float weight)
            {
                LimbSample sample = limb.Sample(facing, swing, bend);
                // The editor cancels the leg's rotation at each ankle, then
                // preserves yaw and pitch. Height supports the lowest sole edge.
                float sole = Mathf.Min((direction * new Vector3(0f, -ankleHeight, -heel)).y,
                    (direction * new Vector3(0f, -ankleHeight, toe)).y);
                Vector3 contact = actor.position + facing * (sourceAnchor * scale) - actor.up * sole;
                limb.Plant(sample, Vector3.Lerp(fromFoot, contact, weight), fromKnee,
                    facing * direction * neutral, weight);
            }
        }

        private readonly Transform actor, hips, spine, chest, neck, head;
        private readonly Quaternion hipsBasis, spineBasis, neckBasis, headBasis;
        private readonly Limb leftArm, rightArm;
        private readonly Foot leftFoot, rightFoot;
        private readonly GojoV10SpellHand leftHand, rightHand;
        private readonly SimpleDomainPoseSettings settings;
        private readonly float standingHeight, scale;

        internal SimpleDomainPose(Transform actor, Animator animator, SimpleDomainPoseSettings settings)
        {
            this.actor = actor;
            this.settings = settings;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? spine;
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            Quaternion basis = Quaternion.Inverse(actor.rotation);
            hipsBasis = basis * hips.rotation;
            spineBasis = basis * spine.rotation;
            neckBasis = neck != null ? basis * neck.rotation : Quaternion.identity;
            headBasis = basis * head.rotation;
            standingHeight = Vector3.Dot(hips.position - actor.position, actor.up);
            scale = standingHeight / SourceStandingHipHeight;

            leftArm = new Limb(animator, actor, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            rightArm = new Limb(animator, actor, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            leftFoot = new Foot(animator, actor, true, scale);
            rightFoot = new Foot(animator, actor, false, scale);
            leftHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.LeftHand), false);
            rightHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.RightHand), true);
        }

        internal void Apply(float weight)
        {
            if (weight <= .001f) return;

            Quaternion facing = actor.rotation * Quaternion.AngleAxis(settings.visualYaw, Vector3.up);
            if (!PlayerMotor.IsAboveSurface(actor.position))
                ApplyStance(facing, weight);

            Quaternion torso = facing * Xzy(settings.spineLeanAngle, settings.spineTwist, 0f);
            Quaternion gaze = torso * Xzy(settings.headTuckAngle, settings.neckYaw, settings.neckTilt);
            ApplyTorso(torso, weight);
            if (neck != null) neck.rotation = Quaternion.Slerp(neck.rotation, gaze * neckBasis, weight);
            head.rotation = Quaternion.Slerp(head.rotation, gaze * headBasis, weight);
            ApplyClasp(torso, weight);
        }

        private void ApplyStance(Quaternion facing, float weight)
        {
            Vector3 leftAnkle = leftFoot.Position, rightAnkle = rightFoot.Position;
            Vector3 leftKnee = leftFoot.KneePosition, rightKnee = rightFoot.KneePosition;
            hips.position = Vector3.Lerp(hips.position,
                actor.position + actor.up * (standingHeight * settings.hipsDropRatio), weight);
            hips.rotation = Quaternion.Slerp(hips.rotation, facing * hipsBasis, weight);
            leftFoot.Plant(actor, facing, LeftThigh, LeftKnee, leftAnkle, leftKnee, scale, weight);
            rightFoot.Plant(actor, facing, RightThigh, RightKnee, rightAnkle, rightKnee, scale, weight);
        }

        private void ApplyTorso(Quaternion frame, float weight)
        {
            Quaternion rotation = frame * spineBasis;
            Vector3 upper = chest.position - spine.position;
            if (upper.sqrMagnitude > .0001f)
            {
                // The proxy bends at the pelvis. Gojo's spine pivot sits higher,
                // so align the pelvis-to-chest line while retaining the source twist.
                Vector3 axis = frame * Vector3.up;
                Vector3 across = Vector3.ProjectOnPlane(spine.position - hips.position, axis);
                float along = Mathf.Sqrt(Mathf.Max(0f, upper.sqrMagnitude - across.sqrMagnitude));
                Vector3 rotated = rotation * Quaternion.Inverse(spine.rotation) * upper;
                rotation = Quaternion.FromToRotation(rotated, axis * along - across) * rotation;
            }
            spine.rotation = Quaternion.Slerp(spine.rotation, rotation, weight);
        }

        private void ApplyClasp(Quaternion torso, float weight)
        {
            LimbSample left = leftArm.Sample(torso, LeftArm, LeftElbow);
            LimbSample right = rightArm.Sample(torso, RightArm, RightElbow);
            Vector3 across = (right.End - left.End).normalized;
            Vector3 up = actor.up;
            Vector3 forward = Vector3.ProjectOnPlane(torso * Vector3.forward, up).normalized;
            Vector3 center = (left.End + right.End) * .5f;
            center += forward * settings.handForwardOffset + up * settings.handHeightOffset;
            center += forward * Mathf.Max(0f, .12f * scale - Vector3.Dot(center - chest.position, forward));
            center -= up * Mathf.Max(0f, .15f * scale - Vector3.Dot(head.position - center, up));

            // Use the authored elbow poles and close the proxy model's gap
            // between the hands so the actual fingers can form the seal.
            Vector3 leftFingers = across + up * .14f;
            Vector3 rightFingers = -across + up * .12f;
            Vector3 leftPalm = -forward - up * .18f;
            Vector3 rightPalm = -forward + up * .35f;
            Quaternion leftWrist = leftHand?.WristRotation(leftFingers, leftPalm) ?? Quaternion.LookRotation(leftFingers, leftPalm);
            Quaternion rightWrist = rightHand?.WristRotation(rightFingers, rightPalm) ?? Quaternion.LookRotation(rightFingers, rightPalm);
            leftArm.Reach(left, center + (-across * .081f + forward * .024f) * scale, leftWrist, weight);
            rightArm.Reach(right, center + across * (.078f * scale), rightWrist, weight);
            leftHand?.ApplySeal(weight);
            rightHand?.ApplySeal(weight);
        }

        private static Quaternion Xzy(float x, float y, float z) => Quaternion.AngleAxis(x, Vector3.right)
            * Quaternion.AngleAxis(z, Vector3.forward) * Quaternion.AngleAxis(y, Vector3.up);
    }
}
