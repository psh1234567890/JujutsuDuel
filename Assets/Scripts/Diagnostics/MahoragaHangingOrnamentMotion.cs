using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    /// <summary>Bounded secondary motion for the independent centre panel. Not cloth collision.</summary>
    [DefaultExecutionOrder(240)]
    [DisallowMultipleComponent]
    public sealed class MahoragaHangingOrnamentMotion : MonoBehaviour
    {
        public Transform character;
        public Transform hips;
        public Transform leftThigh;
        public Transform rightThigh;
        public Transform[] panelBones = new Transform[3];
        [Range(0f, 20f)] public float maximumSwing = 14f;
        [Range(0.06f, 0.5f)] public float responseTime = 0.22f;
        public float CurrentPitch => pitch;
        public float CurrentRoll => roll;
        public float MaximumObservedAngle { get; private set; }

        private Quaternion[] rest;
        private Quaternion hipsRest, leftRest, rightRest;
        private Vector3 previousPosition, previousVelocity, filteredAcceleration;
        private bool sampled;
        private float pitch, roll, pitchVelocity, rollVelocity;
        private static readonly float[] Fractions = { 0.2f, 0.35f, 0.45f };

        private void OnEnable()
        {
            rest = null;
            sampled = false;
            pitch = roll = pitchVelocity = rollVelocity = 0f;
            previousVelocity = filteredAcceleration = Vector3.zero;
            MaximumObservedAngle = 0f;
        }

        private bool Initialize()
        {
            if (character == null || hips == null || panelBones == null || panelBones.Length != 3)
                return false;
            foreach (var bone in panelBones) if (bone == null || bone.parent == null) return false;
            rest = new Quaternion[3];
            for (int i = 0; i < 3; i++) rest[i] = panelBones[i].localRotation;
            hipsRest = hips.rotation;
            if (leftThigh != null) leftRest = leftThigh.localRotation;
            if (rightThigh != null) rightRest = rightThigh.localRotation;
            return true;
        }

        private void LateUpdate()
        {
            if (rest == null && !Initialize()) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 0.05f);
            if (!sampled)
            {
                previousPosition = hips.position;
                sampled = true;
            }
            Vector3 velocity = (hips.position - previousPosition) / dt;
            Vector3 acceleration = (velocity - previousVelocity) / dt;
            if (Vector3.Distance(hips.position, previousPosition) > 0.5f)
            {
                // Teleports are not a physical impulse; prevent a violent first-frame snap.
                acceleration = Vector3.zero;
                velocity = Vector3.zero;
            }
            previousPosition = hips.position;
            previousVelocity = velocity;
            filteredAcceleration = Vector3.Lerp(filteredAcceleration,
                Vector3.ClampMagnitude(acceleration, 8f), 1f - Mathf.Exp(-dt * 9f));

            Quaternion hipDelta = hips.rotation * Quaternion.Inverse(hipsRest);
            Vector3 tiltedUp = hipDelta * character.up;
            float hipPitch = Vector3.SignedAngle(character.up,
                Vector3.ProjectOnPlane(tiltedUp, character.right), character.right);
            float hipRoll = Vector3.SignedAngle(character.up,
                Vector3.ProjectOnPlane(tiltedUp, character.forward), character.forward);
            float legAngle = Mathf.Max(
                leftThigh == null ? 0f : Quaternion.Angle(leftRest, leftThigh.localRotation),
                rightThigh == null ? 0f : Quaternion.Angle(rightRest, rightThigh.localRotation));
            float clearance = Mathf.Clamp01((legAngle - 18f) / 62f) * 9f;
            float targetPitch = Mathf.Clamp(-hipPitch * 0.65f - clearance
                + Vector3.Dot(filteredAcceleration, character.forward) * 1.6f,
                -maximumSwing, maximumSwing * 0.65f);
            float targetRoll = Mathf.Clamp(-hipRoll * 0.6f
                - Vector3.Dot(filteredAcceleration, character.right) * 0.9f,
                -maximumSwing * 0.4f, maximumSwing * 0.4f);
            pitch = Mathf.SmoothDamp(pitch, targetPitch, ref pitchVelocity,
                responseTime, 80f, dt);
            roll = Mathf.SmoothDamp(roll, targetRoll, ref rollVelocity,
                responseTime * 1.15f, 45f, dt);
            for (int i = 0; i < 3; i++)
            {
                var bone = panelBones[i];
                Vector3 pitchAxis = bone.parent.InverseTransformDirection(character.right);
                Vector3 rollAxis = bone.parent.InverseTransformDirection(character.forward);
                Quaternion offset = Quaternion.AngleAxis(pitch * Fractions[i], pitchAxis)
                    * Quaternion.AngleAxis(roll * Fractions[i], rollAxis);
                bone.localRotation = offset * rest[i];
                MaximumObservedAngle = Mathf.Max(MaximumObservedAngle,
                    Quaternion.Angle(Quaternion.identity, offset));
            }
        }

        private void OnDisable()
        {
            if (rest == null || panelBones == null) return;
            for (int i = 0; i < Mathf.Min(rest.Length, panelBones.Length); i++)
                if (panelBones[i] != null) panelBones[i].localRotation = rest[i];
            rest = null;
        }
    }
}
