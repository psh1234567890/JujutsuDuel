using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    /// <summary>Small bounded secondary motion; not collision-aware cloth simulation.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class MahoragaHeadTailMotion : MonoBehaviour
    {
        public Transform head;
        public Transform[] tail = new Transform[6];
        public Quaternion[] animationRestRotations = new Quaternion[0];
        public Vector3[] basePoseEuler = new Vector3[6];
        public bool overrideRootPosition;
        public Vector3 rootLocalPosition;
        [Range(0f, 2f)] public float swayStrength = 1f;
        private Quaternion[] rest;
        private float[] x, z, vx, vz;
        private Quaternion previousHead;
        public float MaxAppliedAngle { get; private set; }

        private void OnEnable()
        {
            rest = null;
            MaxAppliedAngle = 0;
        }

        private void LateUpdate()
        {
            if (head == null || tail == null || tail.Length != 6) return;
            if (rest == null)
            {
                foreach (var bone in tail) if (bone == null) return;
                rest = new Quaternion[tail.Length];
                x = new float[tail.Length]; z = new float[tail.Length];
                vx = new float[tail.Length]; vz = new float[tail.Length];
                for (int i = 0; i < tail.Length; i++)
                    rest[i] = animationRestRotations != null && animationRestRotations.Length == tail.Length
                        ? animationRestRotations[i] : tail[i].localRotation;
                previousHead = head.rotation;
            }
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.05f);
            Quaternion delta = Quaternion.Inverse(previousHead) * head.rotation;
            delta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            Vector3 velocity = Mathf.Abs(angle) < 0.001f ? Vector3.zero : axis * (angle / dt);
            previousHead = head.rotation;
            if (overrideRootPosition) tail[0].localPosition = rootLocalPosition;
            tail[0].localRotation = BaseRotation(0);
            float time = Time.timeSinceLevelLoad;
            for (int i = 1; i < tail.Length; i++)
            {
                float targetX = swayStrength * ((1.6f + i * 0.25f) * Mathf.Sin(time * 5.026548f - i * 0.55f)
                    + Mathf.Clamp(-velocity.z * 0.012f, -2f, 2f));
                float targetZ = swayStrength * (0.8f * Mathf.Sin(time * 3.769911f - i * 0.4f)
                    + Mathf.Clamp(velocity.x * 0.008f, -1f, 1f));
                x[i] = Mathf.SmoothDamp(x[i], Mathf.Clamp(targetX, -7f, 7f), ref vx[i], 0.14f + i * 0.015f, 100f, dt);
                z[i] = Mathf.SmoothDamp(z[i], Mathf.Clamp(targetZ, -3f, 3f), ref vz[i], 0.16f + i * 0.015f, 100f, dt);
                Quaternion offset = Quaternion.AngleAxis(x[i], Vector3.right) * Quaternion.AngleAxis(z[i], Vector3.forward);
                tail[i].localRotation = BaseRotation(i) * offset;
                MaxAppliedAngle = Mathf.Max(MaxAppliedAngle, Quaternion.Angle(Quaternion.identity, offset));
            }
        }

        public Quaternion BaseRotation(int index)
        {
            Quaternion baseline = animationRestRotations != null && animationRestRotations.Length == tail.Length
                ? animationRestRotations[index] : rest != null ? rest[index] : tail[index].localRotation;
            return baseline * Quaternion.Euler(basePoseEuler != null && basePoseEuler.Length == tail.Length
                ? basePoseEuler[index] : Vector3.zero);
        }

        private void OnDisable()
        {
            if (rest == null || tail == null) return;
            for (int i = 0; i < Mathf.Min(rest.Length, tail.Length); i++)
                if (tail[i] != null) tail[i].localRotation = BaseRotation(i);
            rest = null;
        }
    }
}
