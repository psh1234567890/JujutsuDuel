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
        private float framingScale, filteredSpeed;
        internal float FramingScale => framingScale;
        internal static float DesiredFramingScale(float speed, bool airborne, float separation,
            float heightGap, bool aiming, bool classic, float motion)
        {
            if (classic) return 1f;
            if (aiming) return .61f;
            // Broaden a close duel and high-speed aerial pursuit without turning
            // the view or changing either fighter's aim.
            float proximity = Mathf.Clamp01(1f - separation / 9f);
            float flight = airborne ? Mathf.InverseLerp(8f, 42f, speed) : 0f;
            float vertical = airborne && separation <= 45f
                ? Mathf.InverseLerp(3f, 22f, Mathf.Abs(heightGap)) : 0f;
            float desired = .68f + .30f * proximity + .52f * flight + .16f * vertical;
            return Mathf.Lerp(.68f, Mathf.Clamp(desired, .68f, 1.38f), Mathf.Clamp01(motion));
        }

        internal static float Smooth(float current, float desired, float rate, float dt) =>
            Mathf.Lerp(current, desired, 1f - Mathf.Exp(-rate * Mathf.Max(0f, dt)));

        internal static bool VisibleOpponent(Vector3 actor, Vector3 opponent)
        {
            Vector3 difference = opponent - actor;
            return difference.sqrMagnitude <= 45f * 45f &&
                !Physics.Linecast(actor + Vector3.up * 1.5f, opponent + Vector3.up * 1.5f,
                    CityArena.GeometryMask, QueryTriggerInteraction.Ignore);
        }

        internal static Vector3 AimScreenPoint(Camera view, Vector3 aimPoint) =>
            view.WorldToScreenPoint(aimPoint);

        // The aim ray belongs to the actor/orbit, not to the moving render camera.
        // Use this same geometry for the NGO preview and server action.
        internal static Ray AimRay(Vector3 actor, Quaternion orientation, bool firstPerson, float eyeHeight)
            => new Ray(firstPerson ? actor + Vector3.up * eyeHeight : AimOrigin(actor, orientation),
                orientation * Vector3.forward);

        internal static Quaternion NetworkAimRotation(float yaw, float pitch)
            => Quaternion.Euler(-Mathf.Clamp(pitch, -80f, 80f),
                Mathf.Repeat(yaw + 180f, 360f) - 180f, 0f);

        internal static Vector2 NetworkAimAngles(Vector3 look)
        {
            Vector3 direction = look.normalized;
            return new Vector2(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg,
                Mathf.Asin(Mathf.Clamp(direction.y, -.99f, .99f)) * Mathf.Rad2Deg);
        }

        internal static Vector3 NetworkAimPoint(Vector3 actor, float yaw, float pitch,
            bool firstPerson, float eyeHeight) =>
            AimRay(actor, NetworkAimRotation(yaw, pitch), firstPerson, eyeHeight).GetPoint(AimDistance);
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
            filteredSpeed = 0f;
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

        internal Vector3 ViewPosition(Vector3 actor, float requestedDistance, float dt, bool aimingAka,
            Vector3? nearbyOpponent = null)
        {
            if (dt > 0f)
            {
                Vector3 step = sampledActor ? actor - previousActor : Vector3.zero;
                previousActor = actor;
                sampledActor = true;
                // Do not interpret a spawn/reconciliation teleport as continuous flight.
                float speed = step.magnitude > Mathf.Max(3f, 100f * dt) ? 0f : step.magnitude / dt;
                filteredSpeed = Smooth(filteredSpeed, Mathf.Min(85f, speed), 9f, dt);
                float separation = nearbyOpponent.HasValue ? Vector3.Distance(actor, nearbyOpponent.Value)
                    : float.PositiveInfinity;
                float heightGap = nearbyOpponent.HasValue ? nearbyOpponent.Value.y - actor.y : 0f;
                float desiredScale = DesiredFramingScale(filteredSpeed, PlayerMotor.IsAboveSurface(actor),
                    separation, heightGap, aimingAka, ClassicFraming, DuelCameraJuice.MotionScale);
                framingScale = Smooth(framingScale, desiredScale, 7f, dt);
            }
            requestedDistance = Mathf.Max(1.8f, requestedDistance * framingScale);
            Vector3 pivot = AimOrigin(actor, Orientation);
            Vector3 clipped = CityArena.CameraPosition(pivot, pivot - Forward * requestedDistance);
            float available = Vector3.Distance(pivot, clipped);
            // Snap inward on obstruction, ease out after clearing the wall.
            distance = Mathf.Min(available, Smooth(distance, requestedDistance, 10f, dt));
            return pivot - Forward * distance;
        }

        internal static Vector3 AimOrigin(Vector3 actor, Quaternion orientation)
        {
            Vector3 center = actor + Vector3.up * ShoulderHeight;
            return CityArena.CameraPosition(center, center + orientation * Vector3.right * ShoulderOffset);
        }
    }
}
