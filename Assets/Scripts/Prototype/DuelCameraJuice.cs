using UnityEngine;

namespace JujutsuDuel.Prototype
{
    /// <summary>
    /// Presentation-only combat camera impulses shared by local and NGO rigs.
    /// Does not alter camera orbit aim, authoritative player movement or simulation time.
    /// </summary>
    internal sealed class DuelCameraJuice
    {
        internal static float MotionScale { get; set; } = 1f;
        private const float BaseFov = 62f;
        private float fov = BaseFov;
        private float dash, impact, domainKick;
        private float movementFilter;
        private float phase;
        private Vector3 lastActor, travelLag;
        private bool hasActor, wasCasting, wasDomain;

        internal float FieldOfView => fov;
        internal float Trauma => impact;
        internal Vector3 PositionOffset { get; private set; }
        internal float Roll { get; private set; }

        internal void Reset(float defaultFov, Vector3 actor)
        {
            fov = Mathf.Clamp(defaultFov, 40f, 90f);
            dash = impact = domainKick = 0f;
            movementFilter = phase = 0f;
            travelLag = PositionOffset = Vector3.zero;
            Roll = 0f;
            lastActor = actor;
            hasActor = true;
            wasCasting = wasDomain = false;
        }

        internal void Dash()
        {
            dash = Mathf.Max(dash, 1f);
        }

        internal void Hit(int damage, bool receiving)
        {
            if (damage <= 0) return;
            float strength = Mathf.Clamp(0.17f + damage / 320f, 0.24f, 0.85f);
            if (receiving) strength *= 1.15f;
            impact = Mathf.Clamp01(impact + strength);
        }

        internal void Step(Vector3 actor, Quaternion facing, float dt, bool firstPerson,
            bool aiming, bool casting, bool domain, bool dashing, bool paused)
        {
            dt = Mathf.Clamp(dt, 0f, .05f);
            if (paused)
            {
                PositionOffset = Vector3.zero;
                Roll = 0f;
                return;
            }
            if (casting && !wasCasting)
                domainKick = Mathf.Max(domainKick, .7f);
            if (domain && !wasDomain)
                domainKick = 1f;
            wasCasting = casting;
            wasDomain = domain;

            Vector3 velocity = Vector3.zero;
            if (hasActor && dt > 0.0001f)
            {
                Vector3 difference = actor - lastActor;
                if (difference.sqrMagnitude < 60f * 60f * dt * dt)
                    velocity = difference / dt;
            }
            lastActor = actor;
            hasActor = true;

            float speed = Mathf.Min(40f, velocity.magnitude);
            movementFilter = Mathf.Lerp(movementFilter, speed,
                1f - Mathf.Exp(-6.5f * dt));
            Vector3 desiredLag = Vector3.ClampMagnitude(-velocity * .012f, .46f);
            if (firstPerson || aiming) desiredLag *= .16f;
            travelLag = Vector3.Lerp(travelLag, desiredLag,
                1f - Mathf.Exp(-7f * dt));

            dash = Mathf.Max(0f, dash - dt * 2.7f);
            impact = Mathf.Max(0f, impact - dt * 3.8f);
            domainKick = Mathf.Max(0f, domainKick - dt * 1.35f);

            float motion = Mathf.Clamp01(MotionScale);
            float dynamicFov = Mathf.Lerp(0f, 3.2f, Mathf.InverseLerp(2f, 24f, movementFilter));
            float targetFov = BaseFov + dynamicFov + (dashing ? 9.5f : dash * 6.5f)
                - (aiming ? 5.5f : 0f) - (casting ? 7f : 0f)
                - (domain ? 2.5f : 0f) + domainKick * 3f;
            if (firstPerson) targetFov = BaseFov + dynamicFov * .3f;
            // Zero motion means no transient camera exaggeration. Aim zoom remains.
            float stable = firstPerson ? BaseFov : BaseFov - (aiming ? 5.5f : 0f);
            targetFov = Mathf.Lerp(stable, targetFov, motion);
            fov = Mathf.Lerp(fov, Mathf.Clamp(targetFov, 50f, 80f),
                1f - Mathf.Exp(-10f * dt));

            phase += dt * 27f;
            float trauma = impact * impact * motion * (firstPerson ? .22f : 1f);
            float shock = domainKick * domainKick * .45f * motion;
            float side = Mathf.Sin(phase * 1.73f) * trauma * .14f
                + Mathf.Sin(phase * .87f) * shock * .08f;
            float vertical = Mathf.Cos(phase * 2.07f) * trauma * .11f
                + Mathf.Cos(phase * 1.11f) * shock * .06f;
            // Do not let a camera effect become a gameplay collision/aim source.
            // Keep the eye and its ray coincident in first person.
            PositionOffset = firstPerson ? Vector3.zero : travelLag * motion
                + facing * new Vector3(side, vertical, -dash * .33f * motion);
            Roll = firstPerson ? 0f : Mathf.Clamp(
                Mathf.Sin(phase * 1.3f) * trauma * 1.35f
                + Mathf.Sin(phase * .71f) * shock * .75f, -1.6f, 1.6f);
        }
    }
}
