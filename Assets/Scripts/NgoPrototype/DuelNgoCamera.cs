using JujutsuDuel.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.NgoPrototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class DuelNgoCamera : MonoBehaviour
    {
        private const float MaximumDistance = 18f;
        private const float ZoomStep = 1f;
        private readonly DuelCameraOrbit orbit = new DuelCameraOrbit();

        private DuelNgoFighter owner;
        private Camera view;
        private SkinnedMeshRenderer[] body;
        private bool[] previousBodyVisibility;
        private float requestedDistance, thirdPersonNearClip, eyeHeight;
        private bool mouseReleased, ownsCursor, previousCursorVisible;
        private CursorLockMode previousCursorLock;
        private int capturedFrame = -1;

        internal bool IsFirstPerson { get; private set; }
        internal Vector3 LookDirection => orbit.Forward;
        internal float FacingYaw => orbit.FacingYaw;
        internal bool AcceptsCombatMouse => !mouseReleased && Time.frameCount != capturedFrame;
        private bool HasActiveOwner => owner != null && owner.IsSpawned && owner.IsOwner
            && owner.Round.Value == DuelNgoFighter.RoundState.Active && owner.HealthPoints.Value > 0;

        internal static DuelNgoCamera AttachTo(DuelNgoFighter fighter)
        {
            Camera camera = Camera.main;
            if (camera == null || !camera.TryGetComponent(out DuelNgoCamera follow)) return null;
            follow.SetFirstPerson(false);
            follow.ReleaseCursor();
            follow.owner = fighter;
            follow.view = camera;
            follow.thirdPersonNearClip = camera.nearClipPlane;
            follow.eyeHeight = EyeHeight(fighter.GetComponent<CharacterController>());
            follow.body = fighter.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            follow.previousBodyVisibility = new bool[follow.body.Length];
            follow.mouseReleased = false;
            follow.orbit.Reset(fighter.transform.eulerAngles.y);
            follow.requestedDistance = DuelCameraOrbit.DefaultDistance;
            follow.UpdateView();
            return follow;
        }

        internal void DetachFrom(DuelNgoFighter fighter)
        {
            if (owner != fighter) return;
            SetFirstPerson(false);
            ReleaseCursor();
            owner = null;
            body = null;
            previousBodyVisibility = null;
        }

        internal void ReadInput(Mouse mouse, float zoomNotches, bool releaseMouse, bool aiming)
        {
            if (!isActiveAndEnabled) return;
            if (releaseMouse)
            {
                SetFirstPerson(false);
                mouseReleased = true;
                ReleaseCursor();
            }
            else if (mouseReleased && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Vector2 pointer = mouse.position.ReadValue();
                if (view.pixelRect.Contains(pointer) && !DuelNgoLobby.BlocksPointer(pointer))
                {
                    mouseReleased = false;
                    capturedFrame = Time.frameCount;
                }
            }
            UpdateCursor();

            Vector2 delta = Vector2.zero;
            if (mouse != null && AcceptsCombatMouse)
            {
                ApplyZoom(zoomNotches);
                if (ownsCursor) delta = mouse.delta.ReadValue();
            }
            if (Application.isFocused && AcceptsCombatMouse && Keyboard.current?.f4Key.wasPressedThisFrame == true)
                orbit.ClassicFraming = !orbit.ClassicFraming;
            orbit.Step(owner.transform.eulerAngles.y, delta, IsFirstPerson, aiming,
                Time.unscaledDeltaTime, Time.unscaledTime);
        }

        private void ApplyZoom(float scroll)
        {
            const float minimum = DuelCameraOrbit.MinimumDistance;
            if (IsFirstPerson)
            {
                if (scroll >= 0f) return;
                requestedDistance = Mathf.Min(MaximumDistance, minimum + Mathf.Max(0f, -scroll - 1f) * ZoomStep);
                SetFirstPerson(false);
                return;
            }

            requestedDistance = Mathf.Clamp(requestedDistance - scroll * ZoomStep, minimum, MaximumDistance);
            if (scroll > 0f && requestedDistance <= minimum)
                SetFirstPerson(true);
        }

        private void LateUpdate()
        {
            if (!HasActiveOwner)
            {
                SetFirstPerson(false);
                ReleaseCursor();
            }
            if (owner != null) UpdateView();
        }

        private void UpdateView()
        {
            Vector3 actor = owner.PresentationPosition;
            Vector3 position = IsFirstPerson ? actor + Vector3.up * eyeHeight
                : orbit.ViewPosition(actor, requestedDistance, Time.unscaledDeltaTime, owner.AkaStatus == AkaAimStatus.Aiming);
            transform.SetPositionAndRotation(position, orbit.Orientation);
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
        }

        private void UpdateCursor()
        {
            if (!HasActiveOwner || mouseReleased || !Application.isFocused)
            {
                ReleaseCursor();
                return;
            }
            if (ownsCursor) return;

            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            ownsCursor = true;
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

        private void OnDisable()
        {
            SetFirstPerson(false);
            ReleaseCursor();
        }

        private void OnGUI()
        {
            if (!HasActiveOwner || mouseReleased || Event.current.type != EventType.Repaint) return;
            Vector2 center = view.pixelRect.center;
            center.y = Screen.height - center.y;
            GUI.DrawTexture(new Rect(center.x - 6f, center.y - 1f, 12f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(center.x - 1f, center.y - 6f, 2f, 12f), Texture2D.whiteTexture);
            CombatAimCue.Draw(view, owner.FocusWindow, owner.AkaStatus);
        }
    }
}
