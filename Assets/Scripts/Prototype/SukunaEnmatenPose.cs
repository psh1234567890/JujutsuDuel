using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // The two raised fingers meet above the folded fingers in front of the face.
    internal sealed class SukunaEnmatenPose
    {
        private const float StraightenUntil = .20f;
        private const float SealFormedAt = .52f;
        private readonly Transform actor, hips, head, leftFoot, rightFoot;
        private readonly (Transform Joint, Transform Child, Vector3 Direction)[] uprightBones;
        private readonly Hand left, right;
        private readonly Quaternion headBasis;
        private readonly SkinnedMeshRenderer skin;
        private readonly int handBackShape;
        private float upright, formation;
        private float handBackWeight;

        private SukunaEnmatenPose(Transform actor, Animator animator)
        {
            this.actor = actor;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            Transform leftThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform rightThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform leftShin = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform rightShin = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            uprightBones = new (Transform, Transform, Vector3)[]
            {
                (hips, spine, Vector3.up),
                (spine, chest, Vector3.up),
                (chest, neck, Vector3.up),
                (neck, head, Vector3.up),
                (leftThigh, leftShin, new Vector3(-.12f, -1f, .03f)),
                (leftShin, leftFoot, new Vector3(-.12f, -1f, -.03f)),
                (rightThigh, rightShin, new Vector3(.12f, -1f, .03f)),
                (rightShin, rightFoot, new Vector3(.12f, -1f, -.03f)),
                (leftFoot, animator.GetBoneTransform(HumanBodyBones.LeftToes), new Vector3(-.14f, -.32f, 1f)),
                (rightFoot, animator.GetBoneTransform(HumanBodyBones.RightToes), new Vector3(.14f, -.32f, 1f))
            };
            headBasis = Quaternion.Inverse(head.rotation) * actor.rotation;
            left = new Hand(actor, animator, false);
            right = new Hand(actor, animator, true);
            skin = animator.GetComponentInChildren<SkinnedMeshRenderer>();
            handBackShape = skin != null && skin.sharedMesh != null
                ? skin.sharedMesh.GetBlendShapeIndex("EnmatenHandBack") : -1;
        }

        internal static SukunaEnmatenPose Bind(Transform actor, Animator animator) =>
            animator.transform.Find("Armature/mixamorig:Hips") != null ? new SukunaEnmatenPose(actor, animator) : null;

        internal void Apply(float progress, float weight)
        {
            if (progress >= 0f)
            {
                upright = Mathf.SmoothStep(0f, 1f, progress / StraightenUntil);
                formation = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StraightenUntil, SealFormedAt, progress));
            }
            if (upright * weight > 0f) ApplyUprightStance(upright * weight);
            float strength = weight * formation;
            ApplyHandBack(strength * 100f);
            if (strength <= 0f) return;

            Vector3 face = actor.InverseTransformPoint(head.position);
            // The raised fingertips sit near the chin, with the hands below the eyes.
            Vector3 apex = actor.TransformPoint(new Vector3(face.x, face.y - .027f, face.z + .25f));
            left.Apply(actor, apex, strength);
            right.Apply(actor, apex, strength);
        }

        private void ApplyUprightStance(float weight)
        {
            // Keep the lower ankle at its original height as the knees extend.
            float footHeight = Mathf.Min(leftFoot.position.y, rightFoot.position.y);
            foreach (var (joint, child, direction) in uprightBones)
                GojoTwoHitMotion.AimBoneInWorld(joint, child, actor.TransformDirection(direction), weight);
            hips.position += Vector3.up * (footHeight - Mathf.Min(leftFoot.position.y, rightFoot.position.y));
            head.rotation = Quaternion.Slerp(head.rotation, actor.rotation * Quaternion.Inverse(headBasis), weight);
        }

        internal void Clear() => ApplyHandBack(0f);

        private void ApplyHandBack(float weight)
        {
            // The corrective follows the seal's formation and release.
            if (handBackShape < 0 || skin == null || handBackWeight == weight) return;
            skin.SetBlendShapeWeight(handBackShape, weight);
            handBackWeight = weight;
        }

        private sealed class Hand
        {
            private const int JointCount = 3;
            // Angles are measured from the long axis of the palm. On the
            // folded fingers most of the bend is at the middle knuckle.
            private static readonly Vector3[] Flexion =
            {
                new(38f, 66f, 112f), // Thumb closes the base of the seal
                new(40f, 141f, 191f),
                new(1f, 4f, 11f),
                new(3f, 9f, 16f),
                new(45f, 119f, 195f)
            };
            private static readonly Vector3[] Spread =
            {
                new(10f, 8f, 4f), new(5f, 4f, 3f), new(0f, 0f, 0f),
                new(8f, 9f, 9f), new(11f, 16f, 19f)
            };

            private readonly Transform upper, forearm, wrist;
            private readonly Transform[] joints = new Transform[15];
            private readonly Quaternion[] pose = new Quaternion[15];
            private readonly Quaternion palmBasis;
            private readonly Vector3 middleTip;
            private readonly Vector3 shoulderCapAxis, forearmPalmAxis;
            private readonly float side;

            internal Hand(Transform actor, Animator animator, bool right)
            {
                side = right ? 1f : -1f;
                upper = animator.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                forearm = animator.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                wrist = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                Vector3 upperArm = forearm.position - upper.position;
                shoulderCapAxis = upper.InverseTransformDirection(Vector3.ProjectOnPlane(actor.up, upperArm).normalized);
                HumanBodyBones first = right ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal;
                for (int index = 0; index < joints.Length; index++)
                    joints[index] = animator.GetBoneTransform((HumanBodyBones)((int)first + index));

                Vector3 along = (joints[6].position - wrist.position).normalized;
                Vector3 across = Vector3.ProjectOnPlane(joints[3].position - joints[12].position, along).normalized;
                Vector3 palm = -side * Vector3.Cross(along, across);
                palmBasis = Quaternion.Inverse(wrist.rotation) * Quaternion.LookRotation(along, palm);
                forearmPalmAxis = forearm.InverseTransformDirection(palm);

                for (int finger = 0; finger < Flexion.Length; finger++)
                {
                    int index = finger * JointCount;
                    Quaternion parentRotation = wrist.rotation;
                    Vector3 tip = joints[index].position;
                    for (int joint = 0; joint < JointCount; joint++)
                    {
                        var bone = joints[index + joint];
                        // V22 ends at the distal joints. Use the preceding segment's axis for the last phalanx.
                        Vector3 axis = joint < 2 ? joints[index + joint + 1].localPosition
                            : bone.InverseTransformDirection((bone.position - bone.parent.position).normalized);
                        Quaternion rest = parentRotation * bone.localRotation;
                        float flex = Flexion[finger][joint] * Mathf.Deg2Rad;
                        float spread = Spread[finger][joint] * Mathf.Deg2Rad;
                        Vector3 direction = (along * Mathf.Cos(flex) + palm * Mathf.Sin(flex)) * Mathf.Cos(spread)
                            + across * Mathf.Sin(spread);
                        Quaternion posed = Quaternion.FromToRotation(rest * axis, direction) * rest;
                        pose[index + joint] = Quaternion.Inverse(parentRotation) * posed;
                        parentRotation = posed;
                        float length = joint < 2 ? Vector3.Distance(bone.position, joints[index + joint + 1].position)
                            : Vector3.Distance(bone.position, bone.parent.position) * .78f;
                        tip += direction * length;
                    }
                    if (finger == 2) middleTip = wrist.InverseTransformPoint(tip);
                }
            }

            internal void Apply(Transform actor, Vector3 apex, float weight)
            {
                Quaternion upperRaw = upper.localRotation, forearmRaw = forearm.localRotation;
                Quaternion wristRaw = wrist.localRotation;
                Vector3 raised = actor.up - actor.right * (side * .41f) + actor.forward * .16f;
                Vector3 inward = -actor.right * side - actor.forward * .13f;
                Quaternion wristPose = Quaternion.LookRotation(raised, inward) * Quaternion.Inverse(palmBasis);
                Vector3 wristTarget = apex + actor.right * (side * .004f)
                    - wristPose * Vector3.Scale(middleTip, wrist.lossyScale);
                Vector3 elbowHint = upper.position + actor.right * (side * .27f) - actor.up * .32f - actor.forward * .035f;
                GojoSpellHands.SolveArm(upper, forearm, wrist, wristTarget, elbowHint);
                // Aim the deltoid cap consistently on both sides. The elbow solver
                // sets the arm direction and otherwise inherits twist from the idle pose.
                Vector3 axis = (forearm.position - upper.position).normalized;
                Vector3 cap = upper.TransformDirection(shoulderCapAxis);
                Vector3 targetCap = Vector3.ProjectOnPlane(actor.up + actor.right * (side * .3f), axis);
                float twist = Vector3.SignedAngle(cap, targetCap, axis);
                Quaternion forearmWorld = forearm.rotation;
                upper.rotation = Quaternion.AngleAxis(twist, axis) * upper.rotation;
                forearm.rotation = forearmWorld;
                // Let the forearm turn with the palm so twist is shared across
                // the forearm and wrist instead of pinching the back of the hand.
                Vector3 forearmAxis = (wrist.position - forearm.position).normalized;
                Vector3 openPalm = wristPose * (palmBasis * Vector3.up);
                float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(forearm.TransformDirection(forearmPalmAxis), forearmAxis),
                    Vector3.ProjectOnPlane(openPalm, forearmAxis), forearmAxis);
                forearm.rotation = Quaternion.AngleAxis(roll * .54f, forearmAxis) * forearm.rotation;
                wrist.rotation = wristPose;
                upper.localRotation = Quaternion.Slerp(upperRaw, upper.localRotation, weight);
                forearm.localRotation = Quaternion.Slerp(forearmRaw, forearm.localRotation, weight);
                wrist.localRotation = Quaternion.Slerp(wristRaw, wrist.localRotation, weight);
                for (int index = 0; index < joints.Length; index++)
                    joints[index].localRotation = Quaternion.Slerp(joints[index].localRotation, pose[index], weight);
            }
        }
    }
}
