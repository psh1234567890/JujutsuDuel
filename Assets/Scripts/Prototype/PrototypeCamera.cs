using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
    public sealed class PrototypeCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 11f, -10f);
        [SerializeField, Min(0f)] private float followSharpness = 12f;
        [SerializeField] private float lookHeight = 0.9f;
        [Header("Optional duel framing (legacy scenes keep the original camera)")]
        [SerializeField] private bool duelFraming;
        [SerializeField] private Transform secondaryTarget;
        [SerializeField, Range(0f, 0.5f)] private float secondaryWeight = 0.3f;
        [SerializeField, Min(0f)] private float maximumFramingOffset = 2.2f;
        [SerializeField] private bool allowZoom;
        [SerializeField, Min(0.1f)] private float minimumDistance = 8f;
        [SerializeField, Min(0.1f)] private float maximumDistance = 16f;
        [SerializeField, Min(0f)] private float zoomStep = 1.1f;
        [SerializeField, Min(0.1f)] private float teleportSnapDistance = 8f;

        private Camera viewCamera;
        private PlayerInputReader playerInput;
        private SkinnedMeshRenderer[] bodyRenderers;
        private bool[] previousBodyVisibility;
        private Vector3 currentFocus;
        private float currentDistance, requestedDistance;
        private float eyeHeight, thirdPersonNearClip, yaw, pitch;
        private bool ownsCursor, previousCursorVisible;
        private CursorLockMode previousCursorLock;
        private int capturedFrame;

        public Vector3 CurrentFocus => currentFocus;
        public float CurrentDistance => currentDistance;
        public bool IsFirstPerson { get; private set; }
        // Opt-in for online Ao range selection. Local cameras retain their current zoom behavior.
        public bool SuppressZoom { get; set; }

        private void Start()
        {
            if (target != null)
            {
                viewCamera = GetComponent<Camera>();
                playerInput = target.GetComponent<PlayerInputReader>();
                if (playerInput != null && playerInput.SpatialAimView == viewCamera && viewCamera != null)
                {
                    var capsule = target.GetComponent<CharacterController>();
                    eyeHeight = capsule.center.y + capsule.height * 0.5f - 0.14f;
                    thirdPersonNearClip = viewCamera.nearClipPlane;
                    bodyRenderers = target.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    previousBodyVisibility = new bool[bodyRenderers.Length];
                }
                currentFocus = DesiredFocus();
                currentDistance = requestedDistance = Mathf.Max(0.1f, offset.magnitude);
                if (allowZoom) currentDistance = requestedDistance = ClampDistance(requestedDistance);
                transform.position = CityArena.CameraPosition(target.position + Vector3.up * lookHeight,
                    currentFocus + OffsetAtDistance(currentDistance));
                LookAt(currentFocus);
            }
        }

        private void LateUpdate()
        {
            if (IsFirstPerson && (playerInput == null || !playerInput.isActiveAndEnabled)) SetFirstPerson(false);
            UpdateCursor();
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (target == null)
            {
                return;
            }

            float blend = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            if (duelFraming || allowZoom)
            {
                ReadZoom();
                if (IsFirstPerson)
                {
                    ApplyFirstPersonPose();
                    return;
                }
                Vector3 desired = DesiredFocus();
                if ((desired - currentFocus).sqrMagnitude > teleportSnapDistance * teleportSnapDistance)
                    currentFocus = desired;
                else currentFocus = Vector3.Lerp(currentFocus, desired, blend);
                currentDistance = Mathf.Lerp(currentDistance, requestedDistance, blend);
                transform.position = CityArena.CameraPosition(target.position + Vector3.up * lookHeight,
                    currentFocus + OffsetAtDistance(currentDistance));
                LookAt(currentFocus);
                return;
            }
            // Exact legacy behavior when the optional duel controls are disabled.
            transform.position = Vector3.Lerp(
                transform.position, target.position + offset, blend);
            currentFocus = target.position;
            LookAt(currentFocus);
        }

        private Vector3 DesiredFocus()
        {
            if (!duelFraming || secondaryTarget == null || !secondaryTarget.gameObject.activeInHierarchy)
                return target.position;
            Vector3 offsetToOpponent = secondaryTarget.position - target.position;
            offsetToOpponent.y = 0f;
            return target.position + Vector3.ClampMagnitude(offsetToOpponent * secondaryWeight, maximumFramingOffset);
        }

        private Vector3 OffsetAtDistance(float distance)
        {
            return offset.sqrMagnitude > 0.0001f ? offset.normalized * distance : new Vector3(0f, distance, -distance);
        }

        private float ClampDistance(float distance)
        {
            return Mathf.Clamp(distance, Mathf.Max(0.1f, minimumDistance), Mathf.Max(minimumDistance, maximumDistance));
        }

        private void ReadZoom()
        {
            if (PracticeSessionControls.BlocksInput(this) || SuppressZoom
                || (playerInput != null && playerInput.ConsumesRangeScroll)) return;
            Mouse mouse = Mouse.current;
            if (!allowZoom || mouse == null || viewCamera == null
                || (!IsFirstPerson && !viewCamera.pixelRect.Contains(mouse.position.ReadValue()))) return;
            // Support normalized notches and legacy Windows +/-120 wheel values.
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 10f) scroll /= 120f;
            scroll = Mathf.Clamp(scroll, -3f, 3f);
            if (IsFirstPerson)
            {
                if (scroll >= 0f) return;
                requestedDistance = ClampDistance(minimumDistance + Mathf.Max(0f, -scroll - 1f) * zoomStep);
                SetFirstPerson(false);
                return;
            }

            requestedDistance = ClampDistance(requestedDistance - scroll * zoomStep);
            if (scroll > 0f && requestedDistance <= minimumDistance && bodyRenderers != null
                && playerInput.isActiveAndEnabled && Application.isFocused)
                SetFirstPerson(true);
        }

        private void SetFirstPerson(bool active)
        {
            if (IsFirstPerson == active) return;
            IsFirstPerson = active;
            if (viewCamera != null) viewCamera.nearClipPlane = active ? 0.05f : thirdPersonNearClip;
            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                var body = bodyRenderers[i];
                if (body == null) continue;
                if (active) previousBodyVisibility[i] = body.forceRenderingOff;
                body.forceRenderingOff = active || previousBodyVisibility[i];
            }
            if (active)
            {
                yaw = target.eulerAngles.y;
                pitch = 0f;
            }
            else if (target != null)
            {
                currentDistance = requestedDistance;
                currentFocus = DesiredFocus();
                transform.position = CityArena.CameraPosition(target.position + Vector3.up * lookHeight,
                    currentFocus + OffsetAtDistance(currentDistance));
                LookAt(currentFocus);
            }
            UpdateCursor();
        }

        internal void ReadFirstPersonLook(Mouse mouse)
        {
            if (!IsFirstPerson) return;
            if (mouse != null && ownsCursor && Application.isFocused && Time.frameCount != capturedFrame)
            {
                Vector2 delta = mouse.delta.ReadValue() * 0.12f;
                yaw = Mathf.Repeat(yaw + delta.x, 360f);
                pitch = Mathf.Clamp(pitch - delta.y, -82f, 82f);
            }
            ApplyFirstPersonPose();
        }

        private void ApplyFirstPersonPose()
        {
            currentFocus = target.position;
            currentDistance = 0f;
            transform.SetPositionAndRotation(target.position + Vector3.up * eyeHeight, Quaternion.Euler(pitch, yaw, 0f));
        }

        private void UpdateCursor()
        {
            if (!IsFirstPerson || !Application.isFocused || PracticeSessionControls.BlocksInput(this))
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

        private void LookAt(Vector3 focus)
        {
            Vector3 direction = focus + Vector3.up * lookHeight
                - transform.position;
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }
    }
}
