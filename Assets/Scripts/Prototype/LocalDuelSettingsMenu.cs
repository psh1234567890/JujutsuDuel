using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace JujutsuDuel.Prototype
{
    // A local-duel-only settings screen. It lives under the existing pause
    // overlay and never takes ownership of the NGO multiplayer HUD.
    [DisallowMultipleComponent]
    internal sealed class LocalDuelSettingsMenu : MonoBehaviour
    {
        private const string LiveKeyPrefix = "JujutsuDuel.Local.Settings.";
        private const string TestKeyPrefix = "JujutsuDuel.Local.TestSettings.";
        private static bool PersistenceVerification =>
            Environment.GetCommandLineArgs().Any(arg =>
                arg.StartsWith("--settings-persistence-qa=", StringComparison.Ordinal));
        private static string KeyPrefix => PersistenceVerification ? TestKeyPrefix : LiveKeyPrefix;

        internal static void ClearTestPreferences()
        {
            if (!PersistenceVerification) return;
            foreach (string name in new[] { "Display", "Width", "Height", "Frame", "Quality", "Volume", "Sensitivity", "Motion" })
                PlayerPrefs.DeleteKey(TestKeyPrefix + name);
            PlayerPrefs.Save();
        }
        private static readonly FullScreenMode[] DisplayModes =
        {
            FullScreenMode.FullScreenWindow,
            FullScreenMode.ExclusiveFullScreen,
            FullScreenMode.Windowed
        };
        private static readonly string[] DisplayNames =
        {
            "테두리 없는 전체 화면",
            "독점 전체 화면",
            "창 모드"
        };
        private static readonly Color Ink = new Color32(12, 20, 34, 255);
        private static readonly Color Card = new Color32(22, 35, 54, 255);
        private static readonly Color Paper = new Color32(238, 243, 251, 255);
        private static readonly Color Muted = new Color32(177, 190, 209, 255);
        private static readonly Color Accent = new Color32(91, 167, 240, 255);

        private PracticeSessionControls controls;
        private PracticeFramePacing pacing;
        private TMP_FontAsset font;
        private GameObject guide, returnButton, page;
        private Button openButton, displayButton, resolutionButton, frameButton, qualityButton, backButton;
        private Slider volumeSlider, sensitivitySlider, motionSlider;
        private TMP_Text volumeValue, sensitivityValue, motionValue, footnote;
        private readonly List<Vector2Int> resolutions = new List<Vector2Int>();
        private int displayIndex, resolutionIndex, qualityIndex, originalQuality;
        private bool configured;
        private bool floatingSavePending;
        private float nextSaveAt;
        private bool displayCheckPending;
        private float displayCheckAt;
        private FullScreenMode requestedDisplayMode;

        internal bool IsOpen => page != null && page.activeSelf;
        internal Button OpenButton => openButton;
        internal Button BackButton => backButton;
        internal Button DisplayButton => displayButton;
        internal Button FrameButton => frameButton;
        internal Button QualityButton => qualityButton;
        internal Slider VolumeSlider => volumeSlider;
        internal Slider SensitivitySlider => sensitivitySlider;
        internal Slider MotionSlider => motionSlider;
        internal int DisplayIndex => displayIndex;
        internal int ResolutionCount => resolutions.Count;

        private static bool AutomatedRun =>
            !PersistenceVerification && (Application.isBatchMode
                || Environment.GetCommandLineArgs().Any(arg => arg.StartsWith("--", StringComparison.Ordinal)
                    && (arg.Contains("qa") || arg.Contains("smoke") || arg.Contains("test"))));

        // Apply preferences on the selection screen as well as in combat.
        // Otherwise a saved window mode would activate only after choosing a fighter.
        internal static void ApplyStartupPreferences()
        {
            if (AutomatedRun) return;
            if (QualitySettings.names.Length > 0 && PlayerPrefs.HasKey(KeyPrefix + "Quality"))
            {
                int savedQuality = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "Quality"),
                    0, QualitySettings.names.Length - 1);
                if (QualitySettings.GetQualityLevel() != savedQuality)
                    QualitySettings.SetQualityLevel(savedQuality, true);
            }

            AudioListener.volume = PlayerPrefs.HasKey(KeyPrefix + "Volume")
                ? Mathf.Clamp01(PlayerPrefs.GetFloat(KeyPrefix + "Volume")) : 1f;
            DuelCameraOrbit.SensitivityScale = PlayerPrefs.HasKey(KeyPrefix + "Sensitivity")
                ? PlayerPrefs.GetFloat(KeyPrefix + "Sensitivity") : 1f;
            DuelCameraJuice.MotionScale = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyPrefix + "Motion", 1f));

            int selected = PlayerPrefs.GetInt(KeyPrefix + "Frame", (int)PracticeFrameMode.DisplaySync);
            if (selected < 0 || selected > (int)PracticeFrameMode.Limit240)
                selected = (int)PracticeFrameMode.DisplaySync;
            var mode = (PracticeFrameMode)selected;
            QualitySettings.vSyncCount = mode == PracticeFrameMode.DisplaySync ? 1 : 0;
            Application.targetFrameRate = mode switch
            {
                PracticeFrameMode.Limit30 => 30,
                PracticeFrameMode.Limit60 => 60,
                PracticeFrameMode.Limit120 => 120,
                PracticeFrameMode.Limit144 => 144,
                PracticeFrameMode.Limit240 => 240,
                _ => -1
            };

            if (!PlayerPrefs.HasKey(KeyPrefix + "Display")) return;
            int index = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "Display"), 0, DisplayModes.Length - 1);
            var screenMode = DisplayModes[index];
            int width = screenMode == FullScreenMode.FullScreenWindow
                ? Screen.currentResolution.width : PlayerPrefs.GetInt(KeyPrefix + "Width", Screen.width);
            int height = screenMode == FullScreenMode.FullScreenWindow
                ? Screen.currentResolution.height : PlayerPrefs.GetInt(KeyPrefix + "Height", Screen.height);
            if (width < 960 || height < 600) return;
            if (Screen.width != width || Screen.height != height || Screen.fullScreenMode != screenMode)
                Screen.SetResolution(width, height, screenMode);
        }

        internal static void SaveFrameMode(PracticeFrameMode value)
        {
            if (AutomatedRun) return;
            PlayerPrefs.SetInt(KeyPrefix + "Frame", (int)value);
            PlayerPrefs.Save();
        }

        private static void SaveInt(string key, int value)
        {
            if (AutomatedRun) return;
            PlayerPrefs.SetInt(KeyPrefix + key, value);
            PlayerPrefs.Save();
        }

        private void SaveFloat(string key, float value)
        {
            if (AutomatedRun) return;
            PlayerPrefs.SetFloat(KeyPrefix + key, value);
            // Dragging a slider can produce dozens of changes every second.
            // Coalesce them into a single flush after dragging stops.
            floatingSavePending = true;
            nextSaveAt = Time.realtimeSinceStartup + .4f;
        }

        private void Update()
        {
            if (floatingSavePending && Time.realtimeSinceStartup >= nextSaveAt)
                FlushPendingSave();
            if (!displayCheckPending || Time.realtimeSinceStartup < displayCheckAt) return;
            displayCheckPending = false;
            // Unity / Windows may silently substitute borderless fullscreen for
            // an unsupported exclusive mode. Never label the fallback as applied.
            if (Screen.fullScreenMode == requestedDisplayMode) return;
            int actual = Array.IndexOf(DisplayModes, Screen.fullScreenMode);
            if (actual < 0) return;
            displayIndex = actual;
            SaveInt("Display", displayIndex);
            Refresh();
            if (footnote != null)
                footnote.text = "요청한 화면 모드를 지원하지 않아 " + DisplayNames[actual] + "로 전환됐어";
        }

        private void FlushPendingSave()
        {
            if (!floatingSavePending) return;
            floatingSavePending = false;
            PlayerPrefs.Save();
        }

        private void OnDisable() => FlushPendingSave();
        private void OnApplicationQuit() => FlushPendingSave();

        internal void Configure(PracticeSessionControls pause, GameObject pauseOverlay, Button resumeButton)
        {
            if (configured) return;
            controls = pause;
            pacing = pause.GetComponent<PracticeFramePacing>();
            guide = pauseOverlay.transform.Find("Pause Guide")?.gameObject;
            var oldFrameHint = guide?.GetComponentsInChildren<TMP_Text>(true)
                .FirstOrDefault(label => label.name == "Frame Mode Hint");
            if (oldFrameHint != null)
            {
                oldFrameHint.text = "동기화 / 30~240 FPS / 무제한";
                oldFrameHint.fontSize = 13f;
            }
            returnButton = pauseOverlay.transform.Find("Character Select")?.gameObject;
            font = resumeButton != null ? resumeButton.GetComponentInChildren<TMP_Text>(true)?.font : null;
            if (guide == null || font == null || pacing == null)
            {
                Debug.LogWarning("Local settings unavailable: pause guide, font or frame pacing missing.", this);
                enabled = false;
                return;
            }

            originalQuality = QualitySettings.GetQualityLevel();
            qualityIndex = originalQuality;
            BuildResolutions();
            displayIndex = Array.IndexOf(DisplayModes, Screen.fullScreenMode);
            if (displayIndex < 0) displayIndex = 0;
            resolutionIndex = ClosestResolution(Screen.width, Screen.height);
            BuildPage(pauseOverlay.transform);
            LoadPreferences();
            Refresh();
            configured = true;
        }

        private void LoadPreferences()
        {
            // Automated combat tests must not read or alter someone's saved
            // desktop mode, graphics quality or audio configuration.
            if (AutomatedRun) return;
            if (PlayerPrefs.HasKey(KeyPrefix + "Quality"))
            {
                qualityIndex = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "Quality"), 0, QualitySettings.names.Length - 1);
                if (QualitySettings.GetQualityLevel() != qualityIndex)
                    QualitySettings.SetQualityLevel(qualityIndex, true);
            }
            if (PlayerPrefs.HasKey(KeyPrefix + "Volume"))
                AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyPrefix + "Volume"));
            if (PlayerPrefs.HasKey(KeyPrefix + "Sensitivity"))
                DuelCameraOrbit.SensitivityScale = PlayerPrefs.GetFloat(KeyPrefix + "Sensitivity");
            DuelCameraJuice.MotionScale = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyPrefix + "Motion", 1f));
            if (PlayerPrefs.HasKey(KeyPrefix + "Frame"))
            {
                int frame = PlayerPrefs.GetInt(KeyPrefix + "Frame");
                if (frame >= 0 && frame <= (int)PracticeFrameMode.Limit240)
                    pacing.TrySetMode((PracticeFrameMode)frame);
            }
            // A quality preset may change VSync; restore the chosen frame policy.
            pacing.TrySetMode(pacing.Mode);
            if (PlayerPrefs.HasKey(KeyPrefix + "Display"))
            {
                displayIndex = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "Display"), 0, DisplayModes.Length - 1);
                if (PlayerPrefs.HasKey(KeyPrefix + "Width") && PlayerPrefs.HasKey(KeyPrefix + "Height"))
                    resolutionIndex = ClosestResolution(PlayerPrefs.GetInt(KeyPrefix + "Width"),
                        PlayerPrefs.GetInt(KeyPrefix + "Height"));
                ApplyDisplay();
            }
        }

        private void BuildResolutions()
        {
            var modes = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height))
                .Where(r => r.x >= 960 && r.y >= 600).Distinct().ToList();
            var current = new Vector2Int(Screen.width, Screen.height);
            if (!modes.Contains(current) && current.x >= 960 && current.y >= 600) modes.Add(current);
            if (modes.Count == 0) modes.Add(current);
            resolutions.AddRange(modes.OrderBy(r => (long)r.x * r.y).ThenBy(r => r.x).ThenBy(r => r.y));
        }

        private int ClosestResolution(int width, int height)
        {
            for (int i = 0; i < resolutions.Count; i++)
                if (resolutions[i].x == width && resolutions[i].y == height) return i;
            long best = long.MaxValue;
            int result = 0;
            for (int i = 0; i < resolutions.Count; i++)
            {
                long dx = resolutions[i].x - width, dy = resolutions[i].y - height;
                long distance = dx * dx + dy * dy;
                if (distance >= best) continue;
                best = distance;
                result = i;
            }
            return result;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image Image(RectTransform rect, Color color, bool raycast = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private TMP_Text Text(string name, Transform parent, Vector2 pos, Vector2 size, string value,
            float sizePt = 17f, Color? color = null, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var label = Rect(name, parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = value;
            label.fontSize = sizePt;
            label.enableAutoSizing = false;
            label.color = color ?? Paper;
            label.margin = Vector4.zero;
            label.alignment = align;
            label.raycastTarget = false;
            return label;
        }

        private Button Button(string name, Transform parent, Vector2 pos, Vector2 size,
            string label, Color background)
        {
            var rect = Rect(name, parent, pos, size);
            var image = Image(rect, background, true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color32(210, 234, 255, 255);
            colors.selectedColor = new Color32(190, 222, 255, 255);
            colors.pressedColor = new Color32(140, 190, 230, 255);
            button.colors = colors;
            Text(name + " Label", rect, Vector2.zero,
                new Vector2(size.x - 16f, size.y - 8f), label, 17f);
            return button;
        }

        private Slider Slider(string name, Transform parent, Vector2 pos, float low, float high,
            float current, Action<float> change)
        {
            var holder = Rect(name, parent, pos, new Vector2(252f, 42f));
            Image(holder, new Color(0f, 0f, 0f, 0f), true);
            var track = Rect(name + " Track", holder, Vector2.zero, new Vector2(224f, 10f));
            Image(track, new Color32(44, 56, 73, 255));
            var fill = Rect(name + " Fill", track, Vector2.zero, Vector2.zero);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            Image(fill, Accent);
            var handle = Rect(name + " Handle", holder, Vector2.zero, new Vector2(18f, 24f));
            var handleImage = Image(handle, Paper, true);
            var slider = holder.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.minValue = low;
            slider.maxValue = high;
            slider.SetValueWithoutNotify(current);
            slider.onValueChanged.AddListener(value =>
            {
                if (configured) change(value);
            });
            return slider;
        }

        private void BuildPage(Transform pauseOverlay)
        {
            var guideRect = (RectTransform)guide.transform;
            openButton = Button("Settings Button", guideRect,
                new Vector2(-0f, -210f), new Vector2(576f, 42f),
                "화면 · 음량 · 조작감도 설정", new Color32(40, 70, 103, 255));
            // The pause guide uses a top-left origin; convert from panel centre.
            var opener = (RectTransform)openButton.transform;
            opener.anchorMin = opener.anchorMax = opener.pivot = Vector2.up;
            opener.anchoredPosition = new Vector2(32f, -493f);
            openButton.onClick.AddListener(Open);

            var root = Rect("Local Settings Layer", pauseOverlay, Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            Image(root, new Color(0f, 0f, 0f, .68f), true);

            var card = Rect("Settings Card", root, Vector2.zero, new Vector2(660f, 700f));
            Image(card, Ink, true);
            var stripe = Rect("Settings Accent", card, new Vector2(0f, 348f), new Vector2(660f, 4f));
            Image(stripe, Accent);
            Text("Settings Heading", card, new Vector2(0f, 307f), new Vector2(590f, 49f),
                "환경설정", 35f);
            Text("Settings Subtitle", card, new Vector2(0f, 271f), new Vector2(590f, 24f),
                "로컬 대전 · 변경 즉시 적용", 15f, Muted);
            float[] ys = { 215f, 154f, 93f, 32f, -29f, -90f, -151f };
            string[] names =
            {
                "화면 모드", "해상도", "FPS / VSync",
                "그래픽 품질", "전체 음량", "마우스 감도", "카메라 역동성"
            };
            for (int i = 0; i < ys.Length; i++)
                Text("Settings Row " + i, card, new Vector2(-192f, ys[i]),
                    new Vector2(244f, 40f), names[i], 18f, Muted, TextAlignmentOptions.Left);

            displayButton = Button("Display Mode", card, new Vector2(142f, ys[0]), new Vector2(292f, 44f), "", Card);
            resolutionButton = Button("Resolution", card, new Vector2(142f, ys[1]), new Vector2(292f, 44f), "", Card);
            frameButton = Button("Frame Mode", card, new Vector2(142f, ys[2]), new Vector2(292f, 44f), "", Card);
            qualityButton = Button("Quality", card, new Vector2(142f, ys[3]), new Vector2(292f, 44f), "", Card);

            volumeSlider = Slider("Volume", card, new Vector2(103f, ys[4]), 0f, 1f,
                AudioListener.volume, SetVolume);
            sensitivitySlider = Slider("Sensitivity", card, new Vector2(103f, ys[5]), .4f, 2f,
                DuelCameraOrbit.SensitivityScale, SetSensitivity);
            motionSlider = Slider("Camera Motion", card, new Vector2(103f, ys[6]), 0f, 1f,
                DuelCameraJuice.MotionScale, SetMotion);
            volumeValue = Text("Volume Value", card, new Vector2(274f, ys[4]),
                new Vector2(68f, 30f), "", 16f);
            sensitivityValue = Text("Sensitivity Value", card, new Vector2(274f, ys[5]),
                new Vector2(68f, 30f), "", 16f);
            motionValue = Text("Camera Motion Value", card, new Vector2(274f, ys[6]),
                new Vector2(68f, 30f), "", 16f);

            footnote = Text("Settings Footnote", card, new Vector2(0f, -218f),
                new Vector2(590f, 29f), "", 15f, Muted);

            var reset = Button("Settings Defaults", card, new Vector2(-157f, -291f),
                new Vector2(286f, 46f), "기본값 복원", Card);
            backButton = Button("Settings Back", card, new Vector2(157f, -291f),
                new Vector2(286f, 46f), "일시정지 메뉴로", new Color32(33, 84, 123, 255));

            displayButton.onClick.AddListener(CycleDisplay);
            resolutionButton.onClick.AddListener(CycleResolution);
            frameButton.onClick.AddListener(CycleFrame);
            qualityButton.onClick.AddListener(CycleQuality);
            reset.onClick.AddListener(ResetDefaults);
            backButton.onClick.AddListener(Close);

            page = root.gameObject;
            page.SetActive(false);
        }

        internal void Open()
        {
            if (!configured || !controls.IsPaused || IsOpen) return;
            Refresh();
            guide.SetActive(false);
            if (returnButton != null) returnButton.SetActive(false);
            page.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(displayButton.gameObject);
        }

        internal void Close()
        {
            if (!IsOpen) return;
            FlushPendingSave();
            page.SetActive(false);
            guide.SetActive(true);
            if (returnButton != null) returnButton.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(openButton.gameObject);
        }

        private void CycleDisplay()
        {
            displayIndex = (displayIndex + 1) % DisplayModes.Length;
            ApplyDisplay();
            SaveInt("Display", displayIndex);
            Refresh();
        }

        private void CycleResolution()
        {
            if (DisplayModes[displayIndex] == FullScreenMode.FullScreenWindow) return;
            resolutionIndex = (resolutionIndex + 1) % resolutions.Count;
            ApplyDisplay();
            SaveInt("Width", resolutions[resolutionIndex].x);
            SaveInt("Height", resolutions[resolutionIndex].y);
            Refresh();
        }

        private void ApplyDisplay()
        {
            if (Application.isBatchMode) return;
            var mode = DisplayModes[displayIndex];
            var resolution = mode == FullScreenMode.FullScreenWindow
                ? new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height)
                : resolutions[resolutionIndex];
            if (Screen.width == resolution.x && Screen.height == resolution.y && Screen.fullScreenMode == mode)
                return;
            Screen.SetResolution(resolution.x, resolution.y, mode);
            requestedDisplayMode = mode;
            displayCheckPending = true;
            displayCheckAt = Time.realtimeSinceStartup + .8f;
        }

        private void CycleFrame()
        {
            pacing.CycleMode(); // Cycles and persists one atomic FPS/VSync policy.
            Refresh();
        }

        private void CycleQuality()
        {
            if (QualitySettings.names.Length == 0) return;
            qualityIndex = (qualityIndex + 1) % QualitySettings.names.Length;
            QualitySettings.SetQualityLevel(qualityIndex, true);
            pacing.TrySetMode(pacing.Mode); // Quality presets may change VSync.
            SaveInt("Quality", qualityIndex);
            Refresh();
        }

        private void SetVolume(float value)
        {
            AudioListener.volume = Mathf.Clamp01(value);
            SaveFloat("Volume", AudioListener.volume);
            Refresh();
        }

        private void SetSensitivity(float value)
        {
            DuelCameraOrbit.SensitivityScale = value;
            SaveFloat("Sensitivity", DuelCameraOrbit.SensitivityScale);
            Refresh();
        }

        private void SetMotion(float value)
        {
            DuelCameraJuice.MotionScale = Mathf.Clamp01(value);
            SaveFloat("Motion", DuelCameraJuice.MotionScale);
            Refresh();
        }

        private void ResetDefaults()
        {
            floatingSavePending = false;
            // Delete before changing options: Reset returns to installation defaults.
            if (!AutomatedRun)
            {
                foreach (string key in new[] { "Display", "Width", "Height", "Frame", "Quality", "Volume", "Sensitivity", "Motion" })
                    PlayerPrefs.DeleteKey(KeyPrefix + key);
                PlayerPrefs.Save();
            }
            displayIndex = 0;
            resolutionIndex = ClosestResolution(Screen.currentResolution.width, Screen.currentResolution.height);
            ApplyDisplay();
            qualityIndex = Mathf.Clamp(originalQuality, 0, QualitySettings.names.Length - 1);
            QualitySettings.SetQualityLevel(qualityIndex, true);
            pacing.TrySetMode(PracticeFrameMode.DisplaySync);
            AudioListener.volume = 1f;
            DuelCameraOrbit.SensitivityScale = 1f;
            DuelCameraJuice.MotionScale = 1f;
            Refresh();
        }

        internal void Refresh()
        {
            if (displayButton == null) return;
            displayButton.GetComponentInChildren<TMP_Text>().text = DisplayNames[displayIndex];
            var resolution = resolutions[resolutionIndex];
            resolutionButton.GetComponentInChildren<TMP_Text>().text = DisplayModes[displayIndex] == FullScreenMode.FullScreenWindow
                ? "모니터 기본 해상도"
                : $"{resolution.x} x {resolution.y}   ({resolutionIndex + 1}/{resolutions.Count})";
            resolutionButton.interactable = DisplayModes[displayIndex] != FullScreenMode.FullScreenWindow;
            frameButton.GetComponentInChildren<TMP_Text>().text = PracticeFramePacing.ModeName(pacing.Mode);
            qualityButton.GetComponentInChildren<TMP_Text>().text = QualitySettings.names.Length > 0
                ? QualitySettings.names[Mathf.Clamp(qualityIndex, 0, QualitySettings.names.Length - 1)] : "-";
            if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(AudioListener.volume);
            if (sensitivitySlider != null) sensitivitySlider.SetValueWithoutNotify(DuelCameraOrbit.SensitivityScale);
            if (motionSlider != null) motionSlider.SetValueWithoutNotify(DuelCameraJuice.MotionScale);
            if (volumeValue != null) volumeValue.text = Mathf.RoundToInt(AudioListener.volume * 100f) + "%";
            if (sensitivityValue != null) sensitivityValue.text = DuelCameraOrbit.SensitivityScale.ToString("0.00") + "x";
            if (motionValue != null) motionValue.text = Mathf.RoundToInt(DuelCameraJuice.MotionScale * 100f) + "%";
            if (footnote != null)
                footnote.text = DisplayModes[displayIndex] == FullScreenMode.FullScreenWindow
                    ? "테두리 없는 전체 화면은 모니터 해상도를 사용해"
                    : "해상도 변경은 화면 모드 전환 시 적용돼";
        }
    }
}
