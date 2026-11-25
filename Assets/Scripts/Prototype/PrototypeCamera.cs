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

        [SerializeField] private bool rearFollow;

        private readonly DuelCameraOrbit orbit = new DuelCameraOrbit();
        private readonly DuelCameraJuice juice = new DuelCameraJuice();
        private PlayerMotor cameraMotor;
        private DuelDomain cameraDomain;
        private Health impactOpponent;
        private MahoragaSummon playerSummon, opponentSummon;
        private float originalFieldOfView;
        internal float CinematicFieldOfView => viewCamera != null ? viewCamera.fieldOfView : 0f;
        private Health playerHealth;
        private Camera viewCamera;
        private PlayerInputReader playerInput;
        private BlackFlashPunch blackFlash;
        private HeldSpell aka, ao;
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
        internal bool UsesRearFollow => rearFollow && isActiveAndEnabled;
        internal float FacingYaw => orbit.FacingYaw;
        internal Ray ShoulderAim => DuelCameraOrbit.AimRay(target.position, orbit.Orientation, false, eyeHeight);
        // Opt-in for online Ao range selection. Local cameras retain their current zoom behavior.
        public bool SuppressZoom { get; set; }

        private void Start()
        {
            if (target != null)
            {
                viewCamera = GetComponent<Camera>();
                playerInput = target.GetComponent<PlayerInputReader>();
                playerHealth = target.GetComponent<Health>();
                if (UsesRearFollow)
                {
                    originalFieldOfView = viewCamera != null ? viewCamera.fieldOfView : 62f;
                    juice.Reset(originalFieldOfView, target.position);
                    cameraMotor = target.GetComponent<PlayerMotor>();
                    cameraDomain = target.GetComponent<DuelDomain>();
                    if (cameraMotor != null) cameraMotor.DashStarted += OnCameraDash;
                    if (playerHealth != null) playerHealth.Damaged += OnCameraDamageTaken;
                    var navigation = FindAnyObjectByType<LocalDuelNavigation>();
                    impactOpponent = navigation != null ? navigation.opponent : null;
                    playerSummon = target.GetComponent<MahoragaSummon>();
                    if (impactOpponent != null) opponentSummon = impactOpponent.GetComponent<MahoragaSummon>();
                    if (impactOpponent != null && impactOpponent != playerHealth)
                        impactOpponent.Damaged += OnCameraDamageDealt;
                    blackFlash = target.GetComponent<BlackFlashPunch>();
                    foreach (var spell in target.GetComponents<HeldSpell>())
                        if (spell.Kind == AttackKind.Aka) aka = spell;
                        else if (spell.Kind == AttackKind.Ao) ao = spell;
                }
                if (playerInput != null && playerInput.SpatialAimView == viewCamera && viewCamera != null)
                {
                    var capsule = target.GetComponent<CharacterController>();
                    eyeHeight = capsule.center.y + capsule.height * 0.5f - 0.14f;
                    thirdPersonNearClip = viewCamera.nearClipPlane;
                    bodyRenderers = target.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    previousBodyVisibility = new bool[bodyRenderers.Length];
                }
                if (UsesRearFollow)
                {
                    orbit.Reset(target.eulerAngles.y);
                    currentDistance = requestedDistance = ClampDistance(DuelCameraOrbit.DefaultDistance);
                    ApplyRearPose(0f);
                    return;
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
            if (PracticeSessionControls.IsSimulationPaused(this))
            {
                if (UsesRearFollow)
                {
                    if (IsFirstPerson) ApplyFirstPersonPose();
                    else ApplyRearPose(0f);
                    juice.Step(target.position, orbit.Orientation, 0f, IsFirstPerson,
                        false, false, false, false, true);
                    if (viewCamera != null) viewCamera.fieldOfView = juice.FieldOfView;
                }
                return;
            }
            if (target == null)
            {
                return;
            }

            float blend = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            if (UsesRearFollow)
            {
                if (Application.isFocused && !PracticeSessionControls.BlocksInput(this)
                    && Keyboard.current?.f4Key.wasPressedThisFrame == true)
                    orbit.ClassicFraming = !orbit.ClassicFraming;
                ReadZoom();
                if (IsFirstPerson) ApplyFirstPersonPose();
                else
                {
                    currentDistance = Mathf.Lerp(currentDistance, requestedDistance, blend);
                    ApplyRearPose(Time.deltaTime);
                }
                ApplyCinematicPose(Time.unscaledDeltaTime);
                return;
            }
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

        private void OnCameraDash() => juice.Dash();

        private void OnCameraDamageTaken(DamageResult result)
        {
            if (result.Applied) juice.Hit(result.ActualDamage, true);
        }

        private void OnCameraDamageDealt(DamageResult result)
        {
            if (result.Applied && result.Attack.Attacker == target)
                juice.Hit(result.ActualDamage, false);
        }

        private void ApplyCinematicPose(float dt)
        {
            if (viewCamera == null || target == null) return;
            bool aiming = aka != null && aka.AkaStatus == AkaAimStatus.Aiming;
            juice.Step(target.position, orbit.Orientation, dt, IsFirstPerson, aiming,
                cameraDomain != null && cameraDomain.IsCasting,
                cameraDomain != null && cameraDomain.IsActive,
                cameraMotor != null && cameraMotor.IsDashing, false);
            viewCamera.fieldOfView = juice.FieldOfView;
            Vector3 offset = juice.PositionOffset;
            transform.position = !IsFirstPerson
                ? CityArena.CameraPosition(DuelCameraOrbit.AimOrigin(target.position, orbit.Orientation),
                    transform.position + offset)
                : transform.position + offset;
            if (!IsFirstPerson && juice.Roll != 0f)
                transform.rotation *= Quaternion.AngleAxis(juice.Roll, Vector3.forward);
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
            if (UsesRearFollow)
            {
                if (!active) currentDistance = requestedDistance;
                UpdateCursor();
                return;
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

        internal void ReadLook(Mouse mouse, bool aiming)
        {
            if (!UsesRearFollow)
            {
                ReadFirstPersonLook(mouse);
                return;
            }
            Vector2 delta = mouse != null && ownsCursor && Application.isFocused && Time.frameCount != capturedFrame
                ? mouse.delta.ReadValue() : Vector2.zero;
            orbit.Step(target.eulerAngles.y, delta, IsFirstPerson, aiming, Time.unscaledDeltaTime, Time.unscaledTime);
            if (IsFirstPerson) ApplyFirstPersonPose();
            else ApplyRearPose(0f);
        }

        private void ApplyRearPose(float dt)
        {
            currentFocus = target.position;
            Vector3? opponent = null;
            if (dt > 0f && impactOpponent != null && impactOpponent.isActiveAndEnabled
                && !impactOpponent.IsDefeated
                && DuelCameraOrbit.VisibleOpponent(currentFocus, impactOpponent.transform.position))
                opponent = impactOpponent.transform.position;
            transform.SetPositionAndRotation(orbit.ViewPosition(currentFocus, currentDistance, dt,
                aka?.AkaStatus == AkaAimStatus.Aiming, opponent), orbit.Orientation);
        }

        private void ReadFirstPersonLook(Mouse mouse)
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
            transform.SetPositionAndRotation(target.position + Vector3.up * eyeHeight,
                UsesRearFollow ? orbit.Orientation : Quaternion.Euler(pitch, yaw, 0f));
        }

        private void UpdateCursor()
        {
            bool followsLivePlayer = UsesRearFollow && playerInput != null && playerInput.isActiveAndEnabled
                && playerHealth != null && !playerHealth.IsDefeated;
            if (!(IsFirstPerson || followsLivePlayer) || !Application.isFocused || PracticeSessionControls.BlocksInput(this))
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

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || viewCamera == null || !UsesRearFollow
                || playerHealth == null || playerHealth.IsDefeated || playerHealth.IsDamageStopped
                || PracticeSessionControls.BlocksInput(this)) return;
            CombatAimCue.Draw(viewCamera, blackFlash != null && blackFlash.FocusWindow, aka?.AkaStatus ?? AkaAimStatus.None,
                cameraDomain?.IsCasting == true, ao?.State == SpellState.Holding && !DuelTechniqueRecovery.BlocksInnate(ao),
                ao?.ReadyToRelease == true);
            if (target == null || impactOpponent == null || !impactOpponent.isActiveAndEnabled
                || impactOpponent.IsDefeated) return;

            Vector3 actor = target.position;
            Vector3 opponent = impactOpponent.transform.position;
            AerialOpponentCue.Draw(viewCamera, actor, opponent);
            Vector3 eye = viewCamera.transform.position;
            Vector3 chest = SummonOcclusionCue.Chest(opponent);
            if ((playerSummon?.Active != null && playerSummon.Active.OccludesCamera(eye, chest)
                    || opponentSummon?.Active != null && opponentSummon.Active.OccludesCamera(eye, chest))
                && SummonOcclusionCue.TryLayout(viewCamera, actor, opponent, out Vector2 point))
                SummonOcclusionCue.Draw(point, playerInput.Character != CombatCharacter.Gojo);
        }

        private void OnDisable()
        {
            if (cameraMotor != null) cameraMotor.DashStarted -= OnCameraDash;
            if (playerHealth != null) playerHealth.Damaged -= OnCameraDamageTaken;
            if (impactOpponent != null && impactOpponent != playerHealth)
                impactOpponent.Damaged -= OnCameraDamageDealt;
            if (viewCamera != null && UsesRearFollow)
                viewCamera.fieldOfView = originalFieldOfView;
            SetFirstPerson(false);
            ReleaseCursor();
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
