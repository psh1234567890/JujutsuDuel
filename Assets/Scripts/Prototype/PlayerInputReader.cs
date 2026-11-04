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
        private Vector3 aimPoint;
        private bool spatialAim;
        private readonly RaycastHit[] aimHits = new RaycastHit[16];
        private readonly Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

        public CombatCharacter Character => character;

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            if (aerialCombat) motor.EnableAerialCombat(character);
            twoHitCombo = GetComponent<GojoTwoHitCombo>();
            blackFlash = GetComponent<BlackFlashPunch>();
            mahoraga = GetComponent<MahoragaSummon>();
            aimPoint = transform.position + transform.forward * 4f;
        }

        private void Update()
        {
            if (viewCamera == null || PracticeSessionControls.BlocksInput(this))
            {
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

            Vector3 cameraForward = Vector3.ProjectOnPlane(
                viewCamera.transform.forward, Vector3.up).normalized;
            Vector3 cameraRight = Vector3.Cross(Vector3.up, cameraForward);
            Vector3 movement = cameraRight * input.x + cameraForward * input.y;

            Mouse mouse = Mouse.current;

            if (mouse != null)
            {
                Vector2 position = mouse.position.ReadValue();

                if (viewCamera.pixelRect.Contains(position))
                {
                    ReadAim(viewCamera.ScreenPointToRay(position));
                }
            }

            if (aerialCombat)
            {
                bool descend = keyboard != null && (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed);
                var blue = aoSpell != null ? aoSpell.ActiveOrb : null;
                Vector3? blueTarget = !descend && character == CombatCharacter.Gojo && keyboard != null && keyboard.xKey.isPressed
                    && blue != null && blue.Owner == transform && blue.PersistentSecondsRemaining > 0f
                    ? blue.transform.position : null;
                motor.TickAerial(movement, aimPoint, Time.deltaTime, keyboard != null && keyboard.spaceKey.isPressed,
                    keyboard != null && keyboard.spaceKey.wasPressedThisFrame, descend, blueTarget);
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
                    || (mahoraga != null && keyboard.fKey.wasPressedThisFrame));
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
                    aoSpell.TryToggle(aimPoint, spatialAim);
                }

                if (keyboard.eKey.wasPressedThisFrame && akaSpell != null)
                {
                    akaSpell.TryToggle(aimPoint, spatialAim);
                }
            }

            if (mouse != null && viewCamera.pixelRect.Contains(mouse.position.ReadValue())
                && mouse.leftButton.wasPressedThisFrame && punchAttack != null && !sukunaTechniquePressed
                && !PracticeSessionControls.BlocksPointer(this, mouse.position.ReadValue()))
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

            if (mouse != null && blackFlash != null && mouse.rightButton.wasPressedThisFrame
                && viewCamera.pixelRect.Contains(mouse.position.ReadValue())
                && !PracticeSessionControls.BlocksPointer(this, mouse.position.ReadValue()))
            {
                blackFlash.TryFocus();
            }

            if (aimMarker != null)
            {
                aimMarker.position = aimPoint + Vector3.up * 0.025f;
            }
        }

        private void ReadAim(Ray ray)
        {
            spatialAim = aerialCombat && motor.IsAirborne;
            if (aerialCombat && TryAimAtCombatant(ray, out Vector3 targetPoint))
            {
                spatialAim = true;
                aimPoint = targetPoint;
            }
            else if (groundPlane.Raycast(ray, out float distance)) aimPoint = ray.GetPoint(distance);
        }

        private bool TryAimAtCombatant(Ray ray, out Vector3 point)
        {
            point = default;
            float closest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(ray, aimHits, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = aimHits[i];
                var target = hit.collider.GetComponentInParent<Health>();
                if (hit.distance >= closest || target == null || target.gameObject == gameObject
                    || target.IsDefeated || (!spatialAim && target.transform.position.y <= 0.12f))
                    continue;
                closest = hit.distance;
                point = hit.point;
            }
            return closest < float.PositiveInfinity;
        }
    }
}
