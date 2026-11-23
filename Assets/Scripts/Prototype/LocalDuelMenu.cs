using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class LocalDuelMenu : MonoBehaviour
    {
        public const string SelectionScene = "Assets/Scenes/LocalDuelSelect.unity";
        public const string GojoScene = "Assets/Scenes/LocalDuelGojo.unity";
        public const string SukunaScene = "Assets/Scenes/LocalDuelSukuna.unity";

        public Button gojoButton, sukunaButton;
        public TMP_Text status;
        public bool IsLoading { get; private set; }

        private Button gojoPractice, sukunaPractice;
        private static readonly Color Paper = new Color32(239, 244, 252, 255);
        private static readonly Color Muted = new Color32(171, 184, 204, 255);
        private static readonly Color Blue = new Color32(125, 199, 255, 255);
        private static readonly Color Red = new Color32(255, 158, 174, 255);

        private void Start()
        {
            LocalDuelSettingsMenu.ApplyStartupPreferences();
            if (gojoButton == null || sukunaButton == null || status == null)
                return;

            var scaler = GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280f, 720f);
                // Expand keeps the entire reference area visible at 4:3 and ultrawide.
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }

            var content = CreateRect("Selection content", transform, Vector2.zero, new Vector2(1120f, 660f));
            Panel("Gojo card", content, new Vector2(-276f, -27f), new Vector2(510f, 366f), new Color32(23, 39, 59, 255));
            Panel("Sukuna card", content, new Vector2(276f, -27f), new Vector2(510f, 366f), new Color32(51, 27, 40, 255));
            Panel("Gojo accent", content, new Vector2(-276f, 154f), new Vector2(510f, 4f), Blue);
            Panel("Sukuna accent", content, new Vector2(276f, 154f), new Vector2(510f, 4f), Red);
            if (Camera.main != null) Camera.main.backgroundColor = new Color32(10, 16, 27, 255);

            ExistingLabel("Eyebrow", content, 0f, 302f, 1060f, 25f, 16f, Muted, "JUJUTSU DUEL  /  LOCAL");
            ExistingLabel("Title", content, 0f, 258f, 1060f, 60f, 40f, Paper, "주술 결투", true);
            ExistingLabel("Subtitle", content, 0f, 209f, 1060f, 30f, 20f, Muted, "캐릭터와 플레이 방식을 선택하세요");

            NewLabel("Gojo name", content, -276f, 115f, 470f, 44f, 31f, Blue, "고죠 사토루", true);
            NewLabel("Sukuna name", content, 276f, 115f, 470f, 44f, 31f, Red, "료멘 스쿠나", true);
            NewLabel("Gojo stats", content, -276f, 65f, 470f, 32f, 21f, Paper,
                $"체력 {DuelTechniqueRecovery.GojoMaximumHealth:N0}   /   주력 1,000");
            NewLabel("Sukuna stats", content, 276f, 65f, 470f, 32f, 21f, Paper,
                $"체력 {DuelTechniqueRecovery.SukunaMaximumHealth:N0}   /   주력 4,000");
            ExistingLabel("Gojo Kit", content, -276f, -8f, 470f, 92f, 19f, Blue,
                "Q 아오  ·  E 아카  ·  F 무라사키\nC 무하한  ·  H 간이영역\nG 무량공처  ·  X 아오 추격");
            ExistingLabel("Sukuna Kit", content, 276f, -8f, 470f, 92f, 19f, Red,
                "Q 해  ·  E 팔  ·  C 영역전연\nF 마허라 소환  ·  N 법진\nG 복마어주자");

            ConfigureButton(gojoButton, content, -276f, -100f, "고죠로 AI 대전", new Color32(34, 84, 130, 255));
            ConfigureButton(sukunaButton, content, 276f, -100f, "스쿠나로 AI 대전", new Color32(127, 40, 58, 255));
            gojoPractice = AddPracticeButton(gojoButton, CombatCharacter.Gojo, "고죠 자유 연습", -276f);
            sukunaPractice = AddPracticeButton(sukunaButton, CombatCharacter.Sukuna, "스쿠나 자유 연습", 276f);
            Link(gojoButton, null, sukunaButton, null, gojoPractice);
            Link(sukunaButton, gojoButton, null, null, sukunaPractice);
            Link(gojoPractice, null, sukunaPractice, gojoButton, null);
            Link(sukunaPractice, gojoPractice, null, sukunaButton, null);

            ExistingLabel("Controls", content, 0f, -252f, 1060f, 66f, 18f, Paper,
                "WASD 이동   ·   좌클릭 6타 콤보   ·   공격 중 우클릭 주력 주입   ·   V 대시\nSpace 상승   ·   Alt 하강   ·   휠 시점 조절   ·   Esc / F1 조작 안내");
            ConfigureLabel(status, content, 0f, -306f, 1060f, 32f, 16f, Muted,
                "AI 대전: 자동으로 싸우는 상대   /   자유 연습: 고정 표적   /   F4 카메라 비교");
            EventSystem.current?.SetSelectedGameObject(gojoButton.gameObject);
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            Place(rect, parent, position, size);
            return rect;
        }

        private static void Place(RectTransform rect, Transform parent, Vector2 position, Vector2 size)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Panel(string name, Transform parent, Vector2 position, Vector2 size, Color color)
        {
            var image = CreateRect(name, parent, position, size).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private void ExistingLabel(string name, Transform parent, float x, float y, float width, float height,
            float fontSize, Color color, string value, bool bold = false)
        {
            var label = transform.Find(name)?.GetComponent<TMP_Text>();
            if (label != null) ConfigureLabel(label, parent, x, y, width, height, fontSize, color, value, bold);
            else NewLabel(name, parent, x, y, width, height, fontSize, color, value, bold);
        }

        private void NewLabel(string name, Transform parent, float x, float y, float width, float height,
            float fontSize, Color color, string value, bool bold = false)
        {
            var label = CreateRect(name, parent, Vector2.zero, Vector2.one).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = status.font;
            ConfigureLabel(label, parent, x, y, width, height, fontSize, color, value, bold);
        }

        private static void ConfigureLabel(TMP_Text label, Transform parent, float x, float y,
            float width, float height, float fontSize, Color color, string value, bool bold = false)
        {
            Place(label.rectTransform, parent, new Vector2(x, y), new Vector2(width, height));
            label.text = value;
            label.fontSize = fontSize;
            label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            label.enableAutoSizing = false;
            label.alignment = TextAlignmentOptions.Center;
            label.color = color;
            label.margin = Vector4.zero;
            label.raycastTarget = false;
        }

        private static void ConfigureButton(Button button, Transform parent, float x, float y, string caption, Color fill)
        {
            Place((RectTransform)button.transform, parent, new Vector2(x, y), new Vector2(470f, 54f));
            var label = button.GetComponentInChildren<TMP_Text>();
            ConfigureLabel(label, button.transform, 0f, 0f, 450f, 48f, 21f, Paper, caption, true);
            if (button.targetGraphic != null) button.targetGraphic.color = Color.white;
            var colors = button.colors;
            colors.normalColor = fill;
            colors.highlightedColor = Color.Lerp(fill, Color.white, .16f);
            colors.selectedColor = Color.Lerp(fill, Color.white, .26f);
            colors.pressedColor = Color.Lerp(fill, Color.black, .25f);
            colors.disabledColor = new Color32(45, 49, 60, 255);
            colors.colorMultiplier = 1f;
            button.colors = colors;
            button.transition = Selectable.Transition.ColorTint;
        }

        private Button AddPracticeButton(Button source, CombatCharacter character, string caption, float x)
        {
            var button = Instantiate(source, source.transform.parent);
            button.name = caption;
            ConfigureButton(button, source.transform.parent, x, -166f, caption, new Color32(49, 57, 76, 255));
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => TryStart(character, PracticeOpponentMode.Stationary));
            return button;
        }

        private static void Link(Button button, Button left, Button right, Button up, Button down)
        {
            button.navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnLeft = left, selectOnRight = right, selectOnUp = up, selectOnDown = down };
        }

        private void OnEnable()
        {
            if (gojoButton != null) gojoButton.onClick.AddListener(ChooseGojo);
            if (sukunaButton != null) sukunaButton.onClick.AddListener(ChooseSukuna);
        }

        private void OnDisable()
        {
            if (gojoButton != null) gojoButton.onClick.RemoveListener(ChooseGojo);
            if (sukunaButton != null) sukunaButton.onClick.RemoveListener(ChooseSukuna);
        }

        private void ChooseGojo() { TryStart(CombatCharacter.Gojo); }
        private void ChooseSukuna() { TryStart(CombatCharacter.Sukuna); }

        public bool TryStart(CombatCharacter character) => TryStart(character, PracticeOpponentMode.Sparring);

        private bool TryStart(CombatCharacter character, PracticeOpponentMode mode)
        {
            if (!isActiveAndEnabled || IsLoading
                || (character != CombatCharacter.Gojo && character != CombatCharacter.Sukuna)) return false;
            string path = character == CombatCharacter.Gojo ? GojoScene : SukunaScene;
            if (!Application.CanStreamedLevelBeLoaded(path))
            {
                if (status != null) status.text = "대전 화면을 불러올 수 없습니다";
                return false;
            }
            IsLoading = true;
            try
            {
                if (SceneManager.LoadSceneAsync(path, LoadSceneMode.Single) == null)
                {
                    IsLoading = false;
                    return false;
                }
            }
            catch (System.Exception error)
            {
                IsLoading = false;
                if (status != null) status.text = "대전을 시작하지 못했습니다";
                Debug.LogWarning("Local duel start failed: " + error.Message, this);
                return false;
            }
            PracticeOpponentOptions.SelectStartingMode(mode);
            foreach (var button in new[] { gojoButton, sukunaButton, gojoPractice, sukunaPractice })
                if (button != null) button.interactable = false;
            if (status != null) status.text = "대전을 준비하는 중...";
            return true;
        }
    }
}
