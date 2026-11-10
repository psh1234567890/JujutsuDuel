using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.NgoPrototype
{
    /// <summary>One camera on each client. Never included on the network prefab.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class DuelNgoCamera : MonoBehaviour
    {
        private DuelNgoFighter owner;
        private float yaw = 90f;
        private float elevation = 16f;

        public static void AttachTo(DuelNgoFighter fighter)
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            DuelNgoCamera follow = camera.GetComponent<DuelNgoCamera>();
            if (follow == null) return;
            follow.owner = fighter;
            follow.yaw = fighter.transform.eulerAngles.y;
            follow.elevation = 16f;
            follow.UpdateView();
        }

        private void LateUpdate()
        {
            if (owner == null || !owner.IsSpawned || !owner.IsOwner)
            {
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw += delta.x * .16f;
                elevation = Mathf.Clamp(elevation - delta.y * .16f, -35f, 65f);
            }

            UpdateView();
        }

        private void UpdateView()
        {
            Quaternion orientation = Quaternion.Euler(elevation, yaw, 0f);
            Vector3 target = owner.PresentationPosition + Vector3.up * 1.5f;
            transform.position = target - orientation * Vector3.forward * 7f;
            transform.rotation = orientation;
        }
    }
}
