using System;
using System.Collections.Generic;
using JujutsuDuel.NgoPrototype;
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
        [SerializeField] private Texture2D nightArena;
        [SerializeField] private GameObject gojoPortrait, sukunaPortrait;
        [SerializeField] private AnimationClip gojoIdle, sukunaIdle;
        [SerializeField] private Material gojoPortraitMaterial;
        public bool IsLoading { get; private set; }

        private Button gojoPractice, sukunaPractice;
        private Button localMode, onlineMode, back, language;
        private RectTransform content, title, guide;
        private TMP_Text titleStatus;
        private readonly List<(TMP_Text Label, string Korean, string English)> labels = new();
        private bool combined;
        private static bool openSelection;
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

            combined = Application.CanStreamedLevelBeLoaded(DuelNgoLobby.ArenaScene);
            CreateBackground();
            content = CreateRect("Selection content", transform, Vector2.zero, new Vector2(1120f, 660f));
            Panel("Gojo card", content, new Vector2(-276f, -14f), new Vector2(510f, 528f), new Color32(13, 23, 41, 243));
            Panel("Sukuna card", content, new Vector2(276f, -14f), new Vector2(510f, 528f), new Color32(35, 16, 32, 243));
            Panel("Gojo accent", content, new Vector2(-276f, 248f), new Vector2(510f, 4f), Blue);
            Panel("Sukuna accent", content, new Vector2(276f, 248f), new Vector2(510f, 4f), Red);

            transform.Find("Eyebrow")?.gameObject.SetActive(false);
            transform.Find("Subtitle")?.gameObject.SetActive(false);
            ExistingLabel("Title", content, 0f, 294f, 660f, 64f, 42f, Paper, "캐릭터 선택", "SELECT FIGHTER", true);
            AddPortrait(-276f, gojoPortrait, gojoIdle, gojoPortraitMaterial, Blue, true);
            AddPortrait(276f, sukunaPortrait, sukunaIdle, null, Red, false);
            NewLabel("Gojo name", content, -276f, 24f, 470f, 58f, 39f, Blue, "고죠 사토루", "SATORU GOJO", true);
            NewLabel("Sukuna name", content, 276f, 24f, 470f, 58f, 39f, Red, "료멘 스쿠나", "RYOMEN SUKUNA", true);
            NewLabel("Gojo stats", content, -276f, -27f, 470f, 30f, 19f, Paper,
                $"체력 {DuelTechniqueRecovery.GojoMaximumHealth:N0}    주력 1,000",
                $"HP {DuelTechniqueRecovery.GojoMaximumHealth:N0}    CE 1,000");
            NewLabel("Sukuna stats", content, 276f, -27f, 470f, 30f, 19f, Paper,
                $"체력 {DuelTechniqueRecovery.SukunaMaximumHealth:N0}    주력 4,000",
                $"HP {DuelTechniqueRecovery.SukunaMaximumHealth:N0}    CE 4,000");
            ExistingLabel("Gojo Kit", content, -276f, -81f, 470f, 64f, 19f, Blue,
                "Q 아오  ·  E 아카  ·  F 무라사키\nG 무량공처  ·  C 무하한",
                "Q Blue  ·  E Red  ·  F Hollow Purple\nG Unlimited Void  ·  C Infinity");
            ExistingLabel("Sukuna Kit", content, 276f, -81f, 470f, 64f, 19f, Red,
                "Q 해  ·  E 팔  ·  F 마허라\nG 복마어주자  ·  C 영역전연",
                "Q Dismantle  ·  E Cleave  ·  F Mahoraga\nG Malevolent Shrine  ·  C Domain Amplification");

            ConfigureButton(gojoButton, content, -276f, -159f, "고죠로 AI 대전", "FIGHT AS GOJO", new Color32(32, 76, 133, 255));
            ConfigureButton(sukunaButton, content, 276f, -159f, "스쿠나로 AI 대전", "FIGHT AS SUKUNA", new Color32(127, 35, 57, 255));
            gojoPractice = AddPracticeButton(gojoButton, CombatCharacter.Gojo, -276f);
            sukunaPractice = AddPracticeButton(sukunaButton, CombatCharacter.Sukuna, 276f);
            Link(gojoButton, null, sukunaButton, null, gojoPractice);
            Link(sukunaButton, gojoButton, null, null, sukunaPractice);
            Link(gojoPractice, null, sukunaPractice, gojoButton, null);
            Link(sukunaPractice, gojoPractice, null, sukunaButton, null);

            ExistingLabel("Controls", content, 0f, -300f, 1060f, 30f, 17f, Paper,
                "WASD 이동   ·   좌클릭 공격   ·   Space 상승   ·   Esc 또는 F1 조작 안내",
                "WASD move   ·   Left-click attack   ·   Space ascend   ·   Esc or F1 controls");
            ConfigureLabel(status, content, 0f, -329f, 1060f, 26f, 15f, Muted, "");
            if (combined)
            {
                BuildTitle();
                back = MenuButton("Return to title", transform, new Vector2(-482f, 292f), new Vector2(150f, 44f),
                    "‹ 메인 화면", "‹ MAIN MENU", new Color32(38, 34, 53, 255), () => ShowTitle());
                Link(gojoButton, null, sukunaButton, back, gojoPractice);
                Link(sukunaButton, gojoButton, null, back, sukunaPractice);
                Link(back, null, null, null, gojoButton);
            }
            string[] args = Environment.GetCommandLineArgs();
            if (combined && Array.Exists(args, arg => arg == "--ngo-host" || arg == "--ngo-client"
                || arg.StartsWith("--ngo-relay-", StringComparison.Ordinal)
                || arg.StartsWith("--ngo-lobby-ui-qa=", StringComparison.Ordinal)))
            {
                StartOnline();
                return;
            }
            bool localQa = Array.Exists(args, arg => arg.StartsWith("--local-duel-qa=", StringComparison.Ordinal)
                || arg.StartsWith("--settings-persistence-qa=", StringComparison.Ordinal)
                || arg.StartsWith("--simple-domain-qa=", StringComparison.Ordinal)
                || arg.StartsWith("--mahoraga-qa=", StringComparison.Ordinal)
                || arg.StartsWith("--sukuna-motion-qa=", StringComparison.Ordinal));
            if (combined && !openSelection && !localQa) ShowTitle();
            else ShowSelection();
        }

        private void CreateBackground()
        {
            if (Camera.main != null) Camera.main.backgroundColor = new Color32(9, 11, 22, 255);
            if (nightArena == null) return;
            var background = CreateRect("Night arena backdrop", transform, Vector2.zero, Vector2.zero);
            background.SetAsFirstSibling();
            background.anchorMin = Vector2.zero;
            background.anchorMax = Vector2.one;
            background.offsetMin = background.offsetMax = Vector2.zero;
            var image = background.gameObject.AddComponent<RawImage>();
            image.texture = nightArena;
            image.raycastTarget = false;
            var fit = background.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = (float)nightArena.width / nightArena.height;
        }

        private void AddPortrait(float x, GameObject model, AnimationClip idle, Material material, Color accent, bool gojo)
        {
            var box = CreateRect("Portrait", content, new Vector2(x, 148f), new Vector2(464f, 180f));
            var image = box.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.color = new Color(accent.r * .12f, accent.g * .12f, accent.b * .12f, 1f);
            box.gameObject.AddComponent<DuelMenuPortrait>().SetUp(model, idle, material, accent, gojo);
        }

        private void BuildTitle()
        {
            var dark = new Color32(17, 16, 28, 228);
            var violet = new Color32(98, 65, 168, 255);
            title = CreateRect("Main menu", transform, Vector2.zero, new Vector2(1120f, 660f));
            Panel("Title ink", title, new Vector2(-293f, 0f), new Vector2(549f, 618f), dark);
            Panel("Violet edge", title, new Vector2(-567f, 0f), new Vector2(4f, 618f), violet);
            var brand = NewLabel("Game name", title, -295f, 223f, 464f, 98f, 72f, Paper,
                "주술 결투", "JUJUTSU DUEL", true);
            brand.enableAutoSizing = true;
            brand.fontSizeMin = 50f;
            brand.fontSizeMax = 72f;
            var titleDetail = NewLabel("Game description", title, -295f, 148f, 464f, 34f, 19f,
                new Color32(194, 173, 251, 255), "도심에서 펼치는 술사 대전", "URBAN SORCERER ARENA");
            brand.alignment = titleDetail.alignment = TextAlignmentOptions.MidlineLeft;
            localMode = MenuButton("Local battle", title, new Vector2(-295f, 64f), new Vector2(464f, 60f),
                "로컬 대전  →", "LOCAL BATTLE  →", violet, ShowSelection);
            onlineMode = MenuButton("Online battle", title, new Vector2(-295f, -31f), new Vector2(464f, 60f),
                "온라인 대전  →", "ONLINE BATTLE  →", new Color32(53, 39, 85, 255), StartOnline);
            NewLabel("Local mode description", title, -295f, 19f, 464f, 27f, 16f, Muted,
                "혼자 AI와 대전하거나 기술을 연습해요", "Fight the CPU or practice solo");
            NewLabel("Online mode description", title, -295f, -76f, 464f, 27f, 16f, Muted,
                "참가 코드로 친구와 대전해요", "Invite friends with a room code");
            var controls = MenuButton("Controls", title, new Vector2(-423f, -151f), new Vector2(208f, 46f),
                "조작법", "CONTROLS", new Color32(43, 35, 63, 255), ShowGuide);
            var quit = MenuButton("Quit game", title, new Vector2(-191f, -151f), new Vector2(208f, 46f),
                "게임 종료", "QUIT", new Color32(43, 35, 63, 255), () => Application.Quit());
            language = MenuButton("Language", title, new Vector2(466f, 282f), new Vector2(180f, 46f),
                "English", "한국어", dark, () =>
                {
                    DuelGuiLanguage.SetKorean(!DuelGuiLanguage.Korean);
                    RefreshLanguage();
                });
            titleStatus = NewLabel("Loading status", title, -295f, -220f, 464f, 34f, 17f, Paper, "", "");
            Link(localMode, null, language, null, onlineMode);
            Link(onlineMode, null, language, localMode, controls);
            Link(controls, null, quit, onlineMode, null);
            Link(quit, controls, null, onlineMode, null);
            Link(language, localMode, null, null, onlineMode);

            guide = CreateRect("Controls guide", transform, Vector2.zero, new Vector2(780f, 540f));
            Panel("Guide ink", guide, Vector2.zero, guide.sizeDelta, new Color32(18, 15, 32, 250));
            Panel("Guide accent", guide, new Vector2(0f, 268f), new Vector2(780f, 4f), violet);
            NewLabel("Guide heading", guide, 0f, 204f, 700f, 68f, 40f, Paper, "기본 조작법", "HOW TO PLAY", true);
            NewLabel("Guide body", guide, 0f, 3f, 700f, 316f, 23f, Paper,
                "WASD 이동   ·   마우스 시점과 조준\nSpace 상승   ·   Alt 하강   ·   V 대시\n\n좌클릭 콤보   ·   공격 중 우클릭 주력 주입\nQ · E · F 술식   ·   C 방어   ·   G 영역전개\nR 홀드 체력 회복   ·   B 뇌 수복\n\n휠 시점 거리   ·   Alt + Enter 전체 화면 전환\n로컬 대전 중 Esc 또는 F1로 조작 안내 열기",
                "WASD move   ·   Mouse aim and camera\nSpace ascend   ·   Alt descend   ·   V dash\n\nLeft-click combo   ·   Right-click to infuse a strike\nQ · E · F techniques   ·   C defense   ·   G domain\nHold R to heal   ·   B restore technique\n\nWheel camera distance   ·   Alt + Enter fullscreen\nEsc or F1 opens the local battle controls");
            MenuButton("Close controls", guide, new Vector2(0f, -208f), new Vector2(250f, 48f),
                "메인 화면", "MAIN MENU", violet, () => ShowTitle());
        }

        private void ShowGuide()
        {
            title.gameObject.SetActive(false);
            guide.gameObject.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(guide.GetComponentInChildren<Button>().gameObject);
        }

        internal void ShowTitle()
        {
            if (!combined || IsLoading) return;
            openSelection = false;
            content.gameObject.SetActive(false);
            back.gameObject.SetActive(false);
            guide.gameObject.SetActive(false);
            title.gameObject.SetActive(true);
            RefreshLanguage();
            EventSystem.current?.SetSelectedGameObject(localMode.gameObject);
        }

        internal void ShowSelection()
        {
            openSelection = true;
            if (combined)
            {
                title.gameObject.SetActive(false);
                guide.gameObject.SetActive(false);
                back.gameObject.SetActive(true);
            }
            content.gameObject.SetActive(true);
            RefreshLanguage();
            EventSystem.current?.SetSelectedGameObject(gojoButton.gameObject);
        }

        private void StartOnline()
        {
            if (!combined || IsLoading) return;
            IsLoading = true;
            openSelection = false;
            titleStatus.text = Localize("온라인 로비를 준비하는 중…", "Opening the online lobby…");
            SceneManager.LoadSceneAsync(DuelNgoLobby.ArenaScene);
        }

        private string Localize(string korean, string english) =>
            !combined || DuelGuiLanguage.Korean ? korean : english;

        private void RefreshLanguage()
        {
            foreach (var item in labels)
                item.Label.text = Localize(item.Korean, item.English);
        }

        private Button MenuButton(string name, Transform parent, Vector2 position, Vector2 size,
            string korean, string english, Color fill, UnityEngine.Events.UnityAction click)
        {
            var rect = CreateRect(name, parent, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            NewLabel("Label", rect, 0f, 0f, size.x - 20f, size.y, 22f, Paper, korean, english, true);
            TintButton(button, fill);
            button.onClick.AddListener(click);
            return button;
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
            float fontSize, Color color, string korean, string english, bool bold = false)
        {
            var label = transform.Find(name)?.GetComponent<TMP_Text>();
            if (label == null)
            {
                NewLabel(name, parent, x, y, width, height, fontSize, color, korean, english, bold);
                return;
            }
            ConfigureLabel(label, parent, x, y, width, height, fontSize, color, korean, bold);
            labels.Add((label, korean, english));
        }

        private TMP_Text NewLabel(string name, Transform parent, float x, float y, float width, float height,
            float fontSize, Color color, string korean, string english, bool bold = false)
        {
            var label = CreateRect(name, parent, Vector2.zero, Vector2.one).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = status.font;
            ConfigureLabel(label, parent, x, y, width, height, fontSize, color, korean, bold);
            labels.Add((label, korean, english));
            return label;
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

        private void ConfigureButton(Button button, Transform parent, float x, float y, string korean, string english, Color fill)
        {
            Place((RectTransform)button.transform, parent, new Vector2(x, y), new Vector2(470f, 54f));
            var label = button.GetComponentInChildren<TMP_Text>();
            ConfigureLabel(label, button.transform, 0f, 0f, 450f, 48f, 21f, Paper, korean, true);
            labels.Add((label, korean, english));
            TintButton(button, fill);
        }

        private static void TintButton(Button button, Color fill)
        {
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

        private Button AddPracticeButton(Button source, CombatCharacter character, float x)
        {
            var button = Instantiate(source, source.transform.parent);
            button.name = character == CombatCharacter.Gojo ? "고죠 자유 연습" : "스쿠나 자유 연습";
            ConfigureButton(button, source.transform.parent, x, -224f, "자유 연습", "FREE PRACTICE", new Color32(47, 44, 67, 255));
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
            foreach (var button in new[] { gojoButton, sukunaButton, gojoPractice, sukunaPractice, back })
                if (button != null) button.interactable = false;
            if (status != null) status.text = "대전을 준비하는 중...";
            return true;
        }
    }
}
