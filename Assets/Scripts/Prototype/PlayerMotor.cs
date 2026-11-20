using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float moveSpeed = 5.5f;
        [SerializeField, Min(0f)] private float turnSpeed = 1080f;
        [SerializeField] private float gravity = -25f;
        [SerializeField] private CursedEnergy energy;
        [SerializeField, Min(0.01f)] private float dashDistance = 3f;
        [SerializeField, Min(0.01f)] private float dashDuration = 0.18f;
        [SerializeField, Min(0f)] private float dashCooldown = 0.8f;
        [SerializeField, Min(1)] private int dashCost = 10;

        private CharacterController characterController;
        private SimpleDomain simpleDomain;
        private CombatMotion combatMotion;
        private float verticalSpeed;
        private Vector3 dashDirection;
        private float dashTimeRemaining;
        private float nextDashAllowed;
        private bool aerialCombat;
        private CombatCharacter aerialCharacter;
        private float aerialDashSpeed;

        internal const float AirCeiling = CityArena.FlightCeiling;
        internal const float AirborneHeight = 0.12f;
        internal float WalkSpeed => moveSpeed;
        internal const float AirMoveMultiplier = 2.5f;
        internal const float VerticalSpeed = 28f;
        internal const float BlueTravelSpeed = 30f;
        private const float AoDashDuration = 0.2f;
        private const float AoDashSpeed = 14f / AoDashDuration;
        private const int AoDashCost = 5;
        private const float SukunaDashSpeed = 12f / AoDashDuration;

        public bool IsAirborne => aerialCombat && IsAboveSurface(transform.position);
        private bool MovementLocked => (simpleDomain != null && simpleDomain.BlocksMovement)
            || (combatMotion != null && combatMotion.BlocksMovement);

        internal static float HorizontalSpeed(float groundSpeed, bool airborne) =>
            airborne ? groundSpeed * AirMoveMultiplier : groundSpeed;

        internal static bool IsAboveSurface(Vector3 feet)
        {
            if (feet.y <= AirborneHeight) return false;
            // Match the landing tolerance to CharacterController skin width.
            return !Physics.SphereCast(feet + Vector3.up * .35f, .22f, Vector3.down, out RaycastHit hit,
                .33f, CityArena.GeometryMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .6f;
        }

        public bool IsDashing => dashTimeRemaining > 0f;
        // Presentation must recognize the final clamped dash step even though
        // IsDashing is already false after that step. This does not affect movement.
        public bool DashedThisTick { get; private set; }
        // Presentation-only notification after all existing acceptance checks.
        public event System.Action DashStarted;

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
            simpleDomain = GetComponent<SimpleDomain>();
            combatMotion = GetComponent<CombatMotion>();
        }

        internal void EnableAerialCombat(CombatCharacter character)
        {
            aerialCombat = true;
            aerialCharacter = character;
        }

        public bool TryDash(Vector3 movement)
        {
            if (aerialCombat || MovementLocked || !isActiveAndEnabled || characterController == null || !characterController.enabled
                || IsDashing || Time.time < nextDashAllowed || energy == null)
            {
                return false;
            }

            movement.y = 0f;

            if (movement.sqrMagnitude < 0.001f)
            {
                movement = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            }

            if (movement.sqrMagnitude < 0.001f || !energy.TrySpend(dashCost))
            {
                return false;
            }

            dashDirection = movement.normalized;
            dashTimeRemaining = Mathf.Max(0.01f, dashDuration);
            nextDashAllowed = Time.time + dashCooldown;
            DashStarted?.Invoke();
            return true;
        }

        internal bool TryAerialDash(Vector3 movement)
        {
            if (!aerialCombat || MovementLocked || !isActiveAndEnabled
                || DuelTechniqueRecovery.BlocksInnate(this)
                || !characterController.enabled || IsDashing || Time.time < nextDashAllowed || energy == null
                || (TryGetComponent(out Health health) && (health.ActionsLocked || health.IsDefeated))
                || (TryGetComponent(out CombatMotion motion) && motion.IsKnockedBack))
                return false;

            movement.y = 0f;
            if (movement.sqrMagnitude < 0.001f) movement = transform.forward;
            bool gojo = aerialCharacter == CombatCharacter.Gojo;
            if (!energy.TrySpend(gojo ? AoDashCost : AoDashCost * 2)) return false;
            aerialDashSpeed = gojo ? AoDashSpeed : SukunaDashSpeed;
            dashDirection = movement.normalized;
            dashTimeRemaining = AoDashDuration;
            nextDashAllowed = Time.time + dashCooldown;
            DashStarted?.Invoke();
            return true;
        }

        internal void CancelDash() => dashTimeRemaining = 0f;

        // Movement consumes world-space intent, without depending on input devices.
        public void Tick(Vector3 movement, Vector3 aimPoint, float deltaTime)
        {
            DashedThisTick = false;
            if (deltaTime <= 0f)
            {
                return;
            }

            if (!isActiveAndEnabled || !characterController.enabled || MovementLocked)
            {
                dashTimeRemaining = 0f;
                return;
            }

            movement.y = 0f;
            movement = Vector3.ClampMagnitude(movement, 1f);

            ApplyGravity(deltaTime);
            Vector3 displacement;

            if (IsDashing)
            {
                DashedThisTick = true;
                // Clamp the final dash step, including when a frame takes longer than the burst.
                float dashStep = Mathf.Min(deltaTime, dashTimeRemaining);
                displacement = dashDirection * (dashDistance / Mathf.Max(0.01f, dashDuration)) * dashStep;
                displacement += movement * moveSpeed * (deltaTime - dashStep);
                dashTimeRemaining = Mathf.Max(0f, dashTimeRemaining - dashStep);
            }
            else
            {
                displacement = movement * moveSpeed * deltaTime;
            }

            displacement += Vector3.up * verticalSpeed * deltaTime;
            CollisionFlags collisions = MoveAndFace(displacement, aimPoint, deltaTime);

            if ((collisions & CollisionFlags.Sides) != 0)
            {
                dashTimeRemaining = 0f;
            }
        }

        internal void TickAerial(Vector3 movement, Vector3 aimPoint, float deltaTime,
            bool ascend, bool descend, Vector3? blueTarget)
        {
            DashedThisTick = false;
            if (!isActiveAndEnabled || !characterController.enabled || deltaTime <= 0f || MovementLocked) return;

            movement.y = 0f;
            float height = transform.position.y;
            bool airborne = IsAirborne;
            float vertical = (descend ? -VerticalSpeed : ascend ? VerticalSpeed : airborne ? 0f : -2f) * deltaTime;
            Vector3 planarVelocity = Vector3.ClampMagnitude(movement, 1f) * HorizontalSpeed(moveSpeed, airborne);
            Vector3 displacement = planarVelocity * deltaTime;
            displacement.y = Mathf.Min(vertical, Mathf.Max(0f, AirCeiling - height));

            if (IsDashing && combatMotion != null && combatMotion.IsKnockedBack) CancelDash();
            if (IsDashing)
            {
                DashedThisTick = true;
                float dashStep = Mathf.Min(deltaTime, dashTimeRemaining);
                displacement = dashDirection * (aerialDashSpeed * dashStep)
                    + planarVelocity * (deltaTime - dashStep);
                displacement.y = Mathf.Min(vertical, Mathf.Max(0f, AirCeiling - height));
                dashTimeRemaining -= dashStep;
            }
            else if (aerialCharacter == CombatCharacter.Gojo && blueTarget is Vector3 target &&
                BlueChaseDisplacement(transform.position, target, deltaTime) is Vector3 chase)
                displacement = chase;

            CollisionFlags collisions = MoveAndFace(displacement, aimPoint, deltaTime);
            if ((collisions & CollisionFlags.Sides) != 0) CancelDash();
        }

        internal static Vector3? BlueChaseDisplacement(Vector3 position, Vector3 orbPosition, float deltaTime)
        {
            orbPosition.y = Mathf.Clamp(orbPosition.y - 1f, 0f, AirCeiling);
            Vector3 pull = orbPosition - position;
            float distance = pull.magnitude;
            return distance > .5f ? pull / distance * Mathf.Min(BlueTravelSpeed * deltaTime, distance - .5f) : null;
        }

        private void ApplyGravity(float dt)
        {
            if (characterController.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
            verticalSpeed += gravity * dt;
        }

        private CollisionFlags MoveAndFace(Vector3 displacement, Vector3 aimPoint, float deltaTime)
        {
            CollisionFlags collisions = characterController.Move(displacement);
            Vector3 facing = aimPoint - transform.position;
            facing.y = 0f;

            if (facing.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(facing);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, targetRotation, turnSpeed * deltaTime);
            }
            return collisions;
        }

        private void OnDisable()
        {
            dashTimeRemaining = 0f;
            verticalSpeed = 0f;
            DashedThisTick = false;
        }
    }
}
