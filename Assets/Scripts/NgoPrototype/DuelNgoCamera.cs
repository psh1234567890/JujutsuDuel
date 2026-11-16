using JujutsuDuel.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.NgoPrototype
{
    /// <summary>One camera on each client. Never included on the network prefab.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class DuelNgoCamera : MonoBehaviour
    {
        private const float DefaultDistance = 7f;
        private const float MinimumDistance = 3f;
        private const float MaximumDistance = 18f;
        private const float ZoomStep = 1f;

        private DuelNgoFighter owner;
        private Camera view;
        private SkinnedMeshRenderer[] body;
        private bool[] previousBodyVisibility;
        private float yaw, elevation, requestedDistance, distance, thirdPersonNearClip, eyeHeight;
        private bool ownsCursor, previousCursorVisible;
        private CursorLockMode previousCursorLock;
        private int capturedFrame;

        internal bool IsFirstPerson { get; private set; }
        internal Vector3 LookDirection => Orientation * Vector3.forward;
        private Quaternion Orientation => Quaternion.Euler(elevation, yaw, 0f);

        internal static DuelNgoCamera AttachTo(DuelNgoFighter fighter)
        {
            Camera camera = Camera.main;
            if (camera == null) return null;
            DuelNgoCamera follow = camera.GetComponent<DuelNgoCamera>();
            if (follow == null) return null;
            follow.SetFirstPerson(false);
            follow.owner = fighter;
            follow.view = camera;
            follow.thirdPersonNearClip = camera.nearClipPlane;
            follow.eyeHeight = EyeHeight(fighter.GetComponent<CharacterController>());
            follow.body = fighter.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            follow.previousBodyVisibility = new bool[follow.body.Length];
            follow.yaw = fighter.transform.eulerAngles.y;
            follow.elevation = 16f;
            follow.distance = follow.requestedDistance = DefaultDistance;
            follow.UpdateView();
            return follow;
        }

        internal void DetachFrom(DuelNgoFighter fighter)
        {
            if (owner != fighter) return;
            SetFirstPerson(false);
            owner = null;
            body = null;
            previousBodyVisibility = null;
        }

        internal void ReadInput(Mouse mouse, float zoomNotches, bool leaveFirstPerson)
        {
            if (!isActiveAndEnabled) return;
            if (IsFirstPerson && leaveFirstPerson)
                SetFirstPerson(false);
            else if (mouse != null && (IsFirstPerson || view.pixelRect.Contains(mouse.position.ReadValue())))
                ApplyZoom(zoomNotches);

            if (mouse == null) return;
            bool canLook = IsFirstPerson ? ownsCursor && Time.frameCount != capturedFrame : mouse.rightButton.isPressed;
            if (canLook)
            {
                Vector2 delta = mouse.delta.ReadValue() * (IsFirstPerson ? .12f : .16f);
                yaw = Mathf.Repeat(yaw + delta.x, 360f);
                elevation = Mathf.Clamp(elevation - delta.y, IsFirstPerson ? -80f : -35f, IsFirstPerson ? 80f : 65f);
            }
        }

        private void ApplyZoom(float scroll)
        {
            if (IsFirstPerson)
            {
                if (scroll >= 0f) return;
                requestedDistance = Mathf.Min(MaximumDistance, MinimumDistance + Mathf.Max(0f, -scroll - 1f) * ZoomStep);
                SetFirstPerson(false);
                return;
            }

            requestedDistance = Mathf.Clamp(requestedDistance - scroll * ZoomStep, MinimumDistance, MaximumDistance);
            if (scroll > 0f && requestedDistance <= MinimumDistance)
                SetFirstPerson(true);
        }

        private void LateUpdate()
        {
            if (owner == null || !owner.IsSpawned || !owner.IsOwner)
            {
                SetFirstPerson(false);
                return;
            }
            if (owner.Round.Value != DuelNgoFighter.RoundState.Active || owner.HealthPoints.Value <= 0)
                SetFirstPerson(false);
            UpdateCursor();
            distance = Mathf.Lerp(distance, requestedDistance, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            UpdateView();
        }

        private void UpdateView()
        {
            Vector3 position = owner.PresentationPosition;
            if (IsFirstPerson)
                position += Vector3.up * eyeHeight;
            else
            {
                position += Vector3.up * 1.5f;
                position = CityArena.CameraPosition(position, position - LookDirection * distance);
            }
            transform.SetPositionAndRotation(position, Orientation);
        }

        internal static float EyeHeight(CharacterController capsule)
        {
            return (capsule.center.y + capsule.height * .5f - .14f) * Mathf.Abs(capsule.transform.lossyScale.y);
        }

        private void SetFirstPerson(bool active)
        {
            if (IsFirstPerson == active) return;
            IsFirstPerson = active;
            if (view != null) view.nearClipPlane = active ? .05f : thirdPersonNearClip;
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] == null) continue;
                if (active) previousBodyVisibility[i] = body[i].forceRenderingOff;
                body[i].forceRenderingOff = active || previousBodyVisibility[i];
            }
            if (active) elevation = Mathf.Clamp(elevation, -80f, 80f);
            else
            {
                elevation = Mathf.Clamp(elevation, -35f, 65f);
                distance = requestedDistance;
            }
            UpdateCursor();
        }

        private void UpdateCursor()
        {
            if (!IsFirstPerson || !Application.isFocused)
            {
                ReleaseCursor();
                return;
            }
            if (ownsCursor && Cursor.lockState == CursorLockMode.Locked) return;
            if (!ownsCursor)
            {
                previousCursorLock = Cursor.lockState;
                previousCursorVisible = Cursor.visible;
                ownsCursor = true;
            }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            capturedFrame = Time.frameCount;
        }

        private void ReleaseCursor()
        {
            if (!ownsCursor) return;
            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
            ownsCursor = false;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ReleaseCursor();
        }

        private void OnDisable() => SetFirstPerson(false);

        private void OnGUI()
        {
            if (!IsFirstPerson || Event.current.type != EventType.Repaint) return;
            Vector2 center = view.pixelRect.center;
            center.y = Screen.height - center.y;
            GUI.DrawTexture(new Rect(center.x - 6f, center.y - 1f, 12f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(center.x - 1f, center.y - 6f, 2f, 12f), Texture2D.whiteTexture);
        }
    }
}
