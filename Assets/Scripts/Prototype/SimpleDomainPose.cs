using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public sealed class SimpleDomainPose
    {
        private const float SourceStandingHipHeight = .99f;
        private const float FootReach = .999f;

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

            internal void Follow(LimbSample sample, float weight)
            {
                Quaternion upperFrom = upper.localRotation, lowerFrom = lower.localRotation;
                upper.rotation = sample.Upper;
                lower.rotation = sample.Lower;
                upper.localRotation = Quaternion.Slerp(upperFrom, upper.localRotation, weight);
                lower.localRotation = Quaternion.Slerp(lowerFrom, lower.localRotation, weight);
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

        private readonly struct ReferenceLeg
        {
            internal readonly Quaternion Swing, Bend, Ankle;
            internal readonly Vector3 Anchor;
            internal readonly float Bottom;

            internal ReferenceLeg(SimpleDomainPoseSettings.LimbAngles hip, float bend,
                SimpleDomainPoseSettings.AnkleAngles foot, bool levelFeet, int side)
            {
                Swing = SwingRotation(hip, side);
                Bend = Quaternion.AngleAxis(bend, Vector3.right);
                Quaternion shin = Swing * Bend;
                Anchor = new Vector3(-side * .15f, -.02f, 0f) +
                    Swing * (Vector3.down * .45f) + shin * (Vector3.down * .44f);
                Quaternion aim = Quaternion.AngleAxis(-side * foot.yaw, Vector3.up)
                    * Quaternion.AngleAxis(-foot.pitch, Vector3.right);
                Ankle = levelFeet ? aim : shin * aim;
                Bottom = Anchor.y + SoleBottom(Ankle, .08f, .07f, .19f, .06f);
            }
        }

        private readonly struct Foot
        {
            private readonly Limb limb;
            private readonly Quaternion neutral;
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
                ankleHeight = Vector3.Dot(bone.position - actor.position, actor.up);
                Transform toes = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                toe = toes != null ? Mathf.Max(.10f * scale,
                    Vector3.Dot(toes.position - bone.position, actor.forward) + .045f * scale) : .19f * scale;
                heel = .075f * scale;
            }

            internal void Plant(Transform actor, Quaternion facing, ReferenceLeg target,
                Vector3 fromFoot, Vector3 fromKnee, float scale, float weight)
            {
                LimbSample sample = limb.Sample(facing, target.Swing, target.Bend);
                float sole = SoleBottom(target.Ankle, ankleHeight, heel, toe, .06f * scale);
                Vector3 contact = actor.position +
                    facing * (Vector3.ProjectOnPlane(target.Anchor, Vector3.up) * scale) - actor.up * sole;
                limb.Plant(sample, Vector3.Lerp(fromFoot, contact, weight), fromKnee,
                    facing * target.Ankle * neutral, weight);
            }
        }

        private readonly Transform actor, hips, spine, chest, neck, head;
        private readonly Quaternion hipsBasis, spineBasis, neckBasis, headBasis;
        private readonly Limb leftArm, rightArm;
        private readonly Foot leftFoot, rightFoot;
        private readonly GojoV10SpellHand leftHand, rightHand;
        private readonly SimpleDomainPoseSettings settings;
        private readonly float scale;

        public SimpleDomainPose(Transform actor, Animator animator, SimpleDomainPoseSettings settings)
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
            scale = Vector3.Dot(hips.position - actor.position, actor.up) / SourceStandingHipHeight;

            leftArm = new Limb(animator, actor, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            rightArm = new Limb(animator, actor, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            leftFoot = new Foot(animator, actor, true, scale);
            rightFoot = new Foot(animator, actor, false, scale);
            leftHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.LeftHand), false);
            rightHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.RightHand), true);
        }

        public void Apply(float weight)
        {
            if (weight <= .001f) return;

            Quaternion facing = actor.rotation * Quaternion.AngleAxis(-settings.root.yaw, Vector3.up);
            if (!PlayerMotor.IsAboveSurface(actor.position))
                ApplyStance(facing, weight);

            Quaternion torso = facing * Xzy(settings.spine.lean, -settings.spine.twist, settings.spine.side);
            Quaternion gaze = torso * Xzy(settings.head.pitch, -settings.head.yaw, settings.head.side);
            ApplyTorso(torso, weight);
            if (neck != null) neck.rotation = Quaternion.Slerp(neck.rotation, gaze * neckBasis, weight);
            head.rotation = Quaternion.Slerp(head.rotation, gaze * headBasis, weight);
            ApplyArms(torso, weight);
        }

#if UNITY_EDITOR
        public static void ApplyPreviewIdle(Animator animator, AnimationClip idle)
        {
            var fingers = GojoV10FingerMotion.Bind(animator.transform, idle);
            fingers?.Add(idle, 0f, 1f);
            fingers?.Apply();
            MixamoRigMotion.Bind(animator.transform, idle)?.Apply(idle, 0f, 1f);
        }
#endif

        private void ApplyStance(Quaternion facing, float weight)
        {
            var left = new ReferenceLeg(settings.hipL, settings.kneeL.bend, settings.ankleL, settings.levelFeet, 1);
            var right = new ReferenceLeg(settings.hipR, settings.kneeR.bend, settings.ankleR, settings.levelFeet, -1);
            Vector3 leftAnkle = leftFoot.Position, rightAnkle = rightFoot.Position;
            Vector3 leftKnee = leftFoot.KneePosition, rightKnee = rightFoot.KneePosition;
            float height = Mathf.Max(.05f, -Mathf.Min(left.Bottom, right.Bottom) * scale + settings.hipsHeightOffset);
            hips.position = Vector3.Lerp(hips.position, actor.position + actor.up * height, weight);
            hips.rotation = Quaternion.Slerp(hips.rotation, facing * hipsBasis, weight);
            leftFoot.Plant(actor, facing, left, leftAnkle, leftKnee, scale, weight);
            rightFoot.Plant(actor, facing, right, rightAnkle, rightKnee, scale, weight);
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

        private void ApplyArms(Quaternion torso, float weight)
        {
            LimbSample left = leftArm.Sample(torso, SwingRotation(settings.armL, 1),
                Quaternion.AngleAxis(-settings.elbowL.bend, Vector3.right));
            LimbSample right = rightArm.Sample(torso, SwingRotation(settings.armR, -1),
                Quaternion.AngleAxis(-settings.elbowR.bend, Vector3.right));
            if (!settings.claspHands)
            {
                leftArm.Follow(left, weight);
                rightArm.Follow(right, weight);
                return;
            }

            Vector3 difference = right.End - left.End;
            Vector3 across = difference.sqrMagnitude > .0001f ? difference.normalized : torso * Vector3.right;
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
            float halfGap = settings.wristGap * .5f;
            leftArm.Reach(left, center + (-across * (halfGap + .0015f) + forward * .024f) * scale, leftWrist, weight);
            rightArm.Reach(right, center + across * ((halfGap - .0015f) * scale), rightWrist, weight);
            leftHand?.ApplySeal(weight);
            rightHand?.ApplySeal(weight);
        }

        private static float SoleBottom(Quaternion ankle, float height, float heel, float toe, float halfWidth)
        {
            Vector3 downInShoe = Quaternion.Inverse(ankle) * Vector3.up;
            return -downInShoe.y * height - Mathf.Abs(downInShoe.x) * halfWidth
                + Mathf.Min(-heel * downInShoe.z, toe * downInShoe.z);
        }

        private static Quaternion SwingRotation(SimpleDomainPoseSettings.LimbAngles angles, int side) =>
            Xzy(-angles.flex, -side * angles.twist, -side * angles.abd);

        private static Quaternion Xzy(float x, float y, float z) => Quaternion.AngleAxis(x, Vector3.right)
            * Quaternion.AngleAxis(z, Vector3.forward) * Quaternion.AngleAxis(y, Vector3.up);
    }
}
