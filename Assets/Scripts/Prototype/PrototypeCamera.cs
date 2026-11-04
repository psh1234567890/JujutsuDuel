using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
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
        private Vector3 currentFocus;
        private float currentDistance, requestedDistance;

        public Vector3 CurrentFocus => currentFocus;
        public float CurrentDistance => currentDistance;

        private void Start()
        {
            if (target != null)
            {
                viewCamera = GetComponent<Camera>();
                currentFocus = DesiredFocus();
                currentDistance = requestedDistance = Mathf.Max(0.1f, offset.magnitude);
                if (allowZoom) currentDistance = requestedDistance = ClampDistance(requestedDistance);
                transform.position = currentFocus + OffsetAtDistance(currentDistance);
                LookAt(currentFocus);
            }
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (target == null)
            {
                return;
            }

            float blend = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            if (duelFraming || allowZoom)
            {
                ReadZoom();
                Vector3 desired = DesiredFocus();
                if ((desired - currentFocus).sqrMagnitude > teleportSnapDistance * teleportSnapDistance)
                    currentFocus = desired;
                else currentFocus = Vector3.Lerp(currentFocus, desired, blend);
                currentDistance = Mathf.Lerp(currentDistance, requestedDistance, blend);
                transform.position = currentFocus + OffsetAtDistance(currentDistance);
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
            if (PracticeSessionControls.BlocksInput(this)) return;
            Mouse mouse = Mouse.current;
            if (!allowZoom || mouse == null || viewCamera == null || !viewCamera.pixelRect.Contains(mouse.position.ReadValue())) return;
            // Support normalized notches and legacy Windows +/-120 wheel values.
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 10f) scroll /= 120f;
            requestedDistance = ClampDistance(requestedDistance - Mathf.Clamp(scroll, -3f, 3f) * zoomStep);
        }

        private void LookAt(Vector3 focus)
        {
            Vector3 direction = focus + Vector3.up * lookHeight
                - transform.position;
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }
    }
}
