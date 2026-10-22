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

        private CharacterController characterController;
        private float verticalSpeed;

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
        }

        // Movement consumes world-space intent, without depending on input devices.
        public void Tick(Vector3 movement, Vector3 aimPoint, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            movement.y = 0f;
            movement = Vector3.ClampMagnitude(movement, 1f);

            if (characterController.isGrounded && verticalSpeed < 0f)
            {
                verticalSpeed = -2f;
            }

            verticalSpeed += gravity * deltaTime;
            Vector3 velocity = movement * moveSpeed + Vector3.up * verticalSpeed;
            characterController.Move(velocity * deltaTime);

            Vector3 facing = aimPoint - transform.position;
            facing.y = 0f;

            if (facing.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(facing);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, targetRotation, turnSpeed * deltaTime);
            }
        }
    }
}
