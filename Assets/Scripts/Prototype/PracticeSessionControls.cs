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
        private Health hudOwner;
        private CursedEnergy hudEnergy;
        private PunchAttack hudPunch;
        private DismantleAttack hudDismantle;
        private CleaveAttack hudCleave;
        private InfinityDefense hudInfinity;
        private DuelTechniqueRecovery hudRecovery;
        private TMP_Text defenseStatus;
        private LocalDuelSettingsMenu settingsMenu;
        internal LocalDuelSettingsMenu SettingsMenu => settingsMenu;
        private static readonly Color ReadyColor = new Color32(160, 225, 197, 255);
        private static readonly Color BusyColor = new Color32(255, 208, 133, 255);
        private static readonly Color BlockedColor = new Color32(255, 158, 174, 255);
        private static readonly Color NeutralColor = new Color32(195, 205, 223, 255);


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

        private void Start()
        {
            if (!duelMatch || !TryGetComponent(out LocalDuelNavigation nav) || nav.player == null) return;
            hudOwner = nav.player;
            hudEnergy = hudOwner.GetComponent<CursedEnergy>();
            hudPunch = hudOwner.GetComponent<PunchAttack>();
            hudDismantle = hudOwner.GetComponent<DismantleAttack>();
            hudCleave = hudOwner.GetComponent<CleaveAttack>();
            hudInfinity = hudOwner.GetComponent<InfinityDefense>();
            hudRecovery = hudOwner.GetComponent<DuelTechniqueRecovery>();
            if (punchHint != null && aoStatus != null && aoStatus.transform.parent is RectTransform panel)
            {
                panel.sizeDelta = new Vector2(340f, 145f);
                if (panel.TryGetComponent(out UnityEngine.UI.Image bg))
                {
                    bg.color = CombatVitalsStyle.Panel;
                    bg.raycastTarget = false;
                }
                if (character == CombatCharacter.Gojo)
                {
                    defenseStatus = Instantiate(aoStatus, panel);
                    defenseStatus.name = "Defense State";
                }
                int row = 0;
                foreach (var label in new[] { aoStatus, akaStatus, fusionStatus, defenseStatus, punchHint })
                {
                    if (label == null) continue;
                    var rect = label.rectTransform;
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                    rect.anchoredPosition = new Vector2(12f, -9f - row++ * 26f);
                    rect.sizeDelta = new Vector2(316f, 25f);
                    label.fontSize = 15f;
                    label.enableAutoSizing = false;
                    label.alignment = TextAlignmentOptions.Left;
                    label.raycastTarget = false;
                }
            }
            RefreshSpellStatus();
            if (pausePanel != null)
            {
                settingsMenu = gameObject.AddComponent<LocalDuelSettingsMenu>();
                settingsMenu.Configure(this, pausePanel, resumeButton);
            }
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
            if (settingsMenu != null && settingsMenu.IsOpen)
            {
                settingsMenu.Close();
                return;
            }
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
                if (resumeButton != null)
                    UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(resumeButton.gameObject);
            }
            else
            {
                if (settingsMenu != null) settingsMenu.Close();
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
            if (pausePanel != null)
            {
                var selected = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
                if (selected != null && selected.transform.IsChildOf(pausePanel.transform))
                    UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
                pausePanel.SetActive(false);
            }
        }

        private void RefreshSpellStatus()
        {
            if (duelMatch && hudOwner != null)
            {
                RefreshDuelSpellStatus();
                return;
            }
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

        private string ActionBlock()
        {
            if (duel != null && duel.Outcome != DuelOutcome.Fighting) return "대전 종료";
            if (ownsPause) return "일시정지";
            if (hudOwner.IsDefeated || hudOwner.IsDamageStopped) return "전투 중지";
            if (hudOwner.ActionsLocked) return "행동 제한";
            if (LocalDuelNavigation.BlocksInput(hudOwner)) return "준비 중";
            return null;
        }

        private string InnateBlock()
        {
            string common = ActionBlock();
            if (common != null) return common;
            if (hudRecovery != null && hudRecovery.IsBurnedOut)
                return $"술식 소진 {Mathf.CeilToInt(hudRecovery.BurnoutRemaining)}s";
            if (amplification != null && amplification.RestrictsTechniques) return "영역전연 사용 중";
            if (hudPunch != null && hudPunch.IsAttacking) return "콤보 진행 중";
            return null;
        }

        private static void Paint(TMP_Text label, string text, Color color)
        {
            if (label == null) return;
            if (label.text != text) label.text = text;
            if (label.color != color) label.color = color;
        }

        private void Blocked(TMP_Text label, string title, string reason)
            => Paint(label, title + "  |  " + reason, BlockedColor);

        private bool CostOrCooldown(TMP_Text label, string title, int cost, float cooldown)
        {
            if (hudEnergy == null) { Blocked(label, title, "사용 불가"); return true; }
            if (cooldown > 0f)
            {
                Paint(label, title + $"  |  대기 {Mathf.Ceil(cooldown * 10f) / 10f:0.0}s", BusyColor);
                return true;
            }
            if (hudEnergy.CurrentEnergy < cost)
            {
                Blocked(label, title, $"주력 부족 ({cost})");
                return true;
            }
            return false;
        }

        private void Ingredient(TMP_Text label, string title, HeldSpell spell, string block)
        {
            if (spell == null || !spell.isActiveAndEnabled) { Blocked(label, title, "미지정"); return; }
            if (block != null) { Blocked(label, title, block); return; }
            if (fusion != null && fusion.State != SpellState.Empty)
            { Blocked(label, title, "무라사키 사용 중"); return; }
            if (spell.State == SpellState.Holding)
            {
                string state = spell.ReleasePending ? "조준 중"
                    : spell.ReadyToRelease ? "발사 가능" : "영창 중";
                Paint(label, $"{title}  |  {state} / {spell.SelectedRange:0}m",
                    spell.ReadyToRelease ? ReadyColor : BusyColor);
                return;
            }
            if (spell.Chant != null && spell.Chant.HasQueuedIngredient(spell))
            { Paint(label, title + "  |  영창 예약", BusyColor); return; }
            if (!spell.CanPrepare)
            { Paint(label, title + "  |  " + StateLabel(spell.State), BusyColor); return; }
            if (CostOrCooldown(label, title, spell.CreationCost, 0f)) return;
            if (spell.Chant != null && spell.Chant.Busy)
            { Paint(label, title + "  |  다른 영창 진행 중", BusyColor); return; }
            Paint(label, title + $"  |  생성 / 주력 {spell.CreationCost}", ReadyColor);
        }

        private void RefreshDuelSpellStatus()
        {
            string block = InnateBlock();
            string action = ActionBlock();
            if (character == CombatCharacter.Gojo)
            {
                Ingredient(aoStatus, "Q  아오", ao, block);
                Ingredient(akaStatus, "E  아카", aka, block);
                const string purple = "F  무라사키";
                if (block != null) Blocked(fusionStatus, purple, block);
                else if (fusion == null || !fusion.isActiveAndEnabled) Blocked(fusionStatus, purple, "미지정");
                else if (fusion.State == SpellState.Holding)
                    Paint(fusionStatus, purple + "  |  " + (fusion.ReleasePending ? "조준 중"
                        : fusion.ReadyToRelease ? "발사 가능" : "영창 중"),
                        fusion.ReadyToRelease ? ReadyColor : BusyColor);
                else if (fusion.State != SpellState.Empty) Paint(fusionStatus, purple + "  |  " + StateLabel(fusion.State), BusyColor);
                else if (ao != null && aka != null && ao.ReadyToRelease && aka.ReadyToRelease
                    && (fusion.Chant == null || !fusion.Chant.Busy)) Paint(fusionStatus, purple + "  |  합성 가능", ReadyColor);
                else Blocked(fusionStatus, purple, "아오·아카 준비 필요");

                const string defense = "C  무하한";
                if (action != null) Blocked(defenseStatus, defense, action);
                else if (hudInfinity == null || !hudInfinity.isActiveAndEnabled) Blocked(defenseStatus, defense, "미지정");
                else if (hudInfinity.IsActive) Paint(defenseStatus, defense + "  |  작동 중 / 해제", ReadyColor);
                else if (hudRecovery != null && hudRecovery.IsBurnedOut) Blocked(defenseStatus, defense, "술식 소진");
                else if (!CostOrCooldown(defenseStatus, defense, hudInfinity.ActivationCost, hudInfinity.CooldownRemaining))
                    Paint(defenseStatus, defense + $"  |  활성화 / 주력 {hudInfinity.ActivationCost}", ReadyColor);
                bool holding = ao != null && ao.State == SpellState.Holding
                    || aka != null && aka.State == SpellState.Holding || fusion != null && fusion.State == SpellState.Holding;
                Paint(punchHint, holding ? "술식 보유 중 펀치 불가" : PunchHint(), NeutralColor);
            }
            else
            {
                const string q = "Q  해", e = "E  팔", c = "C  영역전연";
                bool cleaving = hudCleave != null && hudCleave.IsAttacking;
                if (block != null) Blocked(aoStatus, q, block);
                else if (hudDismantle == null || !hudDismantle.isActiveAndEnabled) Blocked(aoStatus, q, "미지정");
                else if (cleaving) Blocked(aoStatus, q, "팔 진행 중");
                else if (!CostOrCooldown(aoStatus, q, hudDismantle.EnergyCost, hudDismantle.CooldownRemaining))
                    Paint(aoStatus, q + $"  |  준비 / 주력 {hudDismantle.EnergyCost}", ReadyColor);
                if (block != null) Blocked(akaStatus, e, block);
                else if (hudCleave == null || !hudCleave.isActiveAndEnabled) Blocked(akaStatus, e, "미지정");
                else if (cleaving) Paint(akaStatus, e + "  |  기술 진행 중", BusyColor);
                else if (!CostOrCooldown(akaStatus, e, hudCleave.EnergyCost, hudCleave.CooldownRemaining))
                    Paint(akaStatus, e + $"  |  근거리 / 주력 {hudCleave.EnergyCost}", ReadyColor);
                if (action != null) Blocked(fusionStatus, c, action);
                else if (amplification == null || !amplification.isActiveAndEnabled) Blocked(fusionStatus, c, "미지정");
                else if (amplification.RestrictsTechniques) Paint(fusionStatus, c + "  |  작동 중 / 해제", ReadyColor);
                else if (cleaving || hudDismantle != null && hudDismantle.HasActiveShots)
                    Blocked(fusionStatus, c, "술식 진행 중");
                else if (!CostOrCooldown(fusionStatus, c, amplification.ActivationCost, 0f))
                    Paint(fusionStatus, c + "  |  활성화", ReadyColor);
                Paint(punchHint, PunchHint(), NeutralColor);
            }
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
            if (settingsMenu != null) settingsMenu.Close();
            if (helpButton != null) helpButton.onClick.RemoveListener(TogglePause);
            if (resumeButton != null) resumeButton.onClick.RemoveListener(Resume);
            if (restartButton != null) restartButton.onClick.RemoveListener(RestartPractice);
            ReleasePause();
            if (current == this) current = null;
        }
    }
}
