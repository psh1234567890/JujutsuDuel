using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // Author each segment in the palm's anatomical frame. The V10 FBX already
    // has different resting curls and local axes for every finger joint.
    internal sealed class GojoV10SpellHand
    {
        private const int JointsPerFinger = 3;
        private static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        private readonly Transform wrist;
        private readonly Transform[] joints = new Transform[15];
        private readonly Quaternion[] held = new Quaternion[15];
        private readonly Quaternion[] released;
        private readonly Quaternion[] open = new Quaternion[15];
        private readonly Quaternion[] fist = new Quaternion[15];
        private readonly Quaternion[] previous = new Quaternion[15];
        private readonly Quaternion palmBasis;
        private readonly float palmLength;
        private readonly Transform indexTip;
        private bool applied;

        private GojoV10SpellHand(Transform wrist, Transform[][] fingers, bool right)
        {
            this.wrist = wrist;
            indexTip = fingers[1][3];
            Vector3 along = fingers[2][0].position - wrist.position;
            palmLength = along.magnitude;
            along /= palmLength;
            Vector3 across = Vector3.ProjectOnPlane(fingers[1][0].position - fingers[4][0].position, along).normalized;
            Vector3 normal = Vector3.Cross(along, across);
            // The thumb sits forward of the knuckles on the right V10 hand.
            if (right && Vector3.Dot(normal, fingers[0][0].position - wrist.position) < 0f)
                normal = -normal;
            palmBasis = Quaternion.Inverse(wrist.rotation) * Quaternion.LookRotation(along, normal);
            for (int finger = 0; finger < fingers.Length; finger++)
                for (int joint = 0; joint < JointsPerFinger; joint++)
                    joints[finger * JointsPerFinger + joint] = fingers[finger][joint];

            if (right)
            {
                released = new Quaternion[joints.Length];
                SetFinger(fingers[0], 0, new Vector3(15, 26, 36), new Vector3(17, -6, -32), held);
                SetFinger(fingers[1], 1, new Vector3(1, 3, 5), new Vector3(0, -2, -2), held);
                SetFinger(fingers[2], 2, new Vector3(67, 163, 218), new Vector3(3, 4, 4), held);
                SetFinger(fingers[3], 3, new Vector3(68, 163, 221), new Vector3(-3, -3, -2), held);
                SetFinger(fingers[4], 4, new Vector3(65, 156, 208), new Vector3(-7, -5, -3), held);
                System.Array.Copy(held, released, held.Length);
                SetFinger(fingers[0], 0, new Vector3(20, 33, 48), new Vector3(18, -4, -28), released);
                SetFinger(fingers[1], 1, new Vector3(1, 3, 5), new Vector3(-2, -3, -3), released);
                SetFinger(fingers[2], 2, new Vector3(2, 5, 8), new Vector3(2, 3, 3), released);
            }
            else
            {
                SetFinger(fingers[0], 0, new Vector3(32, 49, 61), new Vector3(42, 31, 14), held);
                SetFinger(fingers[1], 1, new Vector3(23, 52, 73), new Vector3(18, 12, 5), held);
                SetFinger(fingers[2], 2, new Vector3(20, 47, 71), new Vector3(2, 0, 0), held);
                SetFinger(fingers[3], 3, new Vector3(24, 54, 76), new Vector3(-13, -10, -5), held);
                SetFinger(fingers[4], 4, new Vector3(28, 59, 79), new Vector3(-29, -24, -10), held);
            }
            SetFinger(fingers[0], 0, new Vector3(12, 24, 32), new Vector3(24, 18, 9), open);
            SetFinger(fingers[1], 1, new Vector3(5, 12, 18), new Vector3(9, 7, 5), open);
            SetFinger(fingers[2], 2, new Vector3(8, 16, 24), new Vector3(1, 1, 1), open);
            SetFinger(fingers[3], 3, new Vector3(11, 21, 32), new Vector3(-8, -7, -5), open);
            SetFinger(fingers[4], 4, new Vector3(15, 27, 40), new Vector3(-17, -13, -10), open);
            // Both hands fold toward the palm, with the thumb crossing over the fingers.
            if (Vector3.Dot(normal, fingers[0][0].position - wrist.position) < 0f) normal = -normal;
            SetFinger(fingers[0], 0, new Vector3(28, 54, 76), new Vector3(5, -32, -48), fist);
            for (int finger = 1; finger < fingers.Length; finger++)
                SetFinger(fingers[finger], finger, new Vector3(70, 154, 216), Vector3.zero, fist);

            void SetFinger(Transform[] chain, int finger, Vector3 flexion, Vector3 spread, Quaternion[] pose)
            {
                Quaternion parentRotation = wrist.rotation;
                for (int joint = 0; joint < JointsPerFinger; joint++)
                {
                    Quaternion rest = parentRotation * chain[joint].localRotation;
                    float curl = flexion[joint] * Mathf.Deg2Rad;
                    float side = spread[joint] * Mathf.Deg2Rad;
                    Vector3 direction = (along * Mathf.Cos(curl) + normal * Mathf.Sin(curl)) * Mathf.Cos(side)
                        + across * Mathf.Sin(side);
                    Quaternion posed = Quaternion.FromToRotation(rest * chain[joint + 1].localPosition, direction) * rest;
                    pose[finger * JointsPerFinger + joint] = Quaternion.Inverse(parentRotation) * posed;
                    parentRotation = posed;
                }
            }
        }

        internal static GojoV10SpellHand Bind(Transform wrist, bool right)
        {
            var fingers = new Transform[Digits.Length][];
            for (int finger = 0; finger < fingers.Length; finger++)
            {
                fingers[finger] = new Transform[JointsPerFinger + 1];
                string prefix = "mixamorig:" + (right ? "RightHand" : "LeftHand") + Digits[finger];
                Transform parent = wrist;
                for (int joint = 0; joint < fingers[finger].Length; joint++)
                {
                    parent = parent.Find(prefix + (joint + 1));
                    if (parent == null) return null;
                    fingers[finger][joint] = parent;
                }
            }
            return new GojoV10SpellHand(wrist, fingers, right);
        }

        internal void Apply(float weight, float release) => ApplyPose(held, weight, release);

        internal void ApplyOpen(float weight) => ApplyPose(open, weight);

        internal void ApplyFist(Vector3 forearm, float weight)
        {
            Vector3 palmAxis = wrist.rotation * palmBasis * Vector3.forward;
            Quaternion straighten = Quaternion.FromToRotation(palmAxis, forearm);
            wrist.rotation = Quaternion.Slerp(Quaternion.identity, straighten, weight) * wrist.rotation;
            ApplyPose(fist, weight);
        }

        private void ApplyPose(Quaternion[] pose, float weight, float release = 0f)
        {
            for (int i = 0; i < joints.Length; i++)
            {
                previous[i] = joints[i].localRotation;
                Quaternion target = release > 0f && released != null
                    ? Quaternion.Slerp(pose[i], released[i], release) : pose[i];
                joints[i].localRotation = Quaternion.Slerp(previous[i], target, weight);
            }
            applied = true;
        }

        internal void BeginFrame() => applied = false;

        internal void Restore()
        {
            if (!applied) return;
            for (int i = 0; i < joints.Length; i++) joints[i].localRotation = previous[i];
            applied = false;
        }

        internal Quaternion WristRotation(Vector3 fingers, Vector3 palm) =>
            Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(palmBasis);

        internal Vector3 PalmNormal => palmBasis * Vector3.up;

        internal Vector3 CupCenter(float radius)
        {
            Quaternion palm = wrist.rotation * palmBasis;
            return wrist.position + palm * new Vector3(0f, radius + palmLength * .47f, palmLength * 1.02f);
        }

        internal Vector3 IndexOrbCenter(float radius) =>
            indexTip.position + (indexTip.position - joints[5].position).normalized * (radius + .014f);
    }
}
