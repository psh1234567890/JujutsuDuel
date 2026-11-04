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

        public bool TryDash(Vector3 movement)
        {
            if (!isActiveAndEnabled || characterController == null || !characterController.enabled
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

            if (characterController.isGrounded && verticalSpeed < 0f)
            {
                verticalSpeed = -2f;
            }

            verticalSpeed += gravity * deltaTime;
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
            CollisionFlags collisions = characterController.Move(displacement);

            if ((collisions & CollisionFlags.Sides) != 0)
            {
                dashTimeRemaining = 0f;
            }

            Vector3 facing = aimPoint - transform.position;
            facing.y = 0f;

            if (facing.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(facing);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, targetRotation, turnSpeed * deltaTime);
            }
        }

        private void OnDisable()
        {
            dashTimeRemaining = 0f;
            verticalSpeed = 0f;
            DashedThisTick = false;
        }
    }
}
