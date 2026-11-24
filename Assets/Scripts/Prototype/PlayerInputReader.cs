using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Prototype
{
    public enum CombatCharacter
    {
        Gojo,
        Sukuna
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerMotor))]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Transform aimMarker;
        [SerializeField] private PunchAttack punchAttack;
        [SerializeField] private HeldSpell aoSpell;
        [SerializeField] private HeldSpell akaSpell;
        [SerializeField] private MurasakiSpell murasakiSpell;
        [Tooltip("Loadout assigned by the scene. Local Duel selection loads the matching scene.")]
        [SerializeField] private CombatCharacter character;
        [SerializeField] private DismantleAttack dismantleAttack;
        [SerializeField] private CleaveAttack cleaveAttack;
        [SerializeField] private InfinityDefense infinityDefense;
        [SerializeField] private DomainAmplification domainAmplification;
        [SerializeField] private bool aerialCombat;

        private PlayerMotor motor;
        private GojoTwoHitCombo twoHitCombo;
        private BlackFlashPunch blackFlash;
        private MahoragaSummon mahoraga;
        private SimpleDomain simpleDomain;
        private DuelTechniqueRecovery recovery;
        private PrototypeCamera cameraRig;
        private DuelAimVisuals aimVisuals;
        private HeldSpell selectedRangeSpell;
        internal HeldSpell SelectedRangeSpell => RangeSelection();
        internal bool ConsumesRangeScroll => character == CombatCharacter.Gojo
            && isActiveAndEnabled && !PracticeSessionControls.BlocksInput(this)
            && RangeSelection() != null && ShiftHeld();

        private static bool ShiftHeld()
        {
            Keyboard keys = Keyboard.current;
            return keys != null && (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed);
        }

        private HeldSpell RangeSelection()
        {
            if (selectedRangeSpell != null && selectedRangeSpell.State == SpellState.Holding)
                return selectedRangeSpell;
            if (aoSpell != null && aoSpell.State == SpellState.Holding) return aoSpell;
            if (akaSpell != null && akaSpell.State == SpellState.Holding) return akaSpell;
            return null;
        }

        private Vector3 aimPoint;
        private bool spatialAim, aimOnTarget, pointerOnPlayfield;
        private readonly RaycastHit[] aimHits = new RaycastHit[16];
        private readonly Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

        public CombatCharacter Character => character;
        internal Camera SpatialAimView => aerialCombat ? viewCamera : null;
        internal bool IsFirstPerson => cameraRig != null && cameraRig.IsFirstPerson;
        private bool RearFollow => cameraRig != null && cameraRig.UsesRearFollow;
        private bool AimingAttack => punchAttack != null && punchAttack.IsAttacking
            || aoSpell != null && aoSpell.State == SpellState.Holding
            || akaSpell != null && akaSpell.State == SpellState.Holding
            || murasakiSpell != null && murasakiSpell.State == SpellState.Holding;
        internal bool ShowsAim => pointerOnPlayfield && !PracticeSessionControls.BlocksInput(this);
        internal Vector3 ResolvedAimPoint => aimPoint;
        internal Vector3 AimDirectionFrom(Vector3 origin) => SpellOrb.DirectionTo(origin, aimPoint, spatialAim, transform.forward);

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            if (aerialCombat)
            {
                motor.EnableAerialCombat(character);
            }
            twoHitCombo = GetComponent<GojoTwoHitCombo>();
            blackFlash = GetComponent<BlackFlashPunch>();
            mahoraga = GetComponent<MahoragaSummon>();
            simpleDomain = GetComponent<SimpleDomain>();
            recovery = GetComponent<DuelTechniqueRecovery>();
            if (aerialCombat && viewCamera != null) cameraRig = viewCamera.GetComponent<PrototypeCamera>();
            aimPoint = transform.position + transform.forward * 4f;
            if (aerialCombat && viewCamera != null && aimMarker != null && aimMarker.TryGetComponent(out Renderer marker)
                && marker.sharedMaterial != null)
            {
                aimVisuals = new DuelAimVisuals(transform, marker.sharedMaterial, character == CombatCharacter.Sukuna);
                marker.enabled = false;
            }
        }

        private void Update()
        {
            pointerOnPlayfield = false;
            if (viewCamera == null) return;
            if (PracticeSessionControls.BlocksInput(this))
            {
                if (!PracticeSessionControls.IsSimulationPaused(this) && (IsFirstPerson || RearFollow)
                    && TryGetComponent(out Health health) && health.CastingDomain)
                    cameraRig.ReadLook(Mouse.current, true);
                return;
            }

            Vector2 input = Vector2.zero;
            Keyboard keyboard = Keyboard.current;

            if (keyboard != null)
            {
                input.x = (keyboard.dKey.isPressed ? 1f : 0f)
                    - (keyboard.aKey.isPressed ? 1f : 0f);
                input.y = (keyboard.wKey.isPressed ? 1f : 0f)
                    - (keyboard.sKey.isPressed ? 1f : 0f);
                input = Vector2.ClampMagnitude(input, 1f);
            }

            Mouse mouse = Mouse.current;
            if (recovery != null)
            {
                recovery.SetHealing(keyboard != null && keyboard.rKey.isPressed);
                if (keyboard != null && keyboard.bKey.wasPressedThisFrame) recovery.TryRepair();
                if ((mouse != null && mouse.leftButton.wasPressedThisFrame)
                    || (keyboard != null && (keyboard.qKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame
                        || keyboard.fKey.wasPressedThisFrame || keyboard.cKey.wasPressedThisFrame
                        || keyboard.gKey.wasPressedThisFrame || keyboard.hKey.wasPressedThisFrame
                        || keyboard.vKey.wasPressedThisFrame
                        || (character == CombatCharacter.Sukuna && keyboard.nKey.wasPressedThisFrame))))
                    recovery.InterruptHealing();
            }
            bool firstPerson = IsFirstPerson;
            bool rearFollow = RearFollow;
            bool centeredAim = firstPerson || rearFollow;
            if (centeredAim)
                cameraRig.ReadLook(mouse, AimingAttack || (mouse != null && mouse.leftButton.wasPressedThisFrame)
                    || (keyboard != null && (keyboard.qKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame
                        || keyboard.fKey.wasPressedThisFrame)));
            Vector3 cameraForward = Vector3.ProjectOnPlane(
                viewCamera.transform.forward, Vector3.up).normalized;
            Vector3 cameraRight = Vector3.Cross(Vector3.up, cameraForward);
            Vector3 movement = cameraRight * input.x + cameraForward * input.y;

            if (mouse != null)
            {
                Vector2 position = centeredAim ? viewCamera.pixelRect.center : mouse.position.ReadValue();

                if (viewCamera.pixelRect.Contains(position))
                {
                    pointerOnPlayfield = centeredAim || !PracticeSessionControls.BlocksPointer(this, position);
                    Ray aimRay = rearFollow && !firstPerson ? cameraRig.ShoulderAim : viewCamera.ScreenPointToRay(position);
                    ReadAim(aimRay, firstPerson, rearFollow);
                }
            }

            if (character == CombatCharacter.Gojo && mouse != null && pointerOnPlayfield
                && ShiftHeld() && RangeSelection() is HeldSpell selected)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 10f) scroll /= 120f;
                int steps = Mathf.Clamp(Mathf.RoundToInt(scroll), -3, 3);
                if (steps != 0) selected.TryAdjustRange(steps);
            }

            if (keyboard != null && keyboard.hKey.wasPressedThisFrame && simpleDomain != null && simpleDomain.TryToggle())
                return;

            if (aerialCombat)
            {
                bool descend = keyboard != null && (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed);
                if (keyboard != null && keyboard.vKey.wasPressedThisFrame) motor.TryAerialDash(movement);
                var blue = aoSpell?.LatestLaunchedAo;
                Vector3? blueTarget = !descend && character == CombatCharacter.Gojo && keyboard != null && keyboard.xKey.isPressed
                    && blue != null && blue.Owner == transform && blue.IsLaunched
                    && (blue.IsPersistent ? blue.PersistentSecondsRemaining > 0f : true)
                    ? blue.transform.position : null;
                Vector3 facingPoint = aimPoint;
                if (rearFollow)
                    facingPoint = transform.position + Quaternion.Euler(0f, cameraRig.FacingYaw, 0f) * Vector3.forward * 100f;
                else if (firstPerson)
                {
                    if (simpleDomain == null || !simpleDomain.BlocksMovement)
                        transform.rotation = Quaternion.LookRotation(cameraForward);
                    facingPoint = transform.position + cameraForward * 100f;
                }
                motor.TickAerial(movement, facingPoint, Time.deltaTime, keyboard != null && keyboard.spaceKey.isPressed,
                    descend, blueTarget);
            }
            else
            {
                if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) motor.TryDash(movement);
                motor.Tick(movement, aimPoint, Time.deltaTime);
            }

            if (keyboard != null && keyboard.gKey.wasPressedThisFrame && LocalDuelNavigation.TryExpandDomain(this))
                return;

            if (character == CombatCharacter.Gojo && keyboard != null && keyboard.cKey.wasPressedThisFrame
                && infinityDefense != null)
            {
                infinityDefense.TryToggle();
            }
            else if (character == CombatCharacter.Sukuna && keyboard != null && keyboard.cKey.wasPressedThisFrame
                && domainAmplification != null)
            {
                domainAmplification.TryToggle();
            }

            bool sukunaTechniquePressed = character == CombatCharacter.Sukuna
                && keyboard != null && (keyboard.qKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame
                    || (mahoraga != null && (keyboard.fKey.wasPressedThisFrame || keyboard.nKey.wasPressedThisFrame)));
            if (character == CombatCharacter.Sukuna)
            {
                // Q wins a simultaneous Q/E press; neither request falls back to a punch.
                if (keyboard != null && keyboard.qKey.wasPressedThisFrame)
                {
                    if (dismantleAttack != null)
                    {
                        dismantleAttack.TryFire(aimPoint, spatialAim);
                    }
                }
                else if (keyboard != null && keyboard.eKey.wasPressedThisFrame && cleaveAttack != null)
                {
                    cleaveAttack.TryCleave();
                }
                else if (keyboard != null && keyboard.fKey.wasPressedThisFrame && mahoraga != null)
                {
                    mahoraga.TrySummon();
                }
                else if (keyboard != null && keyboard.nKey.wasPressedThisFrame && mahoraga != null)
                {
                    mahoraga.TryBorrowWheel();
                }
            }
            // A fusion press takes priority over ingredient inputs in the same frame.
            else if (keyboard != null && keyboard.fKey.wasPressedThisFrame && murasakiSpell != null)
            {
                murasakiSpell.TryToggle(aimPoint, spatialAim);
            }
            else if (keyboard != null)
            {
                if (keyboard.qKey.wasPressedThisFrame && aoSpell != null)
                {
                    if (aoSpell.TryToggle(aimPoint, spatialAim))
                        selectedRangeSpell = aoSpell;
                }

                if (keyboard.eKey.wasPressedThisFrame && akaSpell != null)
                {
                    if (akaSpell.TryToggle(aimPoint, spatialAim))
                        selectedRangeSpell = akaSpell;
                }
            }

            if (mouse != null && pointerOnPlayfield && mouse.leftButton.wasPressedThisFrame
                && punchAttack != null && !sukunaTechniquePressed)
            {
                bool empowered = keyboard != null
                    && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
                if (twoHitCombo != null && twoHitCombo.isActiveAndEnabled)
                {
                    bool hook = twoHitCombo.empoweredHook != null && keyboard != null
                        && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
                    twoHitCombo.RequestPunch(empowered || hook, hook);
                }
                else punchAttack.TryPunch(empowered);
            }

            if (mouse != null && blackFlash != null && mouse.rightButton.wasPressedThisFrame && pointerOnPlayfield)
            {
                blackFlash.TryFocus();
            }

            if (aimMarker != null)
            {
                aimMarker.position = aimPoint + Vector3.up * 0.025f;
            }
        }

        private void ReadAim(Ray ray, bool firstPerson, bool rearFollow)
        {
            spatialAim = firstPerson || rearFollow || (aerialCombat && motor.IsAirborne);
            aimOnTarget = false;
            if (aerialCombat && TryAimAtCombatant(ray, out Vector3 targetPoint))
            {
                aimOnTarget = true;
                spatialAim = true;
                aimPoint = targetPoint;
            }
            else if (firstPerson || rearFollow)
                aimPoint = ray.GetPoint(DuelCameraOrbit.AimDistance);
            else if (groundPlane.Raycast(ray, out float distance)) aimPoint = ray.GetPoint(distance);
        }

        private bool TryAimAtCombatant(Ray ray, out Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(ray, aimHits, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (FindAimHit(count, false, out point)) return true;
            if (!motor.IsAirborne) return false;

            // A small margin around the projected body helps while the camera follows vertical movement.
            count = Physics.SphereCastNonAlloc(ray, 0.30f, aimHits, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return FindAimHit(count, true, out point);
        }

        private bool FindAimHit(int count, bool assist, out Vector3 point)
        {
            point = default;
            float closest = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = aimHits[i];
                if (hit.distance >= closest || hit.transform.IsChildOf(transform)) continue;
                var target = hit.collider.GetComponentInParent<Health>();
                if (target != null && target.IsFriendlySummonOf(transform)) continue;
                closest = hit.distance;
                found = target != null && target.isActiveAndEnabled && !target.IsDefeated && !target.IsDamageStopped
                    && (spatialAim || target.transform.position.y > 0.12f);
                if (found) point = assist ? hit.collider.bounds.center : hit.point;
            }
            return found;
        }

        private void LateUpdate()
        {
            if (aimVisuals != null && viewCamera != null)
                aimVisuals.Draw(viewCamera, ShowsAim, IsFirstPerson, aimPoint, spatialAim, aimOnTarget,
                    dismantleAttack, RearFollow);
        }

        private void OnDisable() => aimVisuals?.Hide();
        private void OnDestroy() => aimVisuals?.Dispose();
    }
}
