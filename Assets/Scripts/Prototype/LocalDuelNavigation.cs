using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-300)]
    public sealed class LocalDuelNavigation : MonoBehaviour
    {
        public DuelResult duel;
        public PracticeSessionControls controls;
        public Health player, opponent;
        public Button pauseReturnButton, resultReturnButton, rematchButton;
        private static LocalDuelNavigation current;
        private int enteredFrame, armedFrame = -1;
        private bool armed;
        public bool IsLoading { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { current = null; }

        private void Start()
        {
            if (player == null || opponent == null || !player.TryGetComponent(out PlayerInputReader input)) return;
            bool gojo = input.Character == CombatCharacter.Gojo;
            foreach (var bar in GetComponentsInChildren<DummyHealthBar>(true))
            {
                if (bar.Target == player) bar.ConfigureForDuel(true, gojo);
                else if (bar.Target == opponent) bar.ConfigureForDuel(false, !gojo);
            }
            foreach (var bar in GetComponentsInChildren<CursedEnergyBar>(true)) bar.ConfigureForDuel();

            MoveHudLabel("Match Name", -22f);
            MoveHudLabel("Domain Status", -123f);
            MoveHudLabel("Black Flash Banner", -256f);
        }

        private void MoveHudLabel(string name, float y)
        {
            if (transform.Find(name) is RectTransform rect)
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
        }

        public static bool BlocksInput(Component source)
        {
            return current != null && current.isActiveAndEnabled && source != null
                && current.gameObject.scene == source.gameObject.scene
                && (current.IsLoading || !current.armed || current.armedFrame == Time.frameCount);
        }

        private void OnEnable()
        {
            current = this;
            enteredFrame = Time.frameCount;
            armed = false;
            armedFrame = -1;
            if (pauseReturnButton != null) pauseReturnButton.onClick.AddListener(ReturnToSelection);
            if (resultReturnButton != null) resultReturnButton.onClick.AddListener(ReturnToSelection);
            if (rematchButton != null) rematchButton.onClick.AddListener(Rematch);
        }

        internal static bool TryExpandDomain(PlayerInputReader source)
        {
            return current != null && current.isActiveAndEnabled && current.player != null
                && current.player.gameObject == source.gameObject
                && current.TryGetComponent(out DuelDomain domain) && domain.TryExpand();
        }

        private void Update()
        {
            // Require release of the selection click and combat keys after every
            // load. The opening click cannot become a punch in the next scene.
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            bool held = mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed);
            if (keyboard != null)
                held |= keyboard.qKey.isPressed || keyboard.eKey.isPressed || keyboard.fKey.isPressed
                    || keyboard.cKey.isPressed || keyboard.gKey.isPressed || keyboard.hKey.isPressed
                    || keyboard.spaceKey.isPressed || keyboard.rKey.isPressed || keyboard.bKey.isPressed
                    || keyboard.xKey.isPressed || keyboard.vKey.isPressed
                    || keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed
                    || keyboard.escapeKey.isPressed || keyboard.f1Key.isPressed;
            if (!armed && !held && Time.frameCount > enteredFrame)
            {
                armed = true;
                armedFrame = Time.frameCount;
            }
            bool ready = !IsLoading && duel != null && !duel.IsRestarting;
            if (pauseReturnButton != null) pauseReturnButton.interactable = ready && controls != null && controls.IsPaused;
            if (resultReturnButton != null) resultReturnButton.interactable = ready && duel.Outcome != DuelOutcome.Fighting;
            if (rematchButton != null) rematchButton.interactable = ready && duel.Outcome != DuelOutcome.Fighting;
        }

        private void ReturnToSelection() { TryReturnToSelection(); }
        private void Rematch() { if (!IsLoading && duel != null) duel.TryRestart(); }

        public bool TryReturnToSelection()
        {
            if (!isActiveAndEnabled || IsLoading || duel == null || duel.IsRestarting
                || (duel.Outcome == DuelOutcome.Fighting && (controls == null || !controls.IsPaused))
                || !Application.CanStreamedLevelBeLoaded(LocalDuelMenu.SelectionScene)) return false;
            IsLoading = true;
            try
            {
                if (SceneManager.LoadSceneAsync(LocalDuelMenu.SelectionScene, LoadSceneMode.Single) == null)
                {
                    IsLoading = false;
                    return false;
                }
            }
            catch (System.Exception error)
            {
                IsLoading = false;
                Debug.LogWarning("Local duel return failed: " + error.Message, this);
                return false;
            }
            // Reuse scene destruction for all combat state, including projectiles,
            // buffered combos and AI cooldowns. Never retain battle singletons.
            if (player != null) player.StopReceivingDamage();
            if (opponent != null) opponent.StopReceivingDamage();
            if (player != null) player.GetComponent<CombatantDefeat>()?.StopCombat();
            if (opponent != null) opponent.GetComponent<CombatantDefeat>()?.StopCombat();
            if (controls != null) controls.Resume();
            foreach (var impact in FindObjectsByType<GojoImpactFeedback>())
                if (impact.gameObject.scene == gameObject.scene) impact.CancelTransientFeedback();
            return true;
        }

        private void OnDisable()
        {
            if (pauseReturnButton != null) pauseReturnButton.onClick.RemoveListener(ReturnToSelection);
            if (resultReturnButton != null) resultReturnButton.onClick.RemoveListener(ReturnToSelection);
            if (rematchButton != null) rematchButton.onClick.RemoveListener(Rematch);
            if (current == this) current = null;
        }
    }
}
