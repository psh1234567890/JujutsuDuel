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
        private float verticalSpeed;
        private Vector3 dashDirection;
        private float dashTimeRemaining;
        private float nextDashAllowed;
        private bool aerialCombat;
        private CombatCharacter aerialCharacter;
        private float stepHeight, stepUntil;

        internal const float AirCeiling = 5f;
        internal const float AirborneHeight = 0.12f;
        internal float WalkSpeed => moveSpeed;
        internal const float VerticalSpeed = 5f;
        internal const float AirStepHeight = 1.6f;
        private const float AirStepSeconds = 1.2f;
        internal const float BlueTravelSpeed = 15f;
        private const float AoDashDuration = 0.2f;
        private const float AoDashSpeed = 7f / AoDashDuration;
        private const int AoDashCost = 5;

        public bool IsAirborne => aerialCombat && transform.position.y > AirborneHeight;
        internal float ActiveStepTarget => Time.time < stepUntil ? stepHeight : -1f;

        public bool IsDashing => dashTimeRemaining > 0f;
        // Presentation must recognize the final clamped dash step even though
        // IsDashing is already false after that step. This does not affect movement.
        public bool DashedThisTick { get; private set; }
        // Presentation-only notification after all existing acceptance checks.
        public event System.Action DashStarted;

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
        }

        internal void EnableAerialCombat(CombatCharacter character)
        {
            aerialCombat = true;
            aerialCharacter = character;
        }

        public bool TryDash(Vector3 movement)
        {
            if (aerialCombat || !isActiveAndEnabled || characterController == null || !characterController.enabled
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

        internal bool TryAoDash(Vector3 movement)
        {
            if (!aerialCombat || aerialCharacter != CombatCharacter.Gojo || !isActiveAndEnabled
                || DuelTechniqueRecovery.BlocksInnate(this)
                || !characterController.enabled || IsDashing || Time.time < nextDashAllowed || energy == null
                || (TryGetComponent(out Health health) && (health.ActionsLocked || health.IsDefeated))
                || (TryGetComponent(out CombatMotion motion) && motion.IsKnockedBack))
                return false;

            movement.y = 0f;
            if (movement.sqrMagnitude < 0.001f) movement = transform.forward;
            if (!energy.TrySpend(AoDashCost)) return false;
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

            if (!isActiveAndEnabled || !characterController.enabled)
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
            bool ascend, bool step, bool descend, Vector3? blueTarget)
        {
            DashedThisTick = false;
            if (!isActiveAndEnabled || !characterController.enabled || deltaTime <= 0f) return;

            movement.y = 0f;
            float height = transform.position.y;
            float vertical = AerialVerticalDelta(height, ascend, step, descend, deltaTime);
            Vector3 displacement = Vector3.ClampMagnitude(movement, 1f) * (moveSpeed * deltaTime);
            displacement.y = Mathf.Min(vertical, Mathf.Max(0f, AirCeiling - height));

            if (IsDashing && TryGetComponent(out CombatMotion motion) && motion.IsKnockedBack) CancelDash();
            if (IsDashing)
            {
                DashedThisTick = true;
                float dashStep = Mathf.Min(deltaTime, dashTimeRemaining);
                displacement = dashDirection * (AoDashSpeed * dashStep)
                    + Vector3.ClampMagnitude(movement, 1f) * (moveSpeed * (deltaTime - dashStep));
                displacement.y = Mathf.Min(vertical, Mathf.Max(0f, AirCeiling - height));
                dashTimeRemaining -= dashStep;
            }
            else if (aerialCharacter == CombatCharacter.Gojo && blueTarget is Vector3 target &&
                BlueChaseDisplacement(transform.position, target, deltaTime) is Vector3 chase)
                displacement = chase;

            CollisionFlags collisions = MoveAndFace(displacement, aimPoint, deltaTime);
            if ((collisions & CollisionFlags.Sides) != 0) CancelDash();
            if ((collisions & CollisionFlags.Above) != 0)
            {
                stepHeight = transform.position.y;
                verticalSpeed = 0f;
            }
        }

        internal static Vector3? BlueChaseDisplacement(Vector3 position, Vector3 orbPosition, float deltaTime)
        {
            orbPosition.y = Mathf.Clamp(orbPosition.y - 1f, 0f, AirCeiling);
            Vector3 pull = orbPosition - position;
            float distance = pull.magnitude;
            return distance > .5f ? pull / distance * Mathf.Min(BlueTravelSpeed * deltaTime, distance - .5f) : null;
        }

        private float AerialVerticalDelta(float height, bool ascend, bool step, bool descend, float dt)
        {
            if (descend)
            {
                stepUntil = 0f;
                verticalSpeed = -VerticalSpeed;
                return verticalSpeed * dt;
            }

            if (aerialCharacter == CombatCharacter.Gojo)
                return (ascend ? VerticalSpeed : IsAirborne ? 0f : -2f) * dt;

            if (step)
            {
                stepHeight = Mathf.Min(height + AirStepHeight, AirCeiling);
                stepUntil = Time.time + AirStepSeconds;
                verticalSpeed = 0f;
            }
            if (Time.time < stepUntil) return Mathf.Clamp(stepHeight - height, 0f, VerticalSpeed * dt);

            ApplyGravity(dt);
            return verticalSpeed * dt;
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
            stepUntil = 0f;
            DashedThisTick = false;
        }
    }
}
