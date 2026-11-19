using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal sealed class SimpleDomainPose
    {
        private readonly struct Limb
        {
            private readonly Transform upper, lower, end;
            internal Vector3 Position => end.position;

            internal Limb(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end)
            {
                this.upper = animator.GetBoneTransform(upper);
                this.lower = animator.GetBoneTransform(lower);
                this.end = animator.GetBoneTransform(end);
            }

            internal void Reach(Vector3 point, Vector3 hint, float weight, Quaternion rotation)
            {
                Quaternion fromUpper = upper.rotation, fromLower = lower.rotation;
                Quaternion fromEnd = end.rotation;
                GojoSpellHands.SolveArm(upper, lower, end, point, hint);
                Quaternion solvedLower = lower.rotation;
                upper.rotation = Quaternion.Slerp(fromUpper, upper.rotation, weight);
                lower.rotation = Quaternion.Slerp(fromLower, solvedLower, weight);
                end.rotation = Quaternion.Slerp(fromEnd, rotation, weight);
            }

            internal void Plant(Vector3 point, Vector3 hint)
            {
                Quaternion sole = end.rotation;
                GojoSpellHands.SolveArm(upper, lower, end, point, hint, .999f);
                end.rotation = sole;
            }
        }

        private readonly Transform actor, hips, spine, chest;
        private readonly Limb leftArm, rightArm, leftLeg, rightLeg;
        private readonly GojoV10SpellHand leftHand, rightHand;
        private readonly float footHeight;

        internal SimpleDomainPose(Transform actor, Animator animator)
        {
            this.actor = actor;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? spine;
            leftArm = new Limb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            rightArm = new Limb(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            leftLeg = new Limb(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            rightLeg = new Limb(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            footHeight = Mathf.Min(Vector3.Dot(leftLeg.Position - actor.position, actor.up),
                Vector3.Dot(rightLeg.Position - actor.position, actor.up));
            leftHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.LeftHand), false);
            rightHand = GojoV10SpellHand.Bind(animator.GetBoneTransform(HumanBodyBones.RightHand), true);
        }

        internal void Apply(float weight)
        {
            if (weight <= .001f) return;
            Vector3 forward = actor.forward, up = actor.up, side = actor.right;
            if (!PlayerMotor.IsAboveSurface(actor.position))
            {
                Vector3 leftFoot = leftLeg.Position, rightFoot = rightLeg.Position;
                Vector3 standing = actor.position + up * footHeight;
                hips.position -= up * (.14f * weight);
                leftLeg.Plant(Vector3.Lerp(leftFoot, standing - side * .19f + forward * .14f, weight),
                    hips.position + forward - side * .29f);
                rightLeg.Plant(Vector3.Lerp(rightFoot, standing + side * .19f - forward * .14f, weight),
                    hips.position + forward + side * .29f);
            }
            Quaternion upright = Quaternion.FromToRotation(chest.position - hips.position, up);
            spine.rotation = Quaternion.Slerp(Quaternion.identity, upright, weight) * spine.rotation;

            Vector3 center = chest.position + forward * .30f - up * .03f;
            Vector3 fingers = up + forward * .12f;
            Quaternion leftWrist = leftHand?.WristRotation(fingers, side) ?? Quaternion.LookRotation(fingers, side);
            Quaternion rightWrist = rightHand?.WristRotation(fingers, -side) ?? Quaternion.LookRotation(fingers, -side);
            leftArm.Reach(center - side * .043f, chest.position - side * .36f - up * .29f, weight, leftWrist);
            rightArm.Reach(center + side * .043f, chest.position + side * .36f - up * .29f, weight, rightWrist);
            leftHand?.ApplySeal(weight);
            rightHand?.ApplySeal(weight);
        }
    }
}
