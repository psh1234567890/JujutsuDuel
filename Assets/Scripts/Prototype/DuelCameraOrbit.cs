using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal sealed class DuelCameraOrbit
    {
        internal const float DefaultDistance = 7f;
        internal const float MinimumDistance = 3f;
        internal const float AimDistance = 100f;
        private const float ShoulderOffset = .55f;
        private const float ShoulderHeight = 1.5f;
        private const float AimHoldSeconds = .65f;

        private static float sensitivityScale = 1f;
        internal static float SensitivityScale
        {
            get => sensitivityScale;
            set => sensitivityScale = Mathf.Clamp(value, .4f, 2f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSensitivity() => sensitivityScale = 1f;

        private float yaw, pitch, distance;
        private float framingScale;
        private Vector3 previousActor;
        private bool sampledActor;
        internal bool ClassicFraming { get; set; }
        private float lastLookTime = float.NegativeInfinity;

        internal Quaternion Orientation => Quaternion.Euler(pitch, yaw, 0f);
        internal Vector3 Forward => Orientation * Vector3.forward;
        internal float FacingYaw { get; private set; }

        internal void Reset(float bodyYaw)
        {
            yaw = FacingYaw = bodyYaw;
            pitch = 0f;
            framingScale = .68f;
            distance = DefaultDistance * framingScale;
            sampledActor = false;
            lastLookTime = float.NegativeInfinity;
        }

        internal void Step(float bodyYaw, Vector2 mouseDelta, bool firstPerson, bool aiming, float dt, float time)
        {
            if (mouseDelta.sqrMagnitude > .001f)
            {
                float sensitivity = (firstPerson ? .12f : .16f) * sensitivityScale;
                yaw = Mathf.Repeat(yaw + mouseDelta.x * sensitivity, 360f);
                pitch -= mouseDelta.y * sensitivity;
                lastLookTime = time;
            }

            float limit = firstPerson ? 80f : 65f;
            pitch = Mathf.Clamp(pitch, -limit, limit);
            if (firstPerson || aiming || time - lastLookTime < AimHoldSeconds)
                FacingYaw = yaw;
            else
            {
                // Use the actor's heading independently of the current camera yaw.
                // Feeding the interpolated yaw back into the actor would stop the catch-up.
                FacingYaw = bodyYaw;
                yaw = Mathf.LerpAngle(yaw, bodyYaw, 1f - Mathf.Exp(-11f * dt));
            }
        }

        internal Vector3 ViewPosition(Vector3 actor, float requestedDistance, float dt, bool aimingAka)
        {
            if (dt > 0f)
            {
                Vector3 step = sampledActor ? actor - previousActor : Vector3.zero;
                previousActor = actor;
                sampledActor = true;
                float speed = step.magnitude / dt;
                float flight = !aimingAka && speed > 12f && PlayerMotor.IsAboveSurface(actor)
                    ? Mathf.InverseLerp(12f, 40f, speed) : 0f;
                float desiredScale = ClassicFraming ? 1f : aimingAka ? .61f : Mathf.Lerp(.68f, 1.18f, flight);
                framingScale = Mathf.Lerp(framingScale, desiredScale, 1f - Mathf.Exp(-6f * dt));
            }
            requestedDistance = Mathf.Max(1.8f, requestedDistance * framingScale);
            Vector3 pivot = AimOrigin(actor, Orientation);
            Vector3 clipped = CityArena.CameraPosition(pivot, pivot - Forward * requestedDistance);
            float available = Vector3.Distance(pivot, clipped);
            distance = Mathf.Min(available, Mathf.Lerp(distance, requestedDistance, 1f - Mathf.Exp(-14f * dt)));
            return pivot - Forward * distance;
        }

        internal static Vector3 AimOrigin(Vector3 actor, Quaternion orientation)
        {
            Vector3 center = actor + Vector3.up * ShoulderHeight;
            return CityArena.CameraPosition(center, center + orientation * Vector3.right * ShoulderOffset);
        }
    }
}
