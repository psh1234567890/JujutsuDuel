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
                upper.rotation = Quaternion.Slerp(fromUpper, upper.rotation, weight);
                lower.rotation = Quaternion.Slerp(fromLower, lower.rotation, weight);
                end.rotation = Quaternion.Slerp(fromEnd, rotation, weight);
            }

            internal void Plant(Vector3 point, Vector3 hint)
            {
                Quaternion sole = end.rotation;
                GojoSpellHands.SolveArm(upper, lower, end, point, hint, .999f);
                end.rotation = sole;
            }
        }

        private readonly Transform actor, hips, chest;
        private readonly Limb leftArm, rightArm, leftLeg, rightLeg;
        private readonly GojoV10SpellHand leftHand, rightHand;

        internal SimpleDomainPose(Transform actor, Animator animator)
        {
            this.actor = actor;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            leftArm = new Limb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            rightArm = new Limb(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            leftLeg = new Limb(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            rightLeg = new Limb(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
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
                hips.position += (-up * .24f - forward * .07f) * weight;
                leftLeg.Plant(leftFoot - (side * .10f + forward * .08f) * weight, hips.position + forward - side * .35f);
                rightLeg.Plant(rightFoot + (side * .11f + forward * .21f) * weight, hips.position + forward + side * .4f);
            }
            chest.rotation = Quaternion.AngleAxis(20f * weight, side) * chest.rotation;

            Vector3 center = chest.position + up * .05f + forward * .29f;
            Quaternion leftWrist = leftHand?.WristRotation(up + forward * .30f, side - forward * .2f)
                ?? Quaternion.LookRotation(up + forward * .30f, side);
            Quaternion rightWrist = rightHand?.WristRotation(up + forward * .30f, -side - forward * .2f)
                ?? Quaternion.LookRotation(up + forward * .30f, -side);
            leftArm.Reach(center - side * .053f, chest.position - side * .36f - up * .3f, weight, leftWrist);
            rightArm.Reach(center + side * .053f, chest.position + side * .36f - up * .3f, weight, rightWrist);
            leftHand?.ApplyOpen(weight);
            rightHand?.ApplyOpen(weight);
        }
    }
}
