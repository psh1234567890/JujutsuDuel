using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace JujutsuDuel.Prototype
{
    public enum DuelOutcome
    {
        Fighting,
        Victory,
        Defeat,
        Draw
    }

    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class DuelResult : MonoBehaviour
    {
        [SerializeField] private Health playerHealth;
        [SerializeField] private Health opponentHealth;
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private TMPro.TMP_Text outcomeLabel;
        [SerializeField] private TMPro.TMP_Text detailLabel;
        [SerializeField] private TMPro.TMP_Text restartLabel;
        [SerializeField] private string playerName = "PLAYER";
        [SerializeField] private string opponentName = "DUMMY";

        public DuelOutcome Outcome { get; private set; }
        public bool IsRestarting { get; private set; }

        private GameObject backdrop;
        private TMP_Text matchCaption, healthSummary, nextHint;
        private Image accentLine, cardImage;
        private Button rematchButton, returnButton;
        private bool styled;
        private bool styledSelectionFocused;
        private static readonly Color Ink = new Color32(11, 18, 31, 247);
        private static readonly Color Paper = new Color32(239, 245, 253, 255);
        private static readonly Color Muted = new Color32(177, 190, 209, 255);

        internal string ResultHeading => outcomeLabel != null ? outcomeLabel.text : "";
        internal string ResultDetail => detailLabel != null ? detailLabel.text : "";
        internal string RemainingHealthText => healthSummary != null ? healthSummary.text : "";
        internal bool ResultVisible => resultPanel != null && resultPanel.activeSelf;
        internal bool BackdropVisible => backdrop != null && backdrop.activeSelf;

        private static RectTransform Rect(string name, Transform parent, Vector2 point, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = point;
            rect.sizeDelta = size;
            return rect;
        }

        private static void Place(TMP_Text label, Vector2 position, Vector2 size, float fontSize, Color color)
        {
            if (label == null) return;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            label.fontSize = fontSize;
            label.color = color;
            label.enableAutoSizing = false;
            label.margin = Vector4.zero;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
        }

        private TMP_Text CloneText(TMP_Text source, string name, Vector2 position, Vector2 size,
            float fontSize, Color color)
        {
            TMP_Text clone = Instantiate(source, resultPanel.transform);
            clone.name = name;
            Place(clone, position, size, fontSize, color);
            return clone;
        }

        private void Start()
        {
            BuildResultScreen();
            RefreshPresentation();
        }

        private void BuildResultScreen()
        {
            if (styled || resultPanel == null || outcomeLabel == null || detailLabel == null ||
                restartLabel == null) return;
            styled = true;
            var panel = (RectTransform)resultPanel.transform;
            var shade = Rect("Result backdrop", panel.parent, Vector2.zero, Vector2.zero);
            shade.anchorMin = Vector2.zero;
            shade.anchorMax = Vector2.one;
            shade.offsetMin = shade.offsetMax = Vector2.zero;
            shade.SetSiblingIndex(panel.GetSiblingIndex());
            var overlay = shade.gameObject.AddComponent<Image>();
            overlay.color = new Color32(1, 5, 13, 174);
            overlay.raycastTarget = true;
            backdrop = shade.gameObject;

            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(630f, 430f);
            cardImage = panel.GetComponent<Image>() ?? panel.gameObject.AddComponent<Image>();
            cardImage.color = Ink;
            cardImage.raycastTarget = true;
            var upper = Rect("Result accent line", panel, new Vector2(0f, 211f),
                new Vector2(630f, 5f));
            accentLine = upper.gameObject.AddComponent<Image>();
            accentLine.raycastTarget = false;

            matchCaption = CloneText(detailLabel, "Result overline", new Vector2(0f, 169f),
                new Vector2(590f, 30f), 18f, Muted);
            Place(outcomeLabel, new Vector2(0f, 108f), new Vector2(590f, 78f), 62f, Paper);
            outcomeLabel.fontStyle = FontStyles.Bold;
            Place(detailLabel, new Vector2(0f, 51f), new Vector2(575f, 38f), 26f, Paper);
            healthSummary = CloneText(detailLabel, "Result health summary", new Vector2(0f, 6f),
                new Vector2(590f, 32f), 19f, Muted);
            var separator = Rect("Result divider", panel, new Vector2(0f, -27f),
                new Vector2(550f, 2f));
            var separatorImage = separator.gameObject.AddComponent<Image>();
            separatorImage.color = new Color32(54, 67, 84, 255);
            separatorImage.raycastTarget = false;
            Place(restartLabel, new Vector2(0f, -59f), new Vector2(570f, 28f), 17f, Muted);

            var nav = GetComponent<LocalDuelNavigation>();
            if (nav != null)
            {
                rematchButton = nav.rematchButton;
                returnButton = nav.resultReturnButton;
            }
            ArrangeButton(rematchButton, new Vector2(-145f, -129f),
                new Color32(36, 105, 153, 255), "다시 대전  /  R");
            ArrangeButton(returnButton, new Vector2(145f, -129f),
                new Color32(48, 58, 76, 255), "캐릭터 선택");
            nextHint = CloneText(restartLabel, "Result footer", new Vector2(0f, -193f),
                new Vector2(590f, 25f), 14f, Muted);
        }

        private static void ArrangeButton(Button button, Vector2 position, Color color, string label)
        {
            if (button == null) return;
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(264f, 54f);
            var img = button.GetComponent<Image>();
            if (img != null) img.color = color;
            var text = button.GetComponentInChildren<TMP_Text>();
            if (text != null)
            {
                text.text = label;
                text.fontSize = 19f;
                text.enableAutoSizing = false;
                text.color = Paper;
            }
        }


        private void Update()
        {
            if (PracticeSessionControls.BlocksInput(this)) return;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            {
                TryRestart();
            }
        }

        public bool TryRestart()
        {
            if (!isActiveAndEnabled || Outcome == DuelOutcome.Fighting || IsRestarting)
            {
                return false;
            }

            return RestartScene();
        }

        public bool TryRestartPractice()
        {
            if (!isActiveAndEnabled || Outcome != DuelOutcome.Fighting || IsRestarting
                || !PracticeSessionControls.IsSimulationPaused(this)) return false;
            return RestartScene();
        }

        private bool RestartScene()
        {
            var scene = gameObject.scene;
            if (scene.buildIndex < 0 || !Application.CanStreamedLevelBeLoaded(scene.buildIndex))
            {
                if (restartLabel != null)
                {
                    restartLabel.text = "다시 시작할 수 없습니다";
                }

                return false;
            }

            // Recreate scene-owned state together; repeated presses cannot queue another load.
            IsRestarting = true;
            UnityEngine.AsyncOperation operation;
            try
            {
                operation = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene.buildIndex,
                    UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
            catch (System.Exception error)
            {
                IsRestarting = false;
                RefreshPresentation();
                Debug.LogWarning("Practice restart request failed: " + error.Message, this);
                return false;
            }
            if (operation == null)
            {
                IsRestarting = false;
                RefreshPresentation();
                return false;
            }

            // Only an accepted scene load may freeze the old round. A rejected
            // request must leave HP/action state playable and cannot cancel a hit.
            StopIncomingCombat();
            RefreshPresentation();
            return true;
        }

        private void StopIncomingCombat()
        {
            // Freeze both HP stores before cancellation can invoke other gameplay callbacks.
            if (playerHealth != null) playerHealth.StopReceivingDamage();
            if (opponentHealth != null) opponentHealth.StopReceivingDamage();
            if (playerHealth != null) playerHealth.GetComponent<CombatantDefeat>()?.StopCombat();
            if (opponentHealth != null && opponentHealth != playerHealth)
                opponentHealth.GetComponent<CombatantDefeat>()?.StopCombat();
        }

        private void OnEnable()
        {
            RefreshPresentation();
        }

        private void OnDisable()
        {
            if (resultPanel != null) resultPanel.SetActive(false);
            if (backdrop != null) backdrop.SetActive(false);
        }

        private void LateUpdate()
        {
            if (Outcome != DuelOutcome.Fighting || playerHealth == null || opponentHealth == null
                || playerHealth == opponentHealth || !playerHealth.isActiveAndEnabled
                || !opponentHealth.isActiveAndEnabled)
            {
                return;
            }

            bool playerDown = playerHealth.IsDefeated;
            bool opponentDown = opponentHealth.IsDefeated;
            if (!playerDown && !opponentDown)
            {
                return;
            }

            // Read both HP states after this frame's combat, before latching the first verdict.
            Outcome = playerDown && opponentDown ? DuelOutcome.Draw
                : playerDown ? DuelOutcome.Defeat : DuelOutcome.Victory;
            // Freeze HP before cancelling actions; the surviving actor keeps its remaining HP.
            StopIncomingCombat();
            RefreshPresentation();
        }

        private void RefreshPresentation()
        {
            bool visible = Outcome != DuelOutcome.Fighting;
            if (resultPanel != null) resultPanel.SetActive(visible);
            if (backdrop != null) backdrop.SetActive(visible);
            if (visible && !IsRestarting && rematchButton != null &&
                EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject != rematchButton.gameObject &&
                !styledSelectionFocused)
            {
                EventSystem.current.SetSelectedGameObject(rematchButton.gameObject);
                styledSelectionFocused = true;
            }
            if (!visible) styledSelectionFocused = false;
            if (styled)
            {
                Color accent = Outcome == DuelOutcome.Victory ? new Color32(125, 199, 255, 255)
                    : Outcome == DuelOutcome.Defeat ? new Color32(255, 133, 155, 255)
                    : new Color32(200, 190, 231, 255);
                if (accentLine != null) accentLine.color = accent;
                if (matchCaption != null)
                    matchCaption.text = Outcome switch
                    {
                        DuelOutcome.Victory => "LOCAL DUEL  /  VICTORY",
                        DuelOutcome.Defeat => "LOCAL DUEL  /  DEFEAT",
                        DuelOutcome.Draw => "LOCAL DUEL  /  DRAW",
                        _ => "LOCAL DUEL"
                    };
                if (healthSummary != null && visible)
                    healthSummary.text = "내 체력 " + (playerHealth != null ? playerHealth.CurrentHealth : 0)
                        + " / " + (playerHealth != null ? playerHealth.MaximumHealth : 0)
                        + "     ·     상대 체력 " + (opponentHealth != null ? opponentHealth.CurrentHealth : 0)
                        + " / " + (opponentHealth != null ? opponentHealth.MaximumHealth : 0);
                if (nextHint != null) nextHint.text = "다시 대전: 라운드 초기화   ·   캐릭터 선택: 메뉴로";
            }

            if (outcomeLabel != null)
            {
                outcomeLabel.text = Outcome == DuelOutcome.Victory ? "승리"
                    : Outcome == DuelOutcome.Defeat ? "패배"
                    : Outcome == DuelOutcome.Draw ? "무승부" : string.Empty;
                outcomeLabel.color = Outcome == DuelOutcome.Victory ? new Color32(125, 199, 255, 255)
                    : Outcome == DuelOutcome.Defeat ? new Color32(255, 133, 155, 255)
                    : new Color32(202, 194, 228, 255);
            }

            if (detailLabel != null)
            {
                detailLabel.text = Outcome == DuelOutcome.Victory ? KoreanGameText.Name(playerName) + " 승리"
                    : Outcome == DuelOutcome.Defeat ? KoreanGameText.Name(opponentName) + " 승리"
                    : Outcome == DuelOutcome.Draw ? "동시 전투 불능" : string.Empty;
            }

            if (restartLabel != null)
            {
                restartLabel.text = IsRestarting ? "다시 시작하는 중..."
                    : Outcome == DuelOutcome.Fighting ? string.Empty : "R 키로 다시 대전";
            }
        }
    }
}
