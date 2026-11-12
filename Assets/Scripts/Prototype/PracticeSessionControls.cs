using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Prototype
{
    // Opt-in on the current practice scene. Older scenes have no controller and
    // keep their input behavior. A pause preserves the current combat state.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)]
    public sealed class PracticeSessionControls : MonoBehaviour
    {
        [SerializeField] private DuelResult duel;
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private UnityEngine.UI.Button helpButton;
        [SerializeField] private UnityEngine.UI.Button resumeButton;
        [SerializeField] private UnityEngine.UI.Button restartButton;
        [SerializeField] private HeldSpell ao;
        [SerializeField] private HeldSpell aka;
        [SerializeField] private MurasakiSpell fusion;
        [SerializeField] private TMP_Text aoStatus;
        [SerializeField] private TMP_Text akaStatus;
        [SerializeField] private TMP_Text fusionStatus;
        [SerializeField] private TMP_Text punchHint;
        [SerializeField] private CombatCharacter character;
        [SerializeField] private DomainAmplification amplification;
        [SerializeField] private MahoragaSummon mahoraga;

        private static PracticeSessionControls current;
        private float savedTimeScale;
        private bool savedAudioPause, ownsPause;
        private int resumeFrame = -1;
        private SpellState lastAo = (SpellState)(-1), lastAka = (SpellState)(-1), lastFusion = (SpellState)(-1);
        private float lastAoRange = -1f, lastAkaRange = -1f;
        private HeldSpell lastSelectedRange;
        private bool duelMatch, lastAkaReady;

        public bool IsPaused => ownsPause;
        public GameObject PausePanel => pausePanel;
        public UnityEngine.UI.Button ResumeButton => resumeButton;
        public UnityEngine.UI.Button RestartButton => restartButton;

        public static bool BlocksInput(Component source)
        {
            if (LocalDuelNavigation.BlocksInput(source)) return true;
            if (source != null && source.TryGetComponent(out Health actor) && actor.ActionsLocked) return true;
            return current != null && current.isActiveAndEnabled && source != null
                && current.gameObject.scene == source.gameObject.scene
                && (current.ownsPause || current.resumeFrame == Time.frameCount);
        }

        public static bool IsSimulationPaused(Component source)
        {
            return current != null && current.isActiveAndEnabled && current.ownsPause && source != null
                && current.gameObject.scene == source.gameObject.scene;
        }

        public static bool BlocksPointer(Component source, Vector2 screenPosition)
        {
            // A click on the guide button is UI, not a punch. Test the actual
            // rectangle rather than last frame's EventSystem pointer cache.
            return current != null && current.isActiveAndEnabled && source != null
                && current.gameObject.scene == source.gameObject.scene
                && current.helpButton != null && current.helpButton.isActiveAndEnabled
                && current.helpButton.interactable
                && RectTransformUtility.RectangleContainsScreenPoint(
                    current.helpButton.GetComponent<RectTransform>(), screenPosition);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            current = null;
        }

        private void OnEnable()
        {
            if (current != null && current != this)
            {
                Debug.LogError("A practice session already owns the pause controls.", this);
                enabled = false;
                return;
            }
            current = this;
            duelMatch = GetComponent<LocalDuelNavigation>() != null;
            if (pausePanel != null) pausePanel.SetActive(false);
            if (helpButton != null) helpButton.onClick.AddListener(TogglePause);
            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (restartButton != null) restartButton.onClick.AddListener(RestartPractice);
            lastAo = lastAka = lastFusion = (SpellState)(-1);
            RefreshSpellStatus();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.f1Key.wasPressedThisFrame))
                TogglePause();
        }

        private void LateUpdate()
        {
            // An externally triggered KO must not leave the result screen paused.
            if (ownsPause && duel != null && duel.Outcome != DuelOutcome.Fighting) TrySetPaused(false);
            if (helpButton != null) helpButton.interactable = duel == null
                || (duel.Outcome == DuelOutcome.Fighting && !duel.IsRestarting);
            if (resumeButton != null) resumeButton.interactable = duel == null || !duel.IsRestarting;
            if (restartButton != null) restartButton.interactable = ownsPause && duel != null
                && duel.Outcome == DuelOutcome.Fighting && !duel.IsRestarting;
            RefreshSpellStatus();
        }

        public void TogglePause()
        {
            TrySetPaused(!ownsPause);
        }

        public void Resume()
        {
            TrySetPaused(false);
        }

        private void RestartPractice()
        {
            if (duel != null) duel.TryRestartPractice();
        }

        public bool TrySetPaused(bool paused)
        {
            if (!isActiveAndEnabled || paused == ownsPause || (duel != null && duel.IsRestarting)
                || (paused && duel != null && duel.Outcome != DuelOutcome.Fighting)) return false;

            if (paused)
            {
                // Finish this scene's temporary hit-stop before taking ownership.
                // Otherwise resuming during its 0.08 time scale could keep combat slow.
                foreach (var impact in FindObjectsByType<GojoImpactFeedback>())
                    if (impact.gameObject.scene == gameObject.scene) impact.CancelTransientFeedback();
                savedTimeScale = Time.timeScale;
                savedAudioPause = AudioListener.pause;
                ownsPause = true;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                if (pausePanel != null) pausePanel.SetActive(true);
            }
            else
            {
                ReleasePause();
                // A Resume button click / Esc+Q must not also punch or cast in
                // the same input frame. Already-held keys require no new action.
                resumeFrame = Time.frameCount;
            }
            return true;
        }

        private void ReleasePause()
        {
            if (ownsPause)
            {
                // Do not overwrite another system's explicit time/audio change.
                if (Mathf.Approximately(Time.timeScale, 0f)) Time.timeScale = savedTimeScale;
                if (AudioListener.pause) AudioListener.pause = savedAudioPause;
                ownsPause = false;
            }
            if (pausePanel != null) pausePanel.SetActive(false);
        }

        private void RefreshSpellStatus()
        {
            if (character == CombatCharacter.Sukuna)
            {
                if (aoStatus != null) aoStatus.text = duelMatch ? "Q  해    주력 30" : "Q  해    주력 15";
                if (akaStatus != null) akaStatus.text = duelMatch ? "E  팔    주력 50 / 근거리" : "E  팔    주력 25 / 근거리";
                if (fusionStatus != null) fusionStatus.text = amplification != null && amplification.IsActive
                    ? "C  영역전연 작동 중 / 술식 사용 불가" : mahoraga != null ? "C  영역전연" : "C  영역전연    |    F  미지정";
                if (punchHint != null) punchHint.text = PunchHint();
                return;
            }
            SpellState a = ao != null ? ao.State : SpellState.Empty;
            SpellState b = aka != null ? aka.State : SpellState.Empty;
            SpellState f = fusion != null ? fusion.State : SpellState.Empty;
            bool akaReady = aka != null && aka.ReadyToRelease;
            float aoRange = ao != null ? ao.SelectedRange : 12f;
            float akaRange = aka != null ? aka.SelectedRange : 12f;
            var selected = ao != null ? ao.GetComponent<PlayerInputReader>()?.SelectedRangeSpell : null;
            if (a == lastAo && b == lastAka && f == lastFusion
                && Mathf.Approximately(aoRange, lastAoRange) && Mathf.Approximately(akaRange, lastAkaRange)
                && selected == lastSelectedRange && akaReady == lastAkaReady) return;
            lastAo = a; lastAka = b; lastFusion = f;
            lastAoRange = aoRange; lastAkaRange = akaRange; lastSelectedRange = selected;
            lastAkaReady = akaReady;
            if (aoStatus != null) aoStatus.text = "Q  아오    " + aoRange.ToString("0") + "미터 " + StateLabel(a)
                + (a == SpellState.Holding && selected == ao ? " [Shift+휠]" : "");
            if (akaStatus != null) akaStatus.text = "E  아카    " + akaRange.ToString("0") + "미터 "
                + (b == SpellState.Holding && !akaReady ? "준비 중" : StateLabel(b))
                + (b == SpellState.Holding && selected == aka ? " [Shift+휠]" : "");
            if (fusionStatus != null)
                fusionStatus.text = "F  무라사키  " + (f != SpellState.Empty ? StateLabel(f)
                    : a == SpellState.Holding && akaReady ? "합성 가능" : "아오·아카 준비 필요");
            if (punchHint != null)
                punchHint.text = a == SpellState.Holding || b == SpellState.Holding || f == SpellState.Holding
                    ? "술식 보유 중에는 펀치 불가" : PunchHint();
        }

        private string PunchHint() => duelMatch ? "좌클릭  6연타  |  우클릭  주력 주입"
            : "왼쪽 클릭  2연타  |  Shift  강화";

        private static string StateLabel(SpellState state)
        {
            return state == SpellState.Holding ? "다시 눌러 발사"
                : state == SpellState.Flying ? "비행 중"
                : state == SpellState.Persistent ? "효과 유지 중" : "생성";
        }

        private void OnDisable()
        {
            if (helpButton != null) helpButton.onClick.RemoveListener(TogglePause);
            if (resumeButton != null) resumeButton.onClick.RemoveListener(Resume);
            if (restartButton != null) restartButton.onClick.RemoveListener(RestartPractice);
            ReleasePause();
            if (current == this) current = null;
        }
    }
}
