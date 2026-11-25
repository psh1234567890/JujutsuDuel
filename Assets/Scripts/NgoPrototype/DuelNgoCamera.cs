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
        private readonly DuelCameraJuice juice = new DuelCameraJuice();
        private float defaultFieldOfView;
        private bool previousDash;
        private DuelNgoFighter framingOpponent;
        private float nextOpponentScan;
        private Vector3? visibleOpponentPosition;

        private Vector3? NearbyOpponent(Vector3 actor)
        {
            if (!HasActiveOwner) return null;
            if (Time.unscaledTime >= nextOpponentScan)
            {
                nextOpponentScan = Time.unscaledTime + .15f;
                framingOpponent = null;
                float best = 45f * 45f;
                var players = owner.NetworkManager?.SpawnManager?.PlayerObjects;
                if (players != null)
                    foreach (var player in players)
                    {
                        if (player == null || !player.IsSpawned
                            || !player.TryGetComponent(out DuelNgoFighter candidate)
                            || candidate == owner || candidate.HealthPoints.Value <= 0
                            || candidate.Round.Value != DuelNgoFighter.RoundState.Active) continue;
                        float distance = (candidate.PresentationPosition - actor).sqrMagnitude;
                        if (distance >= best || !DuelCameraOrbit.VisibleOpponent(actor,
                            candidate.PresentationPosition)) continue;
                        best = distance;
                        framingOpponent = candidate;
                    }
            }
            return framingOpponent != null && framingOpponent.IsSpawned
                && framingOpponent.HealthPoints.Value > 0
                && framingOpponent.Round.Value == DuelNgoFighter.RoundState.Active
                && DuelCameraOrbit.VisibleOpponent(actor, framingOpponent.PresentationPosition)
                ? framingOpponent.PresentationPosition : (Vector3?)null;
        }
        internal float CinematicFieldOfView => view != null ? view.fieldOfView : 0f;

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
            follow.defaultFieldOfView = camera.fieldOfView;
            if (!Application.isBatchMode && !System.Array.Exists(System.Environment.GetCommandLineArgs(),
                arg => arg.Contains("smoke") || arg.Contains("qa")))
                DuelCameraJuice.MotionScale = Mathf.Clamp01(PlayerPrefs.GetFloat("JujutsuDuel.Local.Settings.Motion", 1f));
            follow.juice.Reset(follow.defaultFieldOfView, fighter.PresentationPosition);
            follow.previousDash = false;
            follow.framingOpponent = null;
            follow.visibleOpponentPosition = null;
            follow.nextOpponentScan = 0f;
            fighter.HealthPoints.OnValueChanged += follow.OnOwnerHealthChanged;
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
            fighter.HealthPoints.OnValueChanged -= OnOwnerHealthChanged;
            if (view != null) view.fieldOfView = defaultFieldOfView;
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
#if DEVELOPMENT_BUILD
                else if (JujutsuDuel.Diagnostics.NgoBalanceExperiment.OwnsInput(mouse)
                    || JujutsuDuel.Diagnostics.NgoAgentDuel.OwnsInput(mouse))
                    delta = mouse.delta.ReadValue();
#endif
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

        private void OnOwnerHealthChanged(int before, int after)
        {
            if (after < before) juice.Hit(before - after, true);
        }

        private void UpdateView()
        {
            Vector3 actor = owner.PresentationPosition;
            float dt = Time.unscaledDeltaTime;
            visibleOpponentPosition = NearbyOpponent(actor);
            Vector3 position = IsFirstPerson ? actor + Vector3.up * eyeHeight
                : orbit.ViewPosition(actor, requestedDistance, dt, owner.AkaStatus == AkaAimStatus.Aiming,
                    visibleOpponentPosition);
            Quaternion orientation = orbit.Orientation;
            bool dash = owner.Dashing;
            if (dash && !previousDash) juice.Dash();
            previousDash = dash;
            juice.Step(actor, orientation, dt, IsFirstPerson,
                owner.AkaStatus == AkaAimStatus.Aiming, owner.CastingDomain,
                owner.DomainActive, dash, !HasActiveOwner);
            Vector3 cameraPosition = !IsFirstPerson
                ? CityArena.CameraPosition(DuelCameraOrbit.AimOrigin(actor, orientation),
                    position + juice.PositionOffset)
                : position + juice.PositionOffset;
            transform.SetPositionAndRotation(cameraPosition,
                !IsFirstPerson && juice.Roll != 0f
                    ? orientation * Quaternion.AngleAxis(juice.Roll, Vector3.forward)
                    : orientation);
            if (view != null) view.fieldOfView = juice.FieldOfView;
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
#if DEVELOPMENT_BUILD
            if (JujutsuDuel.Diagnostics.NgoAgentDuel.Active)
            {
                ReleaseCursor();
                return;
            }
#endif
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
            if (owner != null)
            {
                owner.HealthPoints.OnValueChanged -= OnOwnerHealthChanged;
                owner = null;
            }
            if (view != null) view.fieldOfView = defaultFieldOfView;
            SetFirstPerson(false);
            ReleaseCursor();
        }

        private void DrawSummonOcclusionCue(Vector3 actor, Vector3 opponent)
        {
            var players = owner.NetworkManager?.SpawnManager?.PlayerObjects;
            if (players == null) return;
            Vector3 eye = view.transform.position;
            Vector3 chest = SummonOcclusionCue.Chest(opponent);
            foreach (var player in players)
            {
                if (player == null || !player.IsSpawned || !player.TryGetComponent(out DuelNgoFighter fighter)) continue;
                MahoragaCombat summon = fighter.VisibleSummon;
                if (summon == null || !summon.OccludesCamera(eye, chest)) continue;
                if (SummonOcclusionCue.TryLayout(view, actor, opponent, out Vector2 point))
                    SummonOcclusionCue.Draw(point, framingOpponent.Gojo, DuelGuiLanguage.Korean);
                return;
            }
        }

        private void OnGUI()
        {
            if (!HasActiveOwner || mouseReleased || view == null || Event.current.type != EventType.Repaint) return;
            if (visibleOpponentPosition.HasValue && framingOpponent != null
                && framingOpponent.IsSpawned && framingOpponent.HealthPoints.Value > 0
                && framingOpponent.Round.Value == DuelNgoFighter.RoundState.Active)
            {
                Vector3 actor = owner.PresentationPosition;
                Vector3 opponent = visibleOpponentPosition.Value;
                AerialOpponentCue.Draw(view, actor, opponent, DuelGuiLanguage.Korean);
                DrawSummonOcclusionCue(actor, opponent);
            }
            Vector2 angles = DuelCameraOrbit.NetworkAimAngles(orbit.Forward);
            Vector3 projected = DuelCameraOrbit.AimScreenPoint(view,
                DuelCameraOrbit.NetworkAimPoint(owner.PresentationPosition, angles.x, angles.y,
                    IsFirstPerson, eyeHeight));
            if (projected.z <= 0f || !view.pixelRect.Contains(projected)) return;
            Vector2 center = projected;
            center.y = Screen.height - center.y;
            GUI.DrawTexture(new Rect(center.x - 6f, center.y - 1f, 12f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(center.x - 1f, center.y - 6f, 2f, 12f), Texture2D.whiteTexture);
            CombatAimCue.Draw(view, owner.FocusWindow, owner.AkaStatus,
                owner.CastingDomain, owner.AoHoldingForAim, owner.AoReadyForAim, DuelGuiLanguage.Korean);
        }
    }
}
