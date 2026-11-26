#if UNITY_EDITOR || DEVELOPMENT_BUILD || JUJUTSU_LOCAL_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Diagnostics
{
    // Explicit opt-in only. Normal Play and ordinary executable launches do not
    // create this runner, inject input, stage damage, or quit the application.
    public sealed class LocalDuelVerification : MonoBehaviour
    {
        [Serializable] public sealed class Check { public string name; public bool passed; public string detail; }
        [Serializable] public sealed class Report
        {
            public bool completed, passed;
            public int errors, framesAdvanced;
            public string scene, failure;
            public List<Check> checks;
        }
        private readonly List<Check> checks = new List<Check>();
        private DuelVerificationInput devices;
        private Keyboard keyboard => devices.TestKeyboard;
        private Mouse mouse => devices.TestMouse;
        private string output;
        private bool quit, completed, checkSukunaMotion, checkMahoraga, simpleDomainOnly, skipScreenshots;
        private bool settingsPersistence;
        private int errors, firstFrame;
        private float deadline;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallStandalone()
        {
            if (Application.isEditor) return;
            const string persistencePrefix = "--settings-persistence-qa=";
            var persistence = Environment.GetCommandLineArgs().FirstOrDefault(a =>
                a.StartsWith(persistencePrefix, StringComparison.Ordinal));
            if (persistence != null)
            {
                if (!Environment.GetCommandLineArgs().Contains("--settings-verify"))
                    LocalDuelSettingsMenu.ClearTestPreferences();
                Begin(persistence.Substring(persistencePrefix.Length), true, settingsPersistence: true);
                return;
            }
            const string simplePrefix = "--simple-domain-qa=";
            var simpleArgument = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(simplePrefix, StringComparison.Ordinal));
            if (simpleArgument != null)
            {
                Begin(simpleArgument.Substring(simplePrefix.Length), true, simpleDomainOnly: true);
                return;
            }
            const string summonPrefix = "--mahoraga-qa=";
            var summonArgument = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(summonPrefix, StringComparison.Ordinal));
            if (summonArgument != null)
            {
                Begin(summonArgument.Substring(summonPrefix.Length), true, true, true);
                return;
            }
            const string motionPrefix = "--sukuna-motion-qa=";
            var motionArgument = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(motionPrefix, StringComparison.Ordinal));
            if (motionArgument != null)
            {
                Begin(motionArgument.Substring(motionPrefix.Length), true, true);
                return;
            }
            const string prefix = "--local-duel-qa=";
            var argument = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
            if (argument != null) Begin(argument.Substring(prefix.Length), true);
        }

        public static void Begin(string path, bool quitWhenDone, bool checkSukunaMotion = false,
            bool checkMahoraga = false, bool simpleDomainOnly = false, bool settingsPersistence = false)
        {
            var host = new GameObject("Opt-in Local Duel verification");
            DontDestroyOnLoad(host);
            var runner = host.AddComponent<LocalDuelVerification>();
            runner.output = Path.GetFullPath(path);
            runner.quit = quitWhenDone;
            // Capture remains enabled by default for visual QA; opt out only for unattended functional QA.
            runner.skipScreenshots = Array.IndexOf(Environment.GetCommandLineArgs(), "--local-duel-no-screenshots") >= 0;
            if (quitWhenDone) Application.runInBackground = true;
            runner.checkSukunaMotion = checkSukunaMotion;
            runner.checkMahoraga = checkMahoraga;
            runner.simpleDomainOnly = simpleDomainOnly;
            runner.settingsPersistence = settingsPersistence;
            Directory.CreateDirectory(Path.GetDirectoryName(runner.output));
            runner.devices = new DuelVerificationInput();
            runner.firstFrame = Time.frameCount; runner.deadline = Time.realtimeSinceStartup + 90f;
            Application.logMessageReceived += runner.OnLog;
            runner.StartCoroutine(runner.Run());
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        }
        private void Update()
        {
            if (!completed && output != null && Time.realtimeSinceStartup > deadline)
            {
                StopAllCoroutines(); Finish(false, "Verification timed out; see console for the interrupted step.");
            }
        }
        private void CheckThat(string name, bool passed, object detail = null)
        {
            checks.Add(new Check { name = name, passed = passed, detail = detail?.ToString() ?? "" });
        }
        private void Input(Key[] keys = null, bool click = false, Vector2? position = null, float scroll = 0f, Vector2 delta = default)
        {
            keyboard.MakeCurrent(); mouse.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys ?? Array.Empty<Key>()));
            var state = new MouseState { position = position ?? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f),
                scroll = new Vector2(0f, scroll), delta = delta };
            if (click) state = state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, state);
        }
        private IEnumerator KeyPress(Key key)
        {
            Input(new[] { key }); yield return null; yield return null;
            Input(); yield return null; yield return null;
        }
        private IEnumerator ClickButton(UnityEngine.UI.Button button, Key[] heldKeys = null)
        {
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, button.GetComponent<RectTransform>().position);
            Input(heldKeys, position: point); yield return null; yield return null;
            Input(heldKeys, true, point); yield return null; yield return null;
            Input(heldKeys, false, point); yield return null; yield return null;
        }
        private IEnumerator WaitScene(string path)
        {
            float end = Time.realtimeSinceStartup + 12f;
            while (SceneManager.GetActiveScene().path != path && Time.realtimeSinceStartup < end) yield return null;
            CheckThat("Loaded " + Path.GetFileNameWithoutExtension(path), SceneManager.GetActiveScene().path == path);
            yield return null; yield return null;
        }
        private IEnumerator WaitReplacement(Health previous)
        {
            float end = Time.realtimeSinceStartup + 12f;
            while (previous != null && Time.realtimeSinceStartup < end) yield return null;
            CheckThat("Old round destroyed on reload", previous == null);
            yield return null; yield return null; yield return null;
        }
        private static LocalDuelNavigation Nav() { return FindAnyObjectByType<LocalDuelNavigation>(); }
        private static GojoSpellHands Hands() { return FindAnyObjectByType<GojoSpellHands>(); }
        private void QuietOpponent() { Nav().opponent.GetComponent<PracticeOpponent>().SetPassive(true); }
        private static string SpellLabel(string name) => FindObjectsByType<TMP_Text>()
            .FirstOrDefault(t => t.name == name)?.text ?? "";

        private void CheckResultView(LocalDuelNavigation nav, DuelOutcome expected,
            string expectedHeading, int expectedPlayerHp, int expectedOpponentHp)
        {
            var result = nav.duel;
            bool visible = result != null && result.Outcome == expected && result.ResultVisible;
            CheckThat(expected + " shows modal result and dimming layer",
                visible && result.BackdropVisible);
            if (!visible) return;
            CheckThat(expected + " headline uses authoritative round outcome",
                result.ResultHeading == expectedHeading && !string.IsNullOrEmpty(result.ResultDetail),
                "heading=" + result.ResultHeading + " detail=" + result.ResultDetail
                + " expected=" + expectedHeading);
            CheckThat(expected + " reports both actual remaining HP values",
                result.RemainingHealthText.Contains("내 체력 " + expectedPlayerHp + " / ")
                && result.RemainingHealthText.Contains("상대 체력 " + expectedOpponentHp + " / "),
                result.RemainingHealthText);
            Canvas.ForceUpdateCanvases();
            var panel = nav.duel.GetComponentInChildren<RectTransform>(true);
            var card = GameObject.Find("Duel Result")?.GetComponent<RectTransform>();
            var bounds = card != null ? ScreenRect(card) : default;
            CheckThat(expected + " result card fits current screen",
                card != null && bounds.xMin >= -1f && bounds.yMin >= -1f
                && bounds.xMax <= Screen.width + 1f && bounds.yMax <= Screen.height + 1f);
            CheckThat(expected + " offers the existing rematch and return actions",
                nav.rematchButton != null && nav.resultReturnButton != null
                && nav.rematchButton.interactable && nav.resultReturnButton.interactable);
        }

        private IEnumerator VerifySpecialHud()
        {
            FindAnyObjectByType<LocalDuelMenu>().gojoButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.GojoScene);
            QuietOpponent(); Input(); yield return null; yield return null; yield return null;
            var nav = Nav();
            StageAim(5f);
            var own = nav.GetComponent<DuelDomain>();
            var enemy = nav.opponent.GetComponent<DuelDomain>();
            CheckThat("Domain HUD ready cost matches game", SpellLabel("Domain Status").Contains("50"));
            bool ownStarted = false, enemyStarted = false;
            if (own.CastSeconds >= enemy.CastSeconds)
            {
                ownStarted = own.TryExpand();
                yield return new WaitForSeconds(Mathf.Max(0f, own.CastSeconds - enemy.CastSeconds));
                enemyStarted = enemy.TryExpand();
            }
            else
            {
                enemyStarted = enemy.TryExpand();
                yield return new WaitForSeconds(Mathf.Max(0f, enemy.CastSeconds - own.CastSeconds));
                ownStarted = own.TryExpand();
            }
            yield return null; yield return null;
            CheckThat("Domain HUD casting progress is visible", ownStarted && enemyStarted
                && SpellLabel("Domain Detail HUD Row 0").Contains("s"));
            float deadline = Time.realtimeSinceStartup + Mathf.Max(own.CastSeconds, enemy.CastSeconds) + 3f;
            yield return new WaitUntil(() => own.IsActive && enemy.IsActive || Time.realtimeSinceStartup >= deadline);
            yield return null; yield return null;
            bool clash = own.TryClashValues(out int barrier, out int damage);
            CheckThat("Domain HUD displays live clash and both numeric thresholds",
                clash && SpellLabel("Domain Detail HUD Row 1").Contains("/240")
                && SpellLabel("Domain Detail HUD Row 2").Contains("/200"),
                $"active {own.IsActive}/{enemy.IsActive}; barrier {barrier}; damage {damage}");
            var before = own.ActiveRemaining;
            yield return new WaitForSeconds(.2f);
            CheckThat("Domain timer decreases only with simulation", own.IsActive && own.ActiveRemaining < before);
            nav.controls.TrySetPaused(true);
            var paused = SpellLabel("Domain Detail HUD Row 0");
            yield return new WaitForSecondsRealtime(.25f);
            CheckThat("Domain HUD clock freezes during pause", paused == SpellLabel("Domain Detail HUD Row 0"));
            nav.pauseReturnButton.onClick.Invoke(); yield return WaitScene(LocalDuelMenu.SelectionScene);

            FindAnyObjectByType<LocalDuelMenu>().sukunaButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SukunaScene);
            QuietOpponent(); Input(); yield return null; yield return null; yield return null;
            nav = Nav(); StageAim(5f);
            var summon = nav.player.GetComponent<MahoragaSummon>();
            yield return KeyPress(Key.N);
            CheckThat("Borrowed wheel starts with zero added summon cost and an empty ledger",
                GameObject.Find("Mahoraga HUD").transform.Find("Status").GetComponent<TMP_Text>().text.Contains("0")
                && SpellLabel("Mahoraga Detail HUD Row 0").Contains("\uad00\uce21 \ub300\uae30"));
            summon.ObserveBorrowedAttack(AttackContext.Create(nav.opponent.transform,
                AttackKind.Ao, 1, Vector3.back));
            yield return null; yield return null;
            CheckThat("Wheel displays Blue adaptation and its own remaining time",
                SpellLabel("Mahoraga Detail HUD Row 0").Contains("\uc544\uc624 0/3")
                && SpellLabel("Mahoraga Detail HUD Row 0").Contains("s"));
            summon.ObserveBorrowedAttack(AttackContext.Create(nav.opponent.transform,
                AttackKind.Aka, 1, Vector3.back));
            yield return null; yield return null;
            CheckThat("Wheel displays concurrent Blue and Red progress",
                SpellLabel("Mahoraga Detail HUD Row 0").Contains("\uc544\uc624 0/3")
                && SpellLabel("Mahoraga Detail HUD Row 1").Contains("\uc544\uce74 0/3"));
            yield return KeyPress(Key.C);
            string frozenBlue = SpellLabel("Mahoraga Detail HUD Row 0");
            string frozenRed = SpellLabel("Mahoraga Detail HUD Row 1");
            yield return new WaitForSecondsRealtime(.25f);
            CheckThat("Amplification freezes Blue and Red in the HUD independently",
                frozenBlue.Contains("\uc77c\uc2dc \uc815\uc9c0")
                && frozenRed.Contains("\uc77c\uc2dc \uc815\uc9c0")
                && frozenBlue == SpellLabel("Mahoraga Detail HUD Row 0")
                && frozenRed == SpellLabel("Mahoraga Detail HUD Row 1"));
            yield return KeyPress(Key.C);
            yield return KeyPress(Key.F);
            CheckThat("Summoned Mahoraga inherits both wheel adaptation tracks",
                summon.Active != null
                && SpellLabel("Mahoraga Detail HUD Row 0").Contains("/400")
                && SpellLabel("Mahoraga Detail HUD Row 1").Contains("\uc544\uc624 0/3")
                && SpellLabel("Mahoraga Detail HUD Row 2").Contains("\uc544\uce74 0/3"));
            if (summon.Active != null)
            {
                summon.Active.Adaptation.Tick(MahoragaAdaptation.StageSeconds);
                yield return null; yield return null;
                CheckThat("Both independent adaptation rows advance",
                    SpellLabel("Mahoraga Detail HUD Row 1").Contains("\uc544\uc624 1/3")
                    && SpellLabel("Mahoraga Detail HUD Row 2").Contains("\uc544\uce74 1/3"));
                foreach (var kind in MahoragaAdaptation.DisplayOrder)
                    summon.Active.Adaptation.Observe(kind);
                yield return null; yield return null;
                CheckThat("All six observed adaptations appear simultaneously",
                    MahoragaAdaptation.DisplayOrder.Select((kind, index) =>
                        SpellLabel("Mahoraga Detail HUD Row " + (index + 1))
                            .Contains(MahoragaAdaptation.DisplayName(kind)))
                        .All(showing => showing));
                Canvas.ForceUpdateCanvases();
                var rect = GameObject.Find("Mahoraga HUD")?.GetComponent<RectTransform>();
                var bounds = rect != null ? ScreenRect(rect) : default;
                CheckThat("Maximum seven-row adaptation HUD stays within the screen",
                    rect != null && bounds.xMin >= -1f && bounds.yMin >= -1f
                    && bounds.xMax <= Screen.width + 1f && bounds.yMax <= Screen.height + 1f);
                CheckThat("Summoned adaptation snapshot matches six independent stages",
                    MahoragaAdaptation.DisplayOrder.All(kind =>
                        MahoragaAdaptation.UnpackProgress(summon.AdaptationSnapshot, kind,
                            out int stage, out int limit, out _)
                        && stage == summon.Active.Adaptation.StageOf(kind)
                        && limit == MahoragaAdaptation.StageLimit(kind)));
            }
            nav.controls.TrySetPaused(true);
            nav.pauseReturnButton.onClick.Invoke(); yield return WaitScene(LocalDuelMenu.SelectionScene);
        }

        private void CheckSpellLayout(CombatCharacter character)
        {
            Canvas.ForceUpdateCanvases();
            string[] names = character == CombatCharacter.Gojo
                ? new[] { "Ao State", "Aka State", "Purple State", "Defense State", "Punch Hint" }
                : new[] { "Ao State", "Aka State", "Purple State", "Punch Hint" };
            var labels = FindObjectsByType<TMP_Text>().Where(t => names.Contains(t.name)).ToArray();
            CheckThat(character + " status rows fit screen and allocated text bounds",
                labels.Length == names.Length && labels.All(t =>
                {
                    var rect = ScreenRect(t.rectTransform);
                    var size = t.rectTransform.rect.size;
                    return rect.xMin >= -1f && rect.yMin >= -1f && rect.xMax <= Screen.width + 1f
                        && rect.yMax <= Screen.height + 1f
                        && t.GetPreferredValues(t.text, size.x, 0f).y <= size.y + 2f;
                }));
        }

        private IEnumerator VerifySettingsPersistence()
        {
            bool verification = Environment.GetCommandLineArgs().Contains("--settings-verify");
            var menu = FindAnyObjectByType<LocalDuelMenu>();
            if (menu == null)
            {
                CheckThat("Persistence begins from selection", false);
                if (verification) LocalDuelSettingsMenu.ClearTestPreferences();
                yield break;
            }
            if (verification)
            {
                CheckThat("Fresh process restores preferences on selection screen",
                    Application.targetFrameRate == 60 && QualitySettings.vSyncCount == 0
                    && Mathf.Abs(AudioListener.volume - .65f) < .001f
                    && Mathf.Abs(DuelCameraOrbit.SensitivityScale - 1.4f) < .001f);
            }
            menu.gojoButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.GojoScene);
            Input(); yield return null; yield return null; yield return null;
            var nav = Nav();
            var panel = nav.controls.SettingsMenu;
            var pacing = nav.GetComponent<PracticeFramePacing>();
            CheckThat("Persistence menu and frame controller loaded",
                panel != null && pacing != null);
            if (panel == null || pacing == null)
            {
                if (verification) LocalDuelSettingsMenu.ClearTestPreferences();
                yield break;
            }
            if (!verification)
            {
                nav.controls.TrySetPaused(true);
                panel.OpenButton.onClick.Invoke();
                CheckThat("Persistence phase opened settings", panel.IsOpen);
                yield return Snapshot("settings-menu");
                // Exercise native window mode transitions without affecting
                // normal combat regression or the user's saved preferences.
                panel.DisplayButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1f);
                CheckThat("Borderless fullscreen applied",
                    Screen.fullScreenMode == FullScreenMode.FullScreenWindow && panel.DisplayIndex == 0);
                panel.DisplayButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1f);
                CheckThat("Exclusive fullscreen applies or reports native fallback",
                    Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen && panel.DisplayIndex == 1
                    || Screen.fullScreenMode == FullScreenMode.FullScreenWindow && panel.DisplayIndex == 0,
                    Screen.fullScreenMode);
                int attempts = 0;
                while (panel.DisplayIndex != 2 && attempts++ < 3)
                    panel.DisplayButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1f);
                CheckThat("Windowed mode applied after fullscreen test",
                    Screen.fullScreenMode == FullScreenMode.Windowed && panel.DisplayIndex == 2,
                    Screen.fullScreenMode);
                panel.FrameButton.onClick.Invoke();
                panel.FrameButton.onClick.Invoke();
                panel.VolumeSlider.value = .65f;
                panel.SensitivitySlider.value = 1.4f;
                panel.Close(); // Flushes the coalesced float preference writes.
                CheckThat("Persistence phase saved test-only frame and sliders",
                    PlayerPrefs.GetInt("JujutsuDuel.Local.TestSettings.Frame", -1) == (int)PracticeFrameMode.Limit60
                    && Mathf.Abs(PlayerPrefs.GetFloat("JujutsuDuel.Local.TestSettings.Volume", -1) - .65f) < .001f
                    && Mathf.Abs(PlayerPrefs.GetFloat("JujutsuDuel.Local.TestSettings.Sensitivity", -1) - 1.4f) < .001f);
                CheckThat("Persistence settings applied before process exit",
                    pacing.Mode == PracticeFrameMode.Limit60
                    && Mathf.Abs(AudioListener.volume - .65f) < .001f
                    && Mathf.Abs(DuelCameraOrbit.SensitivityScale - 1.4f) < .001f);
            }
            else
            {
                CheckThat("Fresh process restored frame policy",
                    pacing.Mode == PracticeFrameMode.Limit60
                    && Application.targetFrameRate == 60 && QualitySettings.vSyncCount == 0);
                CheckThat("Fresh process restored audio volume",
                    Mathf.Abs(AudioListener.volume - .65f) < .001f);
                CheckThat("Fresh process restored camera sensitivity",
                    Mathf.Abs(DuelCameraOrbit.SensitivityScale - 1.4f) < .001f);
                LocalDuelSettingsMenu.ClearTestPreferences();
                CheckThat("Test-only preferences cleaned after verification",
                    !PlayerPrefs.HasKey("JujutsuDuel.Local.TestSettings.Frame")
                    && !PlayerPrefs.HasKey("JujutsuDuel.Local.TestSettings.Volume")
                    && !PlayerPrefs.HasKey("JujutsuDuel.Local.TestSettings.Sensitivity"));
            }
        }

        private void VerifyAdaptiveFraming()
        {
            float Normal(float speed, bool airborne, float distance, float height) =>
                DuelCameraOrbit.DesiredFramingScale(speed, airborne, distance, height,
                    false, false, 1f);
            float idle = Normal(0f, false, 100f, 0f);
            CheckThat("Close opponents widen framing without changing look direction",
                Normal(0f, false, 2f, 0f) > idle);
            CheckThat("Fast aerial pursuit expands framing more than ground movement",
                Normal(42f, true, 30f, 0f) > Normal(42f, false, 30f, 0f));
            CheckThat("Vertical separation increases aerial framing",
                Normal(25f, true, 30f, 20f) > Normal(25f, true, 30f, 0f));
            CheckThat("Framing honors aim, classic mode, and reduced motion",
                Mathf.Approximately(DuelCameraOrbit.DesiredFramingScale(42f, true, 2f, 20f,
                    true, false, 1f), .61f)
                && Mathf.Approximately(DuelCameraOrbit.DesiredFramingScale(42f, true, 2f, 20f,
                    false, true, 1f), 1f)
                && Mathf.Approximately(DuelCameraOrbit.DesiredFramingScale(42f, true, 2f, 20f,
                    false, false, 0f), idle));
            float AtRate(int fps)
            {
                float v = idle;
                for (int i = 0; i < fps; i++) v = DuelCameraOrbit.Smooth(v, 1.38f, 7f, 1f / fps);
                return v;
            }
            CheckThat("Framing smoothing agrees at 30 and 144 FPS",
                Mathf.Abs(AtRate(30) - AtRate(144)) < .001f);

            var rig = new DuelCameraOrbit();
            rig.Reset(0f);
            Vector3 actor = new Vector3(0f, 300f, 0f);
            Vector3 open = rig.ViewPosition(actor, 7f, 1f, false);
            Vector3 forward = rig.Forward;
            var wall = new GameObject("QA camera obstruction");
            wall.layer = LayerMask.NameToLayer(CityArena.GeometryLayer);
            wall.transform.position = actor + new Vector3(0f, 1.5f, -2f);
            var collider = wall.AddComponent<BoxCollider>();
            collider.size = new Vector3(6f, 4f, .2f);
            Physics.SyncTransforms();
            Vector3 blocked = rig.ViewPosition(actor, 7f, 1f / 60f, false);
            CheckThat("Camera retracts immediately before city geometry",
                blocked.z > open.z + 1f && blocked.z > -2f);
            CheckThat("Opponent visibility is blocked by city geometry",
                !DuelCameraOrbit.VisibleOpponent(actor, actor + Vector3.back * 5f));
            CheckThat("Aerial cue hides opponents occluded by geometry",
                !AerialOpponentCue.CanShow(actor, actor + Vector3.back * 5f, true));
            collider.enabled = false;
            Physics.SyncTransforms();
            Vector3 recovered = rig.ViewPosition(actor, 7f, 1f / 60f, false);
            CheckThat("Camera eases out after wall clears without steering aim",
                recovered.z < blocked.z && recovered.z > open.z
                && Vector3.Angle(forward, rig.Forward) < .001f);
            UnityEngine.Object.Destroy(wall);
            var cueViewport = new Rect(0f, 0f, 1280f, 720f);
            CheckThat("Aerial cue hides when opponent is on screen",
                !AerialOpponentCue.TryLayout(cueViewport, new Vector3(640f, 360f, 5f),
                    Vector3.forward, out _, out _));
            CheckThat("Aerial cue points right for off-screen opponent",
                AerialOpponentCue.TryLayout(cueViewport, new Vector3(1800f, 360f, 5f),
                    Vector3.right, out Vector2 cueRight, out Vector2 rightDirection)
                && cueRight.x > cueViewport.center.x && rightDirection.x > .99f);
            CheckThat("Aerial cue points down for directly rearward opponent",
                AerialOpponentCue.TryLayout(cueViewport, new Vector3(640f, 360f, -5f),
                    Vector3.back, out Vector2 cueRear, out Vector2 rearDirection)
                && cueRear.y < cueViewport.center.y && rearDirection.y < -.99f);
            CheckThat("Aerial cue points toward high off-screen opponent",
                AerialOpponentCue.TryLayout(cueViewport, new Vector3(640f, 1200f, 5f),
                    Vector3.up, out Vector2 cueAbove, out Vector2 upDirection)
                && cueAbove.y > cueViewport.center.y && upDirection.y > .99f);
            CheckThat("Aerial cue remains within safe lanes across desktop resolutions",
                new[] { new Vector2(800,600), new Vector2(1024,768), new Vector2(1920,1080),
                    new Vector2(2560,1080) }.All(size =>
                {
                    var rect = new Rect(Vector2.zero, size);
                    return AerialOpponentCue.TryLayout(rect, new Vector3(-1000f, 4000f, 1f),
                        Vector3.left, out Vector2 anchor, out _)
                        && rect.Contains(anchor) && anchor.y >= size.y * .29f - .01f
                        && anchor.y <= size.y * .71f + .01f;
                }));
            CheckThat("Aerial cue displays distance and relative height",
                AerialOpponentCue.DistanceText(Vector3.zero, new Vector3(0f, 12f, 16f)) == "20m  |  UP 12m"
                && AerialOpponentCue.DistanceText(Vector3.zero, new Vector3(0f, -12f, 16f)) == "20m  |  DOWN 12m");
            CheckThat("Aerial cue excludes grounded and distant opponents",
                !AerialOpponentCue.CanShow(Vector3.zero, Vector3.forward * 5f, false)
                && !AerialOpponentCue.CanShow(Vector3.zero, Vector3.forward * 46f, true));

        }

        private void VerifyCinematicCameraModel()
        {
            float saved = DuelCameraJuice.MotionScale;
            DuelCameraJuice.MotionScale = 1f;
            var juice = new DuelCameraJuice();
            juice.Reset(62f, Vector3.zero);
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                false, false, false, false, false, false);
            float baseFov = juice.FieldOfView;
            juice.Dash();
            juice.Step(new Vector3(0f, 0f, .3f), Quaternion.identity, 1f / 60f,
                false, false, false, false, true, false);
            CheckThat("Dash widens the cinematic camera view", juice.FieldOfView > baseFov
                && juice.PositionOffset.z < 0f);
            juice.Hit(140, true);
            juice.Step(new Vector3(0f, 0f, .35f), Quaternion.identity, 1f / 60f,
                false, false, false, false, false, false);
            CheckThat("Heavy hit adds bounded presentation trauma",
                juice.Trauma > .3f && Mathf.Abs(juice.Roll) <= 1.6f
                && juice.PositionOffset.magnitude <= 1.2f);
            for (int i = 0; i < 150; i++)
                juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                    false, false, false, false, false, false);
            CheckThat("Cinematic dash and hit settle after release",
                juice.Trauma < .001f && Mathf.Abs(juice.FieldOfView - baseFov) < .35f
                && Mathf.Abs(juice.Roll) < .001f);
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                false, false, true, false, false, false);
            CheckThat("Domain cast produces controlled cinematic framing",
                juice.FieldOfView < baseFov && Mathf.Abs(juice.Roll) <= 1.6f);
            DuelCameraJuice.MotionScale = 0f;
            juice.Hit(600, true);
            juice.Dash();
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                false, false, false, false, true, false);
            CheckThat("Camera effects accessibility setting removes shake/roll",
                juice.Roll == 0f && juice.PositionOffset == Vector3.zero);
            DuelCameraJuice.MotionScale = 1f;
            juice.Dash();
            juice.Hit(150, true);
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                true, false, false, true, true, false);
            CheckThat("First-person impulses preserve exact eye position and roll",
                juice.PositionOffset == Vector3.zero && juice.Roll == 0f);
            DuelCameraJuice.MotionScale = saved;
        }

        private IEnumerator VerifySettingsMenu()
        {
            var nav = Nav();
            var controls = nav.controls;
            var settings = controls.SettingsMenu;
            var pacing = nav.GetComponent<PracticeFramePacing>();
            CheckThat("Local settings menu installed", settings != null
                && settings.OpenButton != null && settings.BackButton != null && pacing != null);
            if (settings == null || pacing == null) yield break;

            float initialVolume = AudioListener.volume;
            float initialSensitivity = DuelCameraOrbit.SensitivityScale;
            float initialMotion = DuelCameraJuice.MotionScale;
            var initialMode = pacing.Mode;
            int initialQuality = QualitySettings.GetQualityLevel();
            bool hadFrameSetting = PlayerPrefs.HasKey("JujutsuDuel.Local.Settings.Frame");
            int originalSavedFrame = PlayerPrefs.GetInt("JujutsuDuel.Local.Settings.Frame", -42);
            CheckThat("Settings expose supported resolutions", settings.ResolutionCount >= 1);
            CheckThat("Game can enter pause before settings", controls.TrySetPaused(true)
                && Mathf.Approximately(Time.timeScale, 0f) && AudioListener.pause);
            settings.OpenButton.onClick.Invoke();
            CheckThat("Settings cover guide while keeping the simulation paused",
                settings.IsOpen && controls.IsPaused && !controls.PausePanel.transform.Find("Pause Guide").gameObject.activeSelf);
            Canvas.ForceUpdateCanvases();
            var card = GameObject.Find("Settings Card")?.GetComponent<RectTransform>();
            CheckThat("Settings card remains on screen at active resolution",
                card != null && ScreenRect(card).xMin >= -1f && ScreenRect(card).yMin >= -1f
                && ScreenRect(card).xMax <= Screen.width + 1f && ScreenRect(card).yMax <= Screen.height + 1f);
            CheckThat("Settings initially focus a real control",
                UnityEngine.EventSystems.EventSystem.current != null
                && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == settings.DisplayButton.gameObject);

            var modes = new[] { PracticeFrameMode.Limit30, PracticeFrameMode.Limit60,
                PracticeFrameMode.Limit120, PracticeFrameMode.Limit144, PracticeFrameMode.Limit240,
                PracticeFrameMode.Unlimited, PracticeFrameMode.DisplaySync };
            foreach (var mode in modes)
            {
                settings.FrameButton.onClick.Invoke();
                int expected = mode switch
                {
                    PracticeFrameMode.Limit30 => 30,
                    PracticeFrameMode.Limit60 => 60,
                    PracticeFrameMode.Limit120 => 120,
                    PracticeFrameMode.Limit144 => 144,
                    PracticeFrameMode.Limit240 => 240,
                    _ => -1
                };
                CheckThat("Settings apply " + mode + " FPS policy",
                    pacing.Mode == mode && Application.targetFrameRate == expected
                    && QualitySettings.vSyncCount == (mode == PracticeFrameMode.DisplaySync ? 1 : 0));
            }

            if (QualitySettings.names.Length > 1)
            {
                settings.QualityButton.onClick.Invoke();
                CheckThat("Quality selector updates Unity quality and preserves FPS policy",
                    QualitySettings.GetQualityLevel() != initialQuality
                    && pacing.Mode == PracticeFrameMode.DisplaySync && QualitySettings.vSyncCount == 1);
                for (int i = 1; i < QualitySettings.names.Length; i++) settings.QualityButton.onClick.Invoke();
                CheckThat("Quality selector cycles back to initial quality",
                    QualitySettings.GetQualityLevel() == initialQuality);
            }
            settings.VolumeSlider.value = .4f;
            settings.SensitivitySlider.value = 1.35f;
            settings.MotionSlider.value = .25f;
            CheckThat("Settings sliders apply audio, look sensitivity, and camera motion",
                Mathf.Abs(AudioListener.volume - .4f) < .001f
                && Mathf.Abs(DuelCameraOrbit.SensitivityScale - 1.35f) < .001f
                && Mathf.Abs(DuelCameraJuice.MotionScale - .25f) < .001f);
            CheckThat("Automated settings do not overwrite existing personal frame preferences",
                PlayerPrefs.HasKey("JujutsuDuel.Local.Settings.Frame") == hadFrameSetting
                && PlayerPrefs.GetInt("JujutsuDuel.Local.Settings.Frame", -42) == originalSavedFrame);

            controls.TogglePause();
            CheckThat("Esc from settings closes page but does not resume combat",
                !settings.IsOpen && controls.IsPaused && Mathf.Approximately(Time.timeScale, 0f)
                && AudioListener.pause);
            controls.TogglePause();
            CheckThat("Esc from guide resumes simulation", !controls.IsPaused
                && Mathf.Approximately(Time.timeScale, 1f) && !AudioListener.pause);
            CheckThat("Settings changes did not disturb health or energy",
                nav.player.CurrentHealth == nav.player.MaximumHealth
                && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == nav.player.GetComponent<CursedEnergy>().MaximumEnergy);

            pacing.TrySetMode(initialMode);
            AudioListener.volume = initialVolume;
            DuelCameraOrbit.SensitivityScale = initialSensitivity;
            DuelCameraJuice.MotionScale = initialMotion;
            if (QualitySettings.GetQualityLevel() != initialQuality)
            {
                QualitySettings.SetQualityLevel(initialQuality, true);
                pacing.TrySetMode(initialMode);
            }
            yield return null;
        }

        private void CheckVitals()
        {
            var nav = Nav();
            var bars = nav.GetComponentsInChildren<DummyHealthBar>();
            var own = bars.FirstOrDefault(b => b.Target == nav.player);
            var enemy = bars.FirstOrDefault(b => b.Target == nav.opponent);
            var ce = nav.GetComponentInChildren<CursedEnergyBar>();
            bool present = own != null && enemy != null && ce != null;
            CheckThat("Vitals have own HP, enemy HP and CE", present);
            if (!present) return;
            var energy = nav.player.GetComponent<CursedEnergy>();
            bool Ratio(RectTransform fill, int current, int max) => fill != null
                && Mathf.Abs(fill.anchorMax.x - (float)current / max) < .001f;
            bool TextValue(TMP_Text value, int current, int max) => value != null && value.text == $"{current} / {max}";
            CheckThat("Vitals initialize from authoritative local health and energy",
                Ratio(own.GaugeFill, nav.player.CurrentHealth, nav.player.MaximumHealth)
                && Ratio(enemy.GaugeFill, nav.opponent.CurrentHealth, nav.opponent.MaximumHealth)
                && Ratio(ce.GaugeFill, energy.CurrentEnergy, energy.MaximumEnergy)
                && TextValue(own.GaugeValue, nav.player.CurrentHealth, nav.player.MaximumHealth)
                && TextValue(enemy.GaugeValue, nav.opponent.CurrentHealth, nav.opponent.MaximumHealth)
                && TextValue(ce.GaugeValue, energy.CurrentEnergy, energy.MaximumEnergy));
            Canvas.ForceUpdateCanvases();
            var ownRect = ScreenRect((RectTransform)own.transform);
            var ceRect = ScreenRect((RectTransform)ce.transform);
            var enemyRect = ScreenRect((RectTransform)enemy.transform);
            CheckThat("Vitals are grouped without overlap", !ownRect.Overlaps(ceRect)
                && !ownRect.Overlaps(enemyRect) && !ceRect.Overlaps(enemyRect)
                && Mathf.Abs(ownRect.xMin - ceRect.xMin) < 1f);
            nav.player.ApplyDamage(nav.player.MaximumHealth * 4 / 5);
            nav.opponent.ApplyDamage(10);
            energy.TrySpend(energy.MaximumEnergy / 4);
            CheckThat("Vitals react to damage and spending",
                Ratio(own.GaugeFill, nav.player.CurrentHealth, nav.player.MaximumHealth)
                && Ratio(enemy.GaugeFill, nav.opponent.CurrentHealth, nav.opponent.MaximumHealth)
                && Ratio(ce.GaugeFill, energy.CurrentEnergy, energy.MaximumEnergy)
                && TextValue(own.GaugeValue, nav.player.CurrentHealth, nav.player.MaximumHealth)
                && TextValue(ce.GaugeValue, energy.CurrentEnergy, energy.MaximumEnergy));
            CheckThat("Low health color is applied",
                own.GaugeFill.GetComponent<UnityEngine.UI.Image>().color == CombatVitalsStyle.LowHealth);
        }

        private void Fresh(CombatCharacter character)
        {
            var nav = Nav();
            CheckThat(character + " actual input loadout", nav.player.GetComponent<PlayerInputReader>().Character == character);
            bool gojo = character == CombatCharacter.Gojo;
            int playerHp = gojo ? 1000 : 2000, opponentHp = gojo ? 2000 : 1000;
            int playerCe = gojo ? 1000 : 4000, opponentCe = gojo ? 4000 : 1000;
            var pEnergy = nav.player.GetComponent<CursedEnergy>();
            var oEnergy = nav.opponent.GetComponent<CursedEnergy>();
            CheckThat("Fresh HP and energy", nav.player.CurrentHealth == playerHp && nav.player.MaximumHealth == playerHp
                && nav.opponent.CurrentHealth == opponentHp && nav.opponent.MaximumHealth == opponentHp
                && pEnergy.CurrentEnergy == playerCe && pEnergy.MaximumEnergy == playerCe
                && oEnergy.CurrentEnergy == opponentCe && oEnergy.MaximumEnergy == opponentCe,
                $"HP {nav.player.CurrentHealth}/{nav.opponent.CurrentHealth}; CE {pEnergy.CurrentEnergy}/{oEnergy.CurrentEnergy}");
            CheckThat("Fresh result and pause", nav.duel.Outcome == DuelOutcome.Fighting && !nav.controls.IsPaused
                && Mathf.Approximately(Time.timeScale, 1f) && !AudioListener.pause);
            CheckThat("No old spell or area survived", FindObjectsByType<SpellOrb>().Length == 0 && FindObjectsByType<RemoteMurasaki>().Length == 0);
            CheckThat("No buffered or active punch survived", !nav.player.GetComponent<PunchAttack>().IsAttacking
                && !nav.player.GetComponent<GojoTwoHitCombo>().FollowupBuffered);
            CheckThat("Player humanoid and combat graph", nav.player.GetComponentInChildren<GojoTwoHitMotion>().GraphReady
                && nav.player.GetComponentInChildren<Animator>().avatar.isHuman);
            CheckThat("Opponent humanoid and combat graph", nav.opponent.GetComponentInChildren<GojoMotionPresenter>().GraphReady);
        }
        private static void Place(Transform actor, Vector3 position, Vector3 direction)
        {
            var controller = actor.GetComponent<CharacterController>();
            controller.enabled = false; actor.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            controller.enabled = true; Physics.SyncTransforms();
        }
        private Vector2 StageAim(float distance)
        {
            var nav = Nav();
            Place(nav.player.transform, new Vector3(0f, 0f, -2f), Vector3.forward);
            Place(nav.opponent.transform, new Vector3(0f, 0f, -2f + distance), Vector3.back);
            return Camera.main.WorldToScreenPoint(nav.opponent.transform.position);
        }
        private void CaptureSnapshot(string name)
        {
            if (!skipScreenshots)
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(output), name + ".png"));
        }

        private IEnumerator Snapshot(string name)
        {
            yield return null; yield return null;
            CaptureSnapshot(name);
            yield return null; yield return null;
        }

        private IEnumerator SnapshotDomain(string name, int zoomSteps)
        {
            for (int i = 0; i < zoomSteps; i++)
            {
                Input(scroll: -360f);
                yield return null; yield return null;
            }
            Input();
            yield return new WaitForSeconds(0.35f);
            yield return Snapshot(name);
        }

        private IEnumerator VerifySukunaPunches()
        {
            var nav = Nav();
            var combo = nav.player.GetComponent<GojoTwoHitCombo>();
            var motion = nav.player.GetComponentInChildren<GojoTwoHitMotion>();
            var punch = nav.player.GetComponent<PunchAttack>();
            var energy = nav.player.GetComponent<CursedEnergy>();
            Input(new[] { Key.W });
            yield return new WaitForSecondsRealtime(0.15f);
            CheckThat("Sukuna uses own moving walk clip", motion.walk.name == "Sukuna_Walk"
                && motion.WalkSourceTime > 0f && motion.DisplayWalkRate != 0f);
            Input(); yield return null; yield return null;
            Input(position: StageAim(1.35f)); yield return null; yield return null;
            var aim = Camera.main.WorldToScreenPoint(nav.opponent.transform.position);
            int hp = nav.opponent.CurrentHealth;
            int ce = energy.CurrentEnergy;
            Input(click: true, position: aim); yield return null; yield return null;
            CheckThat("Sukuna left click plays own jab", combo.CurrentClip.name == "Sukuna_LeftJab"
                && motion.VisibleStage == 0 && punch.IsAttacking);
            Input(position: aim); yield return null; yield return null;
            Input(click: true, position: aim); yield return null; yield return null;
            Input(position: aim);
            yield return new WaitUntil(() => combo.Stage == 1 || !punch.IsAttacking);
            CheckThat("Buffered click plays own right straight", combo.Stage == 1
                && combo.CurrentClip.name == "Sukuna_RightStraight");
            yield return new WaitUntil(() => !punch.IsAttacking);
            CheckThat("Sukuna combo applies two basic hits and costs no energy",
                nav.opponent.CurrentHealth == hp - 40 && energy.CurrentEnergy == ce);

            Input(position: StageAim(1.35f)); yield return null; yield return null;
            aim = Camera.main.WorldToScreenPoint(nav.opponent.transform.position);
            Input(new[] { Key.LeftShift }, true, aim); yield return null; yield return null;
            CheckThat("Shift click uses own heavy straight",
                punch.IsEmpowered && combo.CurrentClip.name == "Sukuna_HeavyRight" && !motion.VisibleHook);
            Input(position: aim); yield return new WaitUntil(() => !punch.IsAttacking);
            CheckThat("Heavy straight preserves damage and cost",
                nav.opponent.CurrentHealth == hp - 75 && energy.CurrentEnergy == ce - 20);

            Input(position: StageAim(1.35f)); yield return null; yield return null;
            aim = Camera.main.WorldToScreenPoint(nav.opponent.transform.position);
            float hookImpact = -1f;
            nav.opponent.Damaged += result => hookImpact = combo.SourceTime;
            Input(new[] { Key.LeftCtrl }, true, aim); yield return null; yield return null;
            CheckThat("Ctrl click uses the alternate heavy hook",
                punch.IsEmpowered && combo.CurrentClip.name == "Sukuna_HeavyHook" && motion.VisibleHook);
            Input(position: aim);
            yield return new WaitUntil(() => !punch.IsAttacking || punch.AttackElapsed >= punch.WindupDuration - 0.07f);
            CaptureSnapshot("sukuna-hook");
            yield return new WaitUntil(() => !punch.IsAttacking || punch.HasResolvedImpact);
            CheckThat("Hook hit follows its clip contact and spends one heavy cost",
                Mathf.Abs(hookImpact - combo.hookContact * combo.empoweredHook.length) < 0.12f
                && nav.opponent.CurrentHealth == 0 && energy.CurrentEnergy == ce - 40);
        }

        private IEnumerator VerifyReactions(Health target)
        {
            var reaction = target.GetComponentInChildren<SukunaHitMotion>();
            CheckThat("Sukuna has three hit clips", reaction != null && reaction.bodyHit != null
                && reaction.headHit != null && reaction.bigHeadHit != null);
            if (reaction == null) yield break;
            var kinds = new[] { AttackKind.BasicPunch, AttackKind.EmpoweredPunch, AttackKind.BlackFlash };
            var clips = new[] { reaction.bodyHit, reaction.headHit, reaction.bigHeadHit };
            var animator = reaction.GetComponent<Animator>();
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            foreach (int i in Enumerable.Range(0, kinds.Length))
            {
                Quaternion before = head.localRotation;
                target.ApplyDamage(AttackContext.Create(null, kinds[i], 1, Vector3.forward));
                yield return new WaitForSeconds(0.22f);
                CheckThat("Sukuna plays " + clips[i].name + " from " + kinds[i],
                    reaction.ActiveClip == clips[i] && Quaternion.Angle(before, head.localRotation) > 0.5f);
            }
            yield return new WaitForSeconds(reaction.bigHeadHit.length);
            CheckThat("Sukuna returns from hit clip", reaction.ActiveClip == null);
        }

        private IEnumerator VerifyMahoraga()
        {
            var nav = Nav();
            var summon = nav.player.GetComponent<MahoragaSummon>();
            if (summon == null)
            {
                CheckThat("Sukuna summon installed", false);
                yield break;
            }
            var opponent = nav.opponent.GetComponent<PracticeOpponent>();
            var energy = nav.player.GetComponent<CursedEnergy>();
            StageAim(4.3f);
            yield return KeyPress(Key.C);
            yield return KeyPress(Key.F);
            CheckThat("Amplification blocks F summon", summon.Active == null);
            yield return KeyPress(Key.C);
            int before = energy.CurrentEnergy;
            yield return KeyPress(Key.F);
            var mahoraga = summon.Active;
            CheckThat("F summons one Mahoraga with 400 HP and spends 200 CE",
                mahoraga != null && mahoraga.Health.CurrentHealth == 400 && energy.CurrentEnergy == before - 200);
            if (mahoraga == null) yield break;
            var body = mahoraga.Health;
            var wheel = mahoraga.GetComponentInChildren<MahoragaWheelLevelFollow>();
            var capsule = mahoraga.GetComponent<CharacterController>();
            CheckThat("Enlarged summon has fitted capsule and wheel placement",
                Mathf.Abs(capsule.bounds.size.y - 4f) < 0.01f && capsule.bounds.extents.x > 1.2f
                && wheel != null && wheel.placementScale > 1.3f);
            yield return Snapshot("mahoraga-summoned");
            yield return KeyPress(Key.F);
            CheckThat("F cannot spend or spawn twice", summon.Active == mahoraga && energy.CurrentEnergy == before - 200);
            CheckThat("Owner attacks cannot damage summon", !body.ApplyDamage(
                AttackContext.Create(nav.player.transform, AttackKind.Cleave, 55, Vector3.forward)).Applied);

            float hitAt = Time.time;
            foreach (var kind in new[] { AttackKind.BasicPunch, AttackKind.EmpoweredPunch, AttackKind.BlackFlash })
                CheckThat(kind + " deals full damage without starting analysis", mahoraga.FilterDamage(
                    AttackContext.Create(nav.opponent.transform, kind, 20, Vector3.back)) == 20
                    && mahoraga.AdaptationStatus == "적응 대기");
            var blue = AttackContext.Create(nav.opponent.transform, AttackKind.Ao, 20, Vector3.back);
            CheckThat("First Ao applies full damage and starts at stage zero", body.ApplyDamage(blue).ActualDamage == 20
                && mahoraga.WheelTurns == 0 && mahoraga.AdaptationStatus == "아오 적응 0/3단계");
            CheckThat("Duplicate attack cannot speed analysis", !body.ApplyDamage(blue).Applied);
            yield return new WaitForSeconds(0.68f);
            CheckThat("Passive regeneration restores damage before any turn",
                body.CurrentHealth > body.MaximumHealth - 20 && mahoraga.WheelTurns == 0, body.CurrentHealth);
            CheckThat("A repeated Ao still lands before adaptation", body.ApplyDamage(
                AttackContext.Create(nav.opponent.transform, AttackKind.Ao, 20, Vector3.back)).ActualDamage == 20);
            nav.controls.TrySetPaused(true);
            int pausedHP = body.CurrentHealth;
            yield return new WaitForSecondsRealtime(0.35f);
            CheckThat("Game pause freezes regeneration and adaptation",
                pausedHP == body.CurrentHealth && mahoraga.WheelTurns == 0);
            nav.controls.TrySetPaused(false);
            yield return KeyPress(Key.C);
            var amplification = nav.player.GetComponent<DomainAmplification>();
            float pausedAt = Time.time;
            CheckThat("Amplification pauses the active summon", amplification.IsActive
                && mahoraga.AdaptationStatus == "적응 일시 정지");
            CheckThat("Known and new exposures still damage Mahoraga during amplification",
                body.ApplyDamage(AttackContext.Create(nav.opponent.transform, AttackKind.BasicPunch, 20, Vector3.back)).ActualDamage == 20
                && body.ApplyDamage(AttackContext.Create(nav.opponent.transform, AttackKind.Aka, 25, Vector3.back)).ActualDamage == 25);
            int damagedDuringAmplification = body.CurrentHealth;
            yield return new WaitForSeconds(3.7f);
            CheckThat("Amplification holds the adaptation clock and wheel while regeneration continues",
                amplification.IsActive && mahoraga.WheelTurns == 0 && mahoraga.WheelAngle == 0f
                && body.CurrentHealth > damagedDuringAmplification && mahoraga.AdaptationStatus == "적응 일시 정지",
                $"HP {damagedDuringAmplification} → {body.CurrentHealth}, turns {mahoraga.WheelTurns}");
            yield return KeyPress(Key.C);
            float resumedAt = Time.time;
            float pausedSeconds = resumedAt - pausedAt;
            CheckThat("Amplification release resumes the previous analysis", !amplification.IsActive
                && mahoraga.AdaptationStatus == "아오 적응 0/3단계");
            const float advancedAnalysis = 18f;
            mahoraga.Adaptation.Tick(advancedAnalysis);
            yield return new WaitUntil(() => mahoraga == null || mahoraga.WheelTurns > 0 || Time.time - resumedAt > 3f);
            if (mahoraga == null)
            {
                CheckThat("Mahoraga survives to adapt", false);
                yield break;
            }
            CheckThat("Repeat accelerates first turn and adaptation restores full HP",
                mahoraga.WheelTurns == 1 && Time.time - hitAt - pausedSeconds + advancedAnalysis < 21f
                && body.CurrentHealth == body.MaximumHealth, Time.time - resumedAt);
            yield return new WaitForSeconds(0.14f);
            yield return new WaitForEndOfFrame();
            CheckThat("Existing wheel rotates visibly and stays horizontal",
                wheel != null && mahoraga.WheelAngle > 5f && mahoraga.WheelAngle < 45f
                && Vector3.Dot(wheel.transform.forward, Vector3.up) > 0.99f
                && Mathf.Abs(Mathf.DeltaAngle(mahoraga.WheelAngle,
                    Vector3.SignedAngle(wheel.character.forward, wheel.transform.up, Vector3.up))) < 1f);
            yield return Snapshot("mahoraga-wheel-turn");
            CheckThat("First adaptation resists the observed attack",
                body.ApplyDamage(AttackContext.Create(nav.opponent.transform, AttackKind.Ao, 20, Vector3.back)).ActualDamage == 14);
            mahoraga.Adaptation.Tick(MahoragaAdaptation.StageSeconds);
            CheckThat("Second adaptation reduces Ao to 30 percent",
                body.ApplyDamage(AttackContext.Create(nav.opponent.transform, AttackKind.Ao, 20, Vector3.back)).ActualDamage == 6);
            mahoraga.Adaptation.Tick(MahoragaAdaptation.StageSeconds);
            CheckThat("Third stage fully counters Ao", !body.ApplyDamage(
                AttackContext.Create(nav.opponent.transform, AttackKind.Ao, 20, Vector3.back)).Applied);
            CheckThat("New phenomenon still does full damage",
                body.ApplyDamage(AttackContext.Create(nav.opponent.transform, AttackKind.Aka, 25, Vector3.back)).ActualDamage == 25);
            CheckThat("Summon attacks Gojo using existing round health",
                nav.opponent.CurrentHealth < nav.opponent.MaximumHealth, nav.opponent.CurrentHealth);
            opponent.SetPassive(false);
            yield return new WaitForSeconds(1.3f);
            Vector3 desired = Vector3.ProjectOnPlane(mahoraga.transform.position - nav.opponent.transform.position, Vector3.up);
            CheckThat("Gojo AI can prioritize the summon", desired.sqrMagnitude < 0.001f
                || Vector3.Dot(nav.opponent.transform.forward, desired.normalized) > 0.8f);
            body.ApplyDamage(body.MaximumHealth);
            yield return new WaitForSeconds(0.2f);
            CheckThat("Lethal damage dismisses without regeneration or ending the duel", summon.Active == null
                && nav.duel.Outcome == DuelOutcome.Fighting);
            int afterDismissal = energy.CurrentEnergy;
            yield return KeyPress(Key.F);
            CheckThat("Used summon cannot be recalled in the round", summon.Active == null
                && energy.CurrentEnergy == afterDismissal);

            var old = nav.player;
            nav.controls.TrySetPaused(true);
            nav.controls.RestartButton.onClick.Invoke();
            yield return WaitReplacement(old);
            nav = Nav(); QuietOpponent();
            StageAim(1.4f);
            Input(); yield return null; yield return null;
            yield return KeyPress(Key.F);
            summon = nav.player.GetComponent<MahoragaSummon>();
            CheckThat("New round restores a fresh summon", summon.Active != null
                && summon.Active.Health.CurrentHealth == 400 && summon.Active.WheelTurns == 0);
            var next = summon.Active;
            if (next == null) yield break;
            float summonedAt = Time.time;
            var infinity = nav.opponent.GetComponent<InfinityDefense>();
            infinity.enabled = true;
            var damages = new HashSet<int>();
            nav.opponent.Damaged += result =>
            {
                if (result.Attack.Kind == AttackKind.MahoragaStrike) damages.Add(result.Attack.RequestedDamage);
            };
            CheckThat("Fixture enables Gojo Infinity", infinity.TryActivate());
            float contactDeadline = Time.time + 2.3f;
            yield return new WaitUntil(() => next.AdaptationStatus.Contains("무하한") || Time.time >= contactDeadline);
            CheckThat("Infinity initially blocks the summon and starts analysis", nav.opponent.CurrentHealth == nav.opponent.MaximumHealth
                && next.AdaptationStatus == "무하한 적응 0/5단계" && !next.BypassesInfinity);
            var warning = next.GetComponentsInChildren<LineRenderer>(true).Single(line => line.name == "Slam warning");
            float slamDeadline = Time.time + 3f;
            yield return new WaitUntil(() => warning.enabled || Time.time >= slamDeadline);
            CheckThat("Slam displays a warning before applying damage", warning.enabled && !damages.Contains(64));
            float slamStarted = Time.time;
            yield return Snapshot("mahoraga-slam-warning");
            yield return new WaitUntil(() => !warning.enabled || Time.time - slamStarted > 1.35f);
            CheckThat("Slam clears its warning at the descending hands and Infinity blocks the hit",
                !damages.Contains(64) && !warning.enabled
                && Mathf.Abs(Time.time - slamStarted - 35f / 30f / MahoragaCombat.AttackSpeed) < 0.11f,
                Time.time - slamStarted);
            var mahoragaAnimator = next.GetComponentInChildren<Animator>();
            var strikeClips = mahoragaAnimator.runtimeAnimatorController.animationClips;
            CheckThat("Right slash and left swing use trimmed combat clips",
                strikeClips.Any(c => c.name == "Mahoraga_CombatSlash" && Mathf.Abs(c.length - 1.2f) < 0.001f)
                && strikeClips.Any(c => c.name == "Mahoraga_CombatSwing" && Mathf.Abs(c.length - 2.1f) < 0.001f));
            int slamState = Animator.StringToHash("02_TwoHandSlam");
            yield return new WaitUntil(() => mahoragaAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash != slamState
                || Time.time - slamStarted > 2.05f);
            CheckThat("Slam exits after recovery without its idle tail",
                mahoragaAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash != slamState
                && Time.time - slamStarted < 1.95f, Time.time - slamStarted);
            for (int stage = 0; stage < MahoragaAdaptation.InfinityBypass; stage++)
                next.Adaptation.Tick(MahoragaAdaptation.StageSeconds);
            CheckThat("Infinity adaptation can bypass a defense still active beyond its old deadline",
                next.BypassesInfinity && infinity.IsActive
                && nav.opponent.ApplyDamage(AttackContext.Create(next.transform, AttackKind.MahoragaStrike, 1, Vector3.forward)).Applied);
            while (summon.Active != null && Time.time - summonedAt < 16f)
            {
                if (nav.opponent.CurrentHealth <= 64) nav.opponent.Heal(nav.opponent.MaximumHealth);
                yield return null;
            }
            CheckThat("All three moves apply their assigned damage", damages.Contains(10) && damages.Contains(64)
                && damages.Contains(32), string.Join(", ", damages));
            CheckThat("Summon remains active past its old lifetime", summon.Active == next
                && nav.duel.Outcome == DuelOutcome.Fighting);
        }
        private IEnumerator VerifySimpleDomain()
        {
            FindAnyObjectByType<LocalDuelMenu>().gojoButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.GojoScene);
            QuietOpponent(); Input(); yield return null; yield return null;
            var nav = Nav();
            StageAim(4f);
            var simple = nav.player.GetComponent<SimpleDomain>();
            var energy = nav.player.GetComponent<CursedEnergy>();
            CheckThat("Only the Gojo loadout receives Simple Domain", simple != null && nav.opponent.GetComponent<SimpleDomain>() == null);
            if (simple == null) yield break;
            Input(new[] { Key.H }); yield return null; yield return null;
            CheckThat("H immediately creates Simple Domain for 50 energy", simple.IsActive && energy.CurrentEnergy == 950);
            var field = nav.player.transform.Find("Simple Domain field");
            CheckThat("Simple Domain has a luminous circle and no physical wall", field != null
                && field.GetComponentsInChildren<LineRenderer>().Length == 3 && field.GetComponentsInChildren<Collider>().Length == 0);
            int before = nav.player.CurrentHealth;
            var sureHit = AttackContext.CreateDomainSlash(nav.opponent.transform, true, 6, Vector3.back);
            CheckThat("Simple Domain nullifies a hostile domain sure-hit", !nav.player.ApplyDamage(sureHit).Applied && nav.player.CurrentHealth == before);
            nav.player.ApplyDamage(AttackContext.Create(nav.opponent.transform, AttackKind.BasicPunch, 20, Vector3.back));
            nav.player.ApplyDamage(AttackContext.Create(nav.opponent.transform, AttackKind.Dismantle, 30, Vector3.back));
            CheckThat("Ordinary punches and aimed slashes still damage a protected Gojo", nav.player.CurrentHealth == before - 50);
            Input(new[] { Key.Space, Key.W, Key.H }); yield return new WaitForSeconds(0.2f);
            Input(); yield return null; yield return null;
            CheckThat("Holding H does not recast or repeatedly charge energy", simple.IsActive && energy.CurrentEnergy == 950);
            CheckThat("The protective circle follows Gojo in the air", field != null
                && nav.player.transform.position.y > 0.5f && Vector3.Distance(field.position, nav.player.transform.position + Vector3.up * 0.045f) < 0.02f);
            yield return KeyPress(Key.Q);
            CheckThat("Gojo may prepare his own technique while maintaining Simple Domain",
                simple.IsActive && Hands().ao.State == SpellState.Holding && energy.CurrentEnergy == 925);
            yield return Snapshot("gojo-simple-domain");
            nav.controls.TrySetPaused(true);
            float pausedRemaining = simple.Remaining;
            yield return new WaitForSecondsRealtime(0.18f);
            CheckThat("Pause preserves Simple Domain's remaining lifetime", simple.IsActive && Mathf.Abs(simple.Remaining - pausedRemaining) < 0.01f);
            nav.controls.TrySetPaused(false); Input(); yield return null; yield return null;
            yield return KeyPress(Key.H);
            CheckThat("H cancels the field and repeated activation respects its cooldown", !simple.IsActive && !simple.TryActivate() && energy.CurrentEnergy == 925);
            yield return new WaitForSeconds(1.05f);
            yield return KeyPress(Key.H);
            CheckThat("Simple Domain can be recast after recovery", simple.IsActive && energy.CurrentEnergy == 875);
            nav.player.ApplyDamage(100);
            yield return null; yield return null;
            CheckThat("Defeat clears Simple Domain immediately", !simple.IsActive && !simple.enabled);
            nav.resultReturnButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SelectionScene);
            CheckThat("Returning to selection removes the old protective field", FindAnyObjectByType<SimpleDomainField>() == null);

            FindAnyObjectByType<LocalDuelMenu>().sukunaButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SukunaScene);
            Input(); yield return null; yield return null;
            nav = Nav();
            StageAim(12f);
            simple = nav.opponent.GetComponent<SimpleDomain>();
            CheckThat("Sukuna's opponent is the Gojo Simple Domain user", nav.player.GetComponent<SimpleDomain>() == null && simple != null);
            if (simple == null) yield break;
            yield return KeyPress(Key.G);
            yield return null; yield return null;
            CheckThat("Gojo AI reacts to Malevolent Shrine with Simple Domain", simple.IsActive
                && nav.opponent.GetComponent<CursedEnergy>().CurrentEnergy == nav.opponent.GetComponent<CursedEnergy>().MaximumEnergy - 50);
            nav.opponent.GetComponent<PracticeOpponent>().SetPassive(true);
            int protectedHealth = nav.opponent.CurrentHealth;
            float remaining = simple.Remaining;
            yield return new WaitForSeconds(0.6f);
            CheckThat("The active field prevents periodic sure-hit damage", simple.IsActive && nav.opponent.CurrentHealth == protectedHealth);
            CheckThat("A full domain erodes Simple Domain faster", simple.Remaining < remaining - 2f);
            Place(nav.player.transform, new Vector3(16f, 0f, 8f), Vector3.left);
            yield return SnapshotDomain("gojo-simple-domain-pressure", 6);
            float breaksBy = Time.time + 2f;
            yield return new WaitUntil(() => !simple.IsActive || Time.time >= breaksBy);
            yield return new WaitForSeconds(0.55f);
            CheckThat("Sure-hit slashes resume after the simple barrier is stripped", !simple.IsActive && nav.opponent.CurrentHealth < protectedHealth);
            yield return Snapshot("simple-domain-stripped");
            nav.opponent.GetComponent<PracticeOpponent>().SetPassive(false);
            yield return new WaitForSeconds(0.65f);
            CheckThat("Gojo AI may rebuild the stripped barrier", simple.IsActive
                && nav.opponent.GetComponent<CursedEnergy>().CurrentEnergy == nav.opponent.GetComponent<CursedEnergy>().MaximumEnergy - 100);
            nav.controls.TrySetPaused(true);
            nav.pauseReturnButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SelectionScene);
            CheckThat("Scene exit clears an AI protective field", FindAnyObjectByType<SimpleDomainField>() == null);
        }

        private IEnumerator VerifyDomains()
        {
            FindAnyObjectByType<LocalDuelMenu>().gojoButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.GojoScene);
            QuietOpponent(); Input(); yield return null; yield return null;
            var nav = Nav();
            StageAim(1.4f);
            Place(nav.player.transform, nav.player.transform.position + Vector3.up * 3f, Vector3.forward);
            Place(nav.opponent.transform, nav.opponent.transform.position + Vector3.up * 3f, Vector3.back);
            var domain = nav.GetComponent<DuelDomain>();
            var energy = nav.player.GetComponent<CursedEnergy>();
            var enemyPunch = nav.opponent.GetComponent<PunchAttack>();
            CheckThat("Gojo domain is wired to the local duel", domain != null && domain.HasClosedBarrier);
            if (domain == null) yield break;
            CheckThat("Opponent can wind up before Unlimited Void", enemyPunch.TryPunchTimed(false, 0.6f, 0.2f));
            yield return KeyPress(Key.G);
            CheckThat("G expands Unlimited Void, interrupts melee and locks actions without HP damage",
                domain.IsActive && energy.CurrentEnergy == 700 && nav.opponent.ActionsLocked
                && !enemyPunch.IsAttacking && !enemyPunch.TryPunch() && nav.opponent.CurrentHealth == 100);
            var field = FindAnyObjectByType<DomainField>();
            CheckThat("Unlimited Void creates a 10 metre spherical shell at the cast height", field != null
                && field.GetComponentsInChildren<MeshCollider>().Length == 2 && Mathf.Approximately(domain.Radius, 10f)
                && Mathf.Abs(field.transform.position.y - 3f) < 0.05f);
            if (field == null) yield break;
            yield return SnapshotDomain("gojo-domain", 9);
            Vector3 center = field.transform.position;
            Physics.SyncTransforms();
            nav.player.GetComponent<CharacterController>().Move(Vector3.right * (domain.Radius + 3f));
            CheckThat("Closed shell prevents movement outside its edge",
                nav.player.transform.position.x > 0.5f
                && Vector3.ProjectOnPlane(nav.player.transform.position - center, Vector3.up).magnitude < domain.Radius);
            Place(nav.opponent.transform, center + Vector3.left * (domain.Radius + 2f), Vector3.right);
            nav.opponent.GetComponent<CharacterController>().Move(Vector3.right * 4f);
            CheckThat("Closed shell also blocks movement from the outside",
                nav.opponent.transform.position.x < center.x - domain.Radius + 0.1f);
            Place(nav.opponent.transform, center + Vector3.up * (domain.Radius + 2f), Vector3.back);
            yield return null; yield return null;
            CheckThat("Unlimited Void does not lock an opponent directly above its sphere", !nav.opponent.ActionsLocked);
            Place(nav.opponent.transform, center + Vector3.forward * 1.4f, Vector3.back);
            yield return null; yield return null;
            nav.controls.TrySetPaused(true);
            yield return new WaitForSecondsRealtime(0.25f);
            CheckThat("Pause preserves domain and lock", domain.IsActive && nav.opponent.ActionsLocked);
            nav.controls.TrySetPaused(false);
            float expires = Time.time + 5.2f;
            yield return new WaitUntil(() => !domain.IsActive || Time.time >= expires);
            CheckThat("Unlimited Void expiry restores actions and removes its shell",
                !domain.IsActive && !nav.opponent.ActionsLocked && FindAnyObjectByType<DomainField>() == null);
            yield return KeyPress(Key.G);
            CheckThat("A domain can be cast only once in the round", !domain.IsActive && energy.CurrentEnergy == 700);
            nav.controls.TrySetPaused(true);
            nav.pauseReturnButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SelectionScene);

            FindAnyObjectByType<LocalDuelMenu>().sukunaButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SukunaScene);
            QuietOpponent(); Input(); yield return null; yield return null;
            nav = Nav();
            StageAim(18f);
            Place(nav.player.transform, nav.player.transform.position + Vector3.up * 3.2f, Vector3.forward);
            domain = nav.GetComponent<DuelDomain>();
            energy = nav.player.GetComponent<CursedEnergy>();
            var infinity = nav.opponent.GetComponent<InfinityDefense>();
            infinity.enabled = true;
            var prop = GameObject.Find("Shrine Target A")?.GetComponent<Health>();
            AttackKind propSlash = AttackKind.Unknown;
            if (prop != null) prop.Damaged += result => propSlash = result.Attack.Kind;
            AttackKind lastSlash = AttackKind.Unknown;
            nav.opponent.Damaged += result => lastSlash = result.Attack.Kind;
            CheckThat("Opponent Infinity is active before Malevolent Shrine", infinity.TryActivate());
            CheckThat("Sukuna domain is wired to the local duel", domain != null && !domain.HasClosedBarrier);
            if (domain == null) yield break;
            yield return KeyPress(Key.G);
            CheckThat("G expands Malevolent Shrine and its sure-hit Cleave bypasses Infinity",
                domain.IsActive && energy.CurrentEnergy == 700 && infinity.IsActive
                && lastSlash == AttackKind.Cleave && nav.opponent.CurrentHealth == 94 && !nav.opponent.ActionsLocked);
            CheckThat("Shrine uses Dismantle on scenery without cursed energy",
                prop != null && propSlash == AttackKind.Dismantle && prop.CurrentHealth == 6);
            field = FindAnyObjectByType<DomainField>();
            CheckThat("Open domain keeps its radius and has collision only on the shrine", field != null
                && field.transform.Find("Domain surface").GetComponent<Collider>() == null
                && field.GetComponentInChildren<MeshCollider>() != null && Mathf.Approximately(domain.Radius, 200f)
                && Mathf.Abs(field.transform.position.y - 3.2f) < 0.3f);
            if (field == null) yield break;
            yield return SnapshotDomain("sukuna-domain", 28);
            var shrine = field.transform.Find("MalevolentShrine(Clone)")?.GetComponentInChildren<MeshRenderer>();
            var roof = field.GetComponentInChildren<BoxCollider>();
            CheckThat("Airborne Sukuna casts with the shrine roof underfoot", shrine != null && roof != null
                && shrine.GetComponent<MeshFilter>().sharedMesh != null
                && shrine.sharedMaterial.GetTexture("_BaseMap") != null
                && shrine.sharedMaterial.GetTexture("_BumpMap") != null
                && shrine.sharedMaterial.GetTexture("_EmissionMap") != null
                && Vector3.ProjectOnPlane(shrine.bounds.center - field.transform.position, Vector3.up).magnitude < 0.04f
                && Mathf.Abs(roof.bounds.max.y - field.transform.position.y) < 0.04f
                && Mathf.Abs(shrine.bounds.size.y - 7.5f) < 0.04f);
            if (shrine == null) yield break;
            Vector3 shrineCenter = shrine.bounds.center;
            Physics.SyncTransforms();
            nav.player.GetComponent<CharacterController>().Move(Vector3.right);
            CheckThat("The shrine stays at the cast location as Sukuna moves",
                nav.player.transform.position.x > 0.5f && Vector3.Distance(shrineCenter, shrine.bounds.center) < 0.01f);
            nav.opponent.GetComponent<CharacterController>().Move(Vector3.right * (domain.Radius + 2f));
            int outsideHealth = nav.opponent.CurrentHealth;
            yield return new WaitForSeconds(0.65f);
            CheckThat("Leaving the open range stops its periodic slashes",
                nav.opponent.transform.position.x > domain.Radius && nav.opponent.CurrentHealth == outsideHealth);
            Place(nav.opponent.transform, field.transform.position + Vector3.up * (domain.Radius + 12f), Vector3.back);
            yield return new WaitForSeconds(0.6f);
            CheckThat("Malevolent Shrine stops slashes outside its vertical range", nav.opponent.CurrentHealth == outsideHealth);
            CheckThat("Repeated Dismantle breaks the scenery target", prop != null && !prop.gameObject.activeSelf);
            StageAim(18f);
            yield return new WaitForSeconds(0.65f);
            CheckThat("Reentering the range resumes the slashes", domain.IsActive
                && nav.opponent.CurrentHealth < outsideHealth);
            nav.player.ApplyDamage(100);
            yield return null; yield return null;
            CheckThat("Caster defeat clears domain and its shrine without another slash", !domain.IsActive
                && shrine == null && FindAnyObjectByType<DomainField>() == null && nav.duel.Outcome == DuelOutcome.Defeat);
        }

        private IEnumerator VerifyAirCombat()
        {
            FindAnyObjectByType<LocalDuelMenu>().gojoButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.GojoScene);
            QuietOpponent(); Input(); yield return null; yield return null;
            var nav = Nav();
            var motor = nav.player.GetComponent<PlayerMotor>();
            var energy = nav.player.GetComponent<CursedEnergy>();
            CheckThat("The local arena floor is 1500 metres wide and common dash is disabled",
                Mathf.Abs(GameObject.Find("Floor").transform.localScale.x - CityArena.Size) < 0.01f
                && Mathf.Abs(GameObject.Find("Floor").transform.localScale.z - CityArena.Size) < 0.01f
                && !motor.TryDash(Vector3.forward) && energy.CurrentEnergy == 1000);
            StageAim(5f);
            Input(new[] { Key.Space });
            yield return new WaitForSeconds(0.52f);
            Input(); yield return null; yield return null;
            float hover = nav.player.transform.position.y;
            yield return new WaitForSeconds(0.32f);
            CheckThat("Gojo rises and maintains altitude without an input",
                motor.IsAirborne && hover > 2f && Mathf.Abs(nav.player.transform.position.y - hover) < 0.05f);
            Place(nav.player.transform, new Vector3(CityArena.HalfSize - 2f, hover, 0f), Vector3.forward);
            Physics.SyncTransforms();
            nav.player.GetComponent<CharacterController>().Move(Vector3.right * 6f);
            CheckThat("The enlarged wall contains airborne movement", nav.player.transform.position.x > CityArena.HalfSize - 2f
                && nav.player.transform.position.x < CityArena.HalfSize);
            Input(new[] { Key.LeftAlt });
            yield return new WaitForSeconds(0.65f);
            Input(); yield return null;
            CheckThat("Gojo can descend and land", !motor.IsAirborne);
            Vector2 aim = StageAim(5f);
            yield return null; yield return null;
            aim = Camera.main.WorldToScreenPoint(nav.opponent.transform.position + Vector3.up);
            Vector3 start = nav.player.transform.position;
            Input(new[] { Key.X }, position: aim);
            yield return new WaitForSeconds(0.15f);
            Input(position: aim); yield return null; yield return null;
            CheckThat("Gojo cannot move with X without an Ao field", Vector3.Distance(start, nav.player.transform.position) < 0.06f);
            yield return PressAt(Key.Q, aim);
            var heldAo = Hands().ao;
            var rangeView = Camera.main.GetComponent<PrototypeCamera>();
            float cameraDistance = rangeView.CurrentDistance;
            Input(new[] { Key.LeftShift }, position: aim, scroll: 120f);
            yield return null; yield return null;
            Input(position: aim); yield return null; yield return null;
            CheckThat("Shift wheel raises Ao range from 12 to 14 without camera zoom",
                Mathf.Approximately(heldAo.SelectedRange, 14f)
                && Mathf.Abs(rangeView.CurrentDistance - cameraDistance) < 0.2f
                && !rangeView.IsFirstPerson);
            yield return PressAt(Key.Q, aim);
            var blue = Hands().ao.ActiveOrb;
            bool movingBlue = blue != null && blue.IsLaunched && !blue.IsPersistent;
            Vector3 chaseStart = nav.player.transform.position;
            Input(new[] { Key.X }, position: aim);
            yield return new WaitForSeconds(0.09f);
            Input(position: aim); yield return null;
            CheckThat("X can chase an Ao that is still flying",
                movingBlue && Vector3.Distance(chaseStart, nav.player.transform.position) > 0.6f);
            float fieldDeadline = Time.time + 1.5f;
            yield return new WaitUntil(() => blue == null || blue.IsPersistent || Time.time >= fieldDeadline);
            CheckThat("Real Ao impact leaves a field for movement", blue != null && blue.IsPersistent);
            if (blue != null && blue.IsPersistent)
            {
                Vector3 fieldPosition = blue.transform.position;
                float distance = Vector3.Distance(nav.player.transform.position, fieldPosition);
                Input(new[] { Key.X }, position: aim);
                yield return new WaitForSeconds(0.15f);
                Input(position: aim); yield return null;
                CheckThat("X pulls Gojo rapidly toward his own active Ao",
                    Vector3.Distance(nav.player.transform.position, fieldPosition) < distance - 1.2f
                    && energy.CurrentEnergy == 975);
            }
            // An unobstructed second Ao can settle while the first field remains active.
            bool preparedAgain = heldAo.TryToggle(nav.player.transform.position + Vector3.back * 19f);
            CheckThat("A new Ao can be held while the previous field remains active",
                preparedAgain && heldAo.State == SpellState.Holding && blue != null && blue.IsPersistent);
            if (preparedAgain)
            {
                SpellOrb rangeOrb = heldAo.ActiveOrb;
                float chantDeadline = Time.time + 4f;
                yield return new WaitUntil(() => heldAo.ReadyToRelease || Time.time >= chantDeadline);
                Vector3 rangeStart = rangeOrb != null ? rangeOrb.transform.position : Vector3.zero;
                bool launchedAgain = heldAo.TryToggle(nav.player.transform.position + Vector3.back * 19f);
                float arrivalDeadline = Time.time + 1.8f;
                yield return new WaitUntil(() => rangeOrb == null || rangeOrb.IsPersistent || Time.time >= arrivalDeadline);
                CheckThat("Ao becomes an airborne field after its 14m range limit",
                    launchedAgain && rangeOrb != null && rangeOrb.IsPersistent
                    && Mathf.Abs(Vector3.Distance(rangeStart, rangeOrb.transform.position) - 14f) < 0.45f
                    && blue != null && blue.IsPersistent && blue.ConfiguredPullRadius == 15f);
            }

            StageAim(10f);
            Input(new[] { Key.Space });
            yield return new WaitForSeconds(0.52f);
            Input(); yield return null; yield return null;
            aim = Camera.main.WorldToScreenPoint(nav.opponent.transform.position + Vector3.up);
            yield return PressAt(Key.E, aim);
            var akaGuide = Hands().akaAim;
            CheckThat("Gojo's held Aka guide points downward from the airborne cast origin",
                akaGuide.enabled && akaGuide.GetPosition(1).y < akaGuide.GetPosition(0).y - 0.5f);
            float aoRangeBeforeAka = Hands().ao.SelectedRange;
            Input(new[] { Key.LeftShift }, position: aim, scroll: -120f);
            yield return null; yield return null;
            Input(position: aim); yield return null; yield return null;
            CheckThat("Shift wheel lowers Aka range independently of Ao",
                Mathf.Approximately(Hands().aka.SelectedRange, 10f)
                && Mathf.Approximately(Hands().ao.SelectedRange, aoRangeBeforeAka));
            yield return Snapshot("gojo-air-aim");
            var gojoRig = Camera.main.GetComponent<PrototypeCamera>();
            yield return ZoomToFirstPerson(gojoRig);
            Input(delta: new Vector2(0f, -150f)); yield return null; yield return null;
            Input(); yield return new WaitForEndOfFrame();
            CheckThat("Airborne Gojo can zoom to first person while holding Aka",
                gojoRig.IsFirstPerson && motor.IsAirborne && Hands().aka.State == SpellState.Holding && !akaGuide.enabled);
            yield return Snapshot("gojo-first-person");
            nav.controls.TrySetPaused(true);
            nav.pauseReturnButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SelectionScene);

            FindAnyObjectByType<LocalDuelMenu>().sukunaButton.onClick.Invoke();
            yield return WaitScene(LocalDuelMenu.SukunaScene);
            QuietOpponent(); Input(); yield return null; yield return null;
            nav = Nav();
            motor = nav.player.GetComponent<PlayerMotor>();
            energy = nav.player.GetComponent<CursedEnergy>();
            StageAim(8f);
            int startEnergy = energy.CurrentEnergy;
            CheckThat("Sukuna can dash for 10 energy and shares the cooldown", motor.TryAerialDash(Vector3.forward)
                && energy.CurrentEnergy == startEnergy - 10 && !motor.TryAerialDash(Vector3.forward));
            Input(new[] { Key.Space });
            yield return new WaitForSeconds(0.43f);
            float firstHeight = nav.player.transform.position.y;
            yield return new WaitForSeconds(0.22f);
            CheckThat("Holding Space keeps raising Sukuna", firstHeight > 4f
                && nav.player.transform.position.y > firstHeight + 1.5f);
            Input(); yield return null; yield return null;
            float hoverHeight = nav.player.transform.position.y;
            yield return new WaitForSeconds(0.35f);
            CheckThat("Sukuna hovers when Space is released", motor.IsAirborne
                && Mathf.Abs(nav.player.transform.position.y - hoverHeight) < 0.06f);
            float slashY = 0f;
            nav.opponent.Damaged += result =>
            {
                if (result.Attack.Kind == AttackKind.Dismantle) slashY = result.Attack.Direction.y;
            };
            var opponentBounds = nav.opponent.GetComponent<CharacterController>().bounds;
            var nearTarget = opponentBounds.center + Camera.main.transform.right * (opponentBounds.extents.x + 0.12f);
            aim = Camera.main.WorldToScreenPoint(nearTarget);
            Input(position: aim); yield return null; yield return null;
            var guide = nav.player.transform.Find("Dismantle aim")?.GetComponent<LineRenderer>();
            var reticle = nav.player.transform.Find("Aim reticle")?.GetComponent<LineRenderer>();
            CheckThat("Air aim assists a near miss and the Dismantle guide angles down to the target",
                reticle != null && reticle.enabled && reticle.sharedMaterial.color.g > 0.98f
                && guide != null && guide.enabled && guide.GetPosition(1).y < guide.GetPosition(0).y - 0.5f);
            var inputReader = nav.player.GetComponent<PlayerInputReader>();
            Vector3 reticleCenter = Vector3.zero;
            for (int i = 0; i < reticle.positionCount; i++) reticleCenter += reticle.GetPosition(i);
            reticleCenter /= reticle.positionCount;
            CheckThat("Airborne reticle projects the resolved aim point",
                Vector2.Distance(Camera.main.WorldToScreenPoint(reticleCenter),
                    Camera.main.WorldToScreenPoint(inputReader.ResolvedAimPoint)) < 1.5f);
            yield return Snapshot("sukuna-air-aim");
            Input(new[] { Key.Q }, position: aim); yield return null; yield return null;
            yield return Snapshot("sukuna-visible-dismantle");
            Input(position: aim);
            yield return new WaitForSeconds(0.35f);
            CheckThat("Airborne Dismantle aims downward and hits a ground opponent",
                slashY < -0.1f && nav.opponent.CurrentHealth == 70, $"Y {slashY}, HP {nav.opponent.CurrentHealth}");
            Input(new[] { Key.LeftAlt });
            yield return new WaitForSeconds(1f);
            Input(); yield return null;
            CheckThat("Sukuna lands after holding Alt", !motor.IsAirborne);
            yield return VerifyFirstPerson();
        }

        private IEnumerator ZoomToFirstPerson(PrototypeCamera rig)
        {
            for (int i = 0; i < 6 && !rig.IsFirstPerson; i++)
            {
                Input(scroll: 360f);
                yield return null; yield return null;
            }
            Input(); yield return null; yield return null;
        }

        private IEnumerator VerifyFirstPerson()
        {
            var nav = Nav();
            StageAim(6f);
            var view = Camera.main;
            var rig = view.GetComponent<PrototypeCamera>();
            var body = nav.player.GetComponentInChildren<SkinnedMeshRenderer>();
            float nearClip = view.nearClipPlane;
            yield return ZoomToFirstPerson(rig);
            Vector3 eye = view.transform.position - nav.player.transform.position;
            CheckThat("Maximum wheel zoom reaches eye level and hides the local body",
                rig.IsFirstPerson && eye.y > 1.2f && eye.y < 2f && Vector3.ProjectOnPlane(eye, Vector3.up).sqrMagnitude < 0.001f
                && body != null && body.forceRenderingOff && Cursor.lockState == CursorLockMode.Locked && !Cursor.visible);
            if (!rig.IsFirstPerson) yield break;

            int previousHealth = nav.opponent.CurrentHealth;
            yield return KeyPress(Key.Q);
            yield return new WaitForSeconds(0.28f);
            CheckThat("First-person center aim fires a Dismantle that hits the opponent",
                nav.opponent.CurrentHealth == previousHealth - 30, nav.opponent.CurrentHealth);
            var inputReader = nav.player.GetComponent<PlayerInputReader>();
            var firstReticle = nav.player.transform.Find("Aim reticle").GetComponent<LineRenderer>();
            Vector3 firstCenter = Vector3.zero;
            for (int i = 0; i < firstReticle.positionCount; i++) firstCenter += firstReticle.GetPosition(i);
            firstCenter /= firstReticle.positionCount;
            CheckThat("First-person reticle projects the actual resolved aim point",
                firstReticle.enabled && Vector2.Distance(view.WorldToScreenPoint(firstCenter),
                    view.WorldToScreenPoint(inputReader.ResolvedAimPoint)) < 1.5f);

            Vector3 beforeLook = view.transform.forward;
            Input(delta: new Vector2(100f, 65f)); yield return null; yield return null;
            Input(); yield return null;
            CheckThat("First-person mouse look changes yaw and pitch", Vector3.Angle(beforeLook, view.transform.forward) > 8f
                && view.transform.forward.y > 0.05f);
            Input(new[] { Key.Space, Key.W }); yield return new WaitForSeconds(0.18f);
            Input(); yield return null; yield return new WaitForEndOfFrame();
            Vector3 airEye = view.transform.position - nav.player.transform.position;
            var reticle = nav.player.transform.Find("Aim reticle").GetComponent<LineRenderer>();
            Vector3 reticleEdge = view.WorldToScreenPoint(reticle.GetPosition(0));
            CheckThat("The eye and center reticle follow the player during an air step",
                nav.player.transform.position.y > 0.5f && Vector3.Distance(eye, airEye) < 0.02f
                && reticle.enabled && Vector2.Distance(reticleEdge, view.pixelRect.center) < 12f,
                $"Height {nav.player.transform.position.y:F2}, eye shift {Vector3.Distance(eye, airEye):F3}, reticle {Vector2.Distance(reticleEdge, view.pixelRect.center):F1}px");
            Input(delta: new Vector2(-100f, -185f)); yield return null; yield return null;
            Input();
            yield return Snapshot("sukuna-first-person");

            nav.controls.TrySetPaused(true); yield return null; yield return null;
            CheckThat("Pause releases the cursor while preserving first-person view",
                rig.IsFirstPerson && Cursor.lockState != CursorLockMode.Locked && Cursor.visible);
            nav.controls.TrySetPaused(false); Input(); yield return null; yield return null;
            CheckThat("Resume recaptures first-person mouse look", Cursor.lockState == CursorLockMode.Locked && !Cursor.visible);
            Input(scroll: -120f); yield return null; yield return null;
            Input(); yield return null; yield return null;
            CheckThat("One wheel notch restores third person, the local body and the cursor",
                !rig.IsFirstPerson && rig.CurrentDistance >= 6f && Mathf.Approximately(view.nearClipPlane, nearClip)
                && body != null && !body.forceRenderingOff && Cursor.lockState != CursorLockMode.Locked && Cursor.visible);
        }

        private IEnumerator PressAt(Key key, Vector2 point)
        {
            Input(new[] { key }, position: point); yield return null; yield return null;
            Input(position: point); yield return null; yield return null;
        }

        private static Rect ScreenRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void CheckSelectionLayout(LocalDuelMenu menu)
        {
            Canvas.ForceUpdateCanvases();
            var content = menu.transform.Find("Selection content");
            var buttons = content == null ? Array.Empty<UnityEngine.UI.Button>()
                : content.GetComponentsInChildren<UnityEngine.UI.Button>();
            string size = $"{Screen.width}x{Screen.height}";
            CheckThat("Selection layout has four independent actions " + size,
                content != null && buttons.Length == 4 && buttons.All(b => b.interactable));
            if (content == null) return;
            var elements = new List<RectTransform>();
            foreach (Transform child in content)
                if (child.GetComponent<TMP_Text>() != null || child.GetComponent<UnityEngine.UI.Button>() != null)
                    elements.Add((RectTransform)child);

            bool visible = elements.All(e =>
            {
                Rect rect = ScreenRect(e);
                return rect.xMin >= -1f && rect.yMin >= -1f
                    && rect.xMax <= Screen.width + 1f && rect.yMax <= Screen.height + 1f;
            });
            CheckThat("Selection content inside screen " + size, visible);
            bool clear = true;
            for (int i = 0; i < elements.Count; i++)
                for (int j = i + 1; j < elements.Count; j++)
                    clear &= !ScreenRect(elements[i]).Overlaps(ScreenRect(elements[j]));
            CheckThat("Selection text and buttons do not overlap " + size, clear);
            var oversized = new List<string>();
            foreach (var label in content.GetComponentsInChildren<TMP_Text>())
            {
                Vector2 rect = label.rectTransform.rect.size;
                Vector2 preferred = label.GetPreferredValues(label.text, rect.x, 0f);
                if (preferred.y > rect.y + 2f)
                    oversized.Add(label.name + ": " + preferred.y.ToString("F1") + " / " + rect.y.ToString("F1"));
            }
            CheckThat("Selection text fits assigned height " + size, oversized.Count == 0, string.Join("; ", oversized));
            CheckThat("Selection has explicit focus links " + size,
                menu.gojoButton.navigation.selectOnRight == menu.sukunaButton
                && buttons.All(b => b.navigation.mode == UnityEngine.UI.Navigation.Mode.Explicit
                    && (b.navigation.selectOnUp != null || b.navigation.selectOnDown != null)));
        }

        private IEnumerator Run()
        {
            Input(); yield return null; yield return null;
            VerifyCinematicCameraModel();
            VerifyAdaptiveFraming();
            // Test actual Unity projection with a displaced/rolled render camera.
            var aimCameraObject = new GameObject("QA aim projection camera");
            var aimCamera = aimCameraObject.AddComponent<Camera>();
            aimCamera.enabled = false;
            aimCamera.pixelRect = new Rect(0f, 0f, 1280f, 720f);
            aimCamera.fieldOfView = 62f;
            aimCamera.aspect = 1280f / 720f;
            Vector3 aimActor = new Vector3(0f, 300f, 0f);
            Quaternion aimRotation = Quaternion.Euler(-32f, 125f, 0f);
            Vector2 aimAngles = DuelCameraOrbit.NetworkAimAngles(aimRotation * Vector3.forward);
            CheckThat("Aim yaw/pitch round-trips without roll",
                Quaternion.Angle(aimRotation,
                    DuelCameraOrbit.NetworkAimRotation(aimAngles.x, aimAngles.y)) < .05f);
            bool aimParity = true;
            foreach (bool eye in new[] { false, true })
            {
                Ray ray = DuelCameraOrbit.AimRay(aimActor, aimRotation, eye, 1.65f);
                Vector3 endpoint = DuelCameraOrbit.NetworkAimPoint(aimActor,
                    aimAngles.x, aimAngles.y, eye, 1.65f);
                aimParity &= Vector3.Distance(endpoint, ray.GetPoint(DuelCameraOrbit.AimDistance)) < .003f;
            }
            CheckThat("First and third person share authoritative NGO aim geometry", aimParity);
            Ray aimRay = DuelCameraOrbit.AimRay(aimActor, aimRotation, false, 1.65f);
            Vector3 aimEndpoint = aimRay.GetPoint(DuelCameraOrbit.AimDistance);
            aimCamera.transform.SetPositionAndRotation(aimRay.origin - aimRay.direction * 6f, aimRotation);
            Vector3 stableScreen = DuelCameraOrbit.AimScreenPoint(aimCamera, aimEndpoint);
            aimCamera.transform.position += aimRotation * new Vector3(.4f, -.2f, -.3f);
            aimCamera.transform.rotation *= Quaternion.Euler(0f, 0f, 1.6f);
            aimCamera.fieldOfView = 75f;
            Vector3 shiftedScreen = DuelCameraOrbit.AimScreenPoint(aimCamera, aimEndpoint);
            CheckThat("Projected aim follows final camera offset and FOV",
                Vector2.Distance(stableScreen, shiftedScreen) > .5f
                && Vector3.Distance(aimCamera.ScreenToWorldPoint(shiftedScreen), aimEndpoint) < .02f);
            CheckThat("Camera effects leave actor aim and launch direction unchanged",
                Vector3.Distance(aimEndpoint, DuelCameraOrbit.NetworkAimPoint(aimActor,
                    aimAngles.x, aimAngles.y, false, 1.65f)) < .003f
                && Vector3.Angle(SpellOrb.DirectionTo(aimActor, aimEndpoint, true, Vector3.forward),
                    aimEndpoint - aimActor) < .05f);
            UnityEngine.Object.Destroy(aimCameraObject);

            CheckThat("Combo early buffer extends normal grace by 120ms",
                Mathf.Abs(GojoTwoHitCombo.BufferWindow(.3f) - .42f) < .001f);
            CheckThat("Combo early input accepted within extended window only",
                GojoTwoHitCombo.InsideBufferWindow(.36f, .3f)
                && !GojoTwoHitCombo.InsideBufferWindow(.43f, .3f));
            CheckThat("Combo respects zero window and existing larger configured grace",
                !GojoTwoHitCombo.InsideBufferWindow(0f, 0f)
                && Mathf.Approximately(GojoTwoHitCombo.BufferWindow(.5f), .5f));

            if (settingsPersistence)
            {
                yield return VerifySettingsPersistence();
                Finish(true, null);
                yield break;
            }
            if (simpleDomainOnly)
            {
                yield return VerifySimpleDomain();
                Finish(true, null);
                yield break;
            }
            CheckThat("Selection has no running combat", FindAnyObjectByType<PlayerInputReader>() == null);
            yield return Snapshot("selection");
            var menu = FindAnyObjectByType<LocalDuelMenu>();
            CheckThat("Both selection buttons wired", menu != null && menu.gojoButton != null && menu.sukunaButton != null);
            CheckThat("Selection opens with keyboard focus",
                UnityEngine.EventSystems.EventSystem.current != null
                && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == menu.gojoButton.gameObject);
            CheckSelectionLayout(menu);
            if (!Application.isEditor)
            {
                var initialSize = new Vector2Int(Screen.width, Screen.height);
                var alternate = initialSize.x == 1280 && initialSize.y == 720
                    ? new Vector2Int(1024, 768) : new Vector2Int(1280, 720);
                Screen.SetResolution(alternate.x, alternate.y, FullScreenMode.Windowed);
                yield return new WaitForSecondsRealtime(.6f);
                CheckThat("Selection alternate desktop resolution applied",
                    Screen.width == alternate.x && Screen.height == alternate.y, $"{Screen.width}x{Screen.height}");
                CheckSelectionLayout(menu);
                Screen.SetResolution(initialSize.x, initialSize.y, FullScreenMode.Windowed);
                yield return new WaitForSecondsRealtime(.6f);
            }
            // Hold the click and Q across the scene transition.
            Input(new[] { Key.Q, Key.G, Key.H }, true); yield return null;
            menu.gojoButton.onClick.Invoke();
            CheckThat("Duplicate start rejected", menu.IsLoading && !menu.TryStart(CombatCharacter.Sukuna));
            CheckThat("Loading guards all four actions",
                menu.transform.Find("Selection content").GetComponentsInChildren<UnityEngine.UI.Button>()
                    .All(b => !b.interactable));
            yield return WaitScene(LocalDuelMenu.GojoScene);
            var nav = Nav(); QuietOpponent();
            CheckThat("Selection click and Q do not leak", nav.player.GetComponent<GojoTwoHitCombo>().StartedAttacks == 0
                && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 1000 && Hands().ao.State == SpellState.Empty
                && PracticeSessionControls.BlocksInput(nav.player)
                && (!nav.TryGetComponent(out DuelDomain domain) || !domain.IsActive));
            Input(); yield return null; yield return null; yield return null;
            Fresh(CombatCharacter.Gojo);
            yield return VerifySettingsMenu();
            var ai = nav.opponent.GetComponent<PracticeOpponent>();
            Vector3 initial = nav.opponent.transform.position;
            ai.SetPassive(false); yield return new WaitForSecondsRealtime(1.4f);
            CheckThat("Existing opponent AI advances", Vector3.Distance(initial, ai.transform.position) > 0.1f);
            ai.SetPassive(true);
            Input(position: StageAim(5f)); yield return null; yield return null;
            yield return Snapshot("gojo-duel");
            CheckThat("Gojo HUD uses actual ingredient costs", SpellLabel("Ao State").Contains("5")
                && SpellLabel("Aka State").Contains("10"));
            CheckSpellLayout(CombatCharacter.Gojo);
            yield return KeyPress(Key.Q);
            CheckThat("Ao HUD reports chanting, not launch-ready", SpellLabel("Ao State").Contains("영창 중"));
            yield return KeyPress(Key.E);
            var hands = Hands();
            float ingredientsDeadline = Time.realtimeSinceStartup + 15f;
            yield return new WaitUntil(() => (hands.ao.ReadyToRelease && hands.aka.ReadyToRelease)
                || Time.realtimeSinceStartup >= ingredientsDeadline);
            CheckThat("Gojo Q and E create both held ingredients after chanting", hands.ao.ReadyToRelease
                && hands.aka.ReadyToRelease && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 985);
            yield return null; yield return null;
            CheckThat("Gojo HUD reports both release-ready and fusion-ready",
                SpellLabel("Ao State").Contains("발사 가능")
                && SpellLabel("Aka State").Contains("발사 가능")
                && SpellLabel("Purple State").Contains("합성 가능"));
            yield return KeyPress(Key.F);
            CheckThat("Gojo F combines Purple", hands.murasaki.State == SpellState.Holding);
            CheckThat("Fusion HUD reports chanting and prevents ingredient creation guidance",
                SpellLabel("Purple State").Contains("영창 중")
                && SpellLabel("Ao State").Contains("사용 중"));
            CheckThat("Held fusion staged for restart", hands.murasaki.State == SpellState.Holding
                && FindObjectsByType<SpellOrb>().Length == 1);
            var gojoInfinity = nav.player.GetComponent<InfinityDefense>();
            yield return KeyPress(Key.C);
            yield return new WaitForSeconds(2.25f);
            CheckThat("Gojo C keeps Infinity active without upkeep",
                gojoInfinity.IsActive && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 983);
            yield return KeyPress(Key.C);
            CheckThat("Gojo C turns Infinity off without spending",
                !gojoInfinity.IsActive && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 983);
            CheckThat("Infinity HUD displays actual remaining cooldown", gojoInfinity.CooldownRemaining > 0f
                && SpellLabel("Defense State").Contains("대기"));
            nav.controls.TrySetPaused(true);
            int energyBefore = nav.player.GetComponent<CursedEnergy>().CurrentEnergy;
            yield return KeyPress(Key.E);
            CheckThat("Pause blocks spell input", nav.player.GetComponent<CursedEnergy>().CurrentEnergy == energyBefore);
            CheckThat("Paused HUD reports pause", SpellLabel("Ao State").Contains("일시정지"));
            yield return Snapshot("gojo-pause");
            var previous = nav.player;
            nav.controls.RestartButton.onClick.Invoke();
            yield return WaitReplacement(previous);
            QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Gojo);
            nav = Nav(); Input(position: StageAim(10f)); yield return null; yield return null;
            yield return KeyPress(Key.Q);
            hands = Hands();
            float aoDeadline = Time.realtimeSinceStartup + 8f;
            yield return new WaitUntil(() => hands.ao.ReadyToRelease || Time.realtimeSinceStartup >= aoDeadline);
            CheckThat("Ao finishes its chant before launch", hands.ao.ReadyToRelease);
            yield return KeyPress(Key.Q); yield return KeyPress(Key.E);
            CheckThat("Held Aka and active Ao staged for restart", hands.aka.State == SpellState.Holding
                && (hands.ao.State == SpellState.Flying || hands.ao.State == SpellState.Persistent)
                && FindObjectsByType<SpellOrb>().Length == 2,
                hands.ao.State + "/" + hands.aka.State);
            nav.controls.TrySetPaused(true); previous = nav.player;
            nav.controls.RestartButton.onClick.Invoke(); yield return WaitReplacement(previous);
            QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Gojo);
            nav = Nav();
            var combo = nav.player.GetComponent<GojoTwoHitCombo>();
            var punch = nav.player.GetComponent<PunchAttack>();
            CheckThat("First attack staged for cancellation", combo.RequestPunch());
            float cancelDeadline = Time.realtimeSinceStartup + 3f;
            yield return new WaitUntil(() => !punch.IsAttacking
                || punch.WindupDuration + punch.RecoveryDuration - punch.AttackElapsed <= .38f
                || Time.realtimeSinceStartup >= cancelDeadline);
            CheckThat("Extended recovery window accepts a single real combo input",
                punch.IsAttacking && combo.RequestPunch() && combo.FollowupBuffered);
            int canceledStarts = combo.StartedAttacks;
            punch.CancelAttack();
            yield return null; yield return null;
            CheckThat("Canceled strike discards buffered followup without starting it",
                !combo.FollowupBuffered && !punch.IsAttacking && combo.Stage == -1
                && combo.StartedAttacks == canceledStarts);
            CheckThat("First attack staged for restart", combo.RequestPunch());
            float bufferDeadline = Time.realtimeSinceStartup + 3f;
            yield return new WaitUntil(() => !punch.IsAttacking
                || punch.WindupDuration + punch.RecoveryDuration - punch.AttackElapsed <= .27f
                || Time.realtimeSinceStartup >= bufferDeadline);
            CheckThat("Buffered six-hit followup staged", punch.IsAttacking && combo.RequestPunch() && combo.FollowupBuffered);
            int bufferedStarts = combo.StartedAttacks;
            CheckThat("Repeated click cannot fill more than one followup slot",
                !combo.RequestPunch() && combo.FollowupBuffered && combo.StartedAttacks == bufferedStarts);
            nav.controls.TrySetPaused(true);
            CheckThat("Paused request cannot consume or add a combo input",
                !combo.RequestPunch() && combo.FollowupBuffered && combo.StartedAttacks == bufferedStarts);
            previous = nav.player;
            nav.controls.RestartButton.onClick.Invoke(); yield return WaitReplacement(previous);
            QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Gojo);
            nav = Nav(); nav.opponent.ApplyDamage(nav.opponent.MaximumHealth); yield return null; yield return null;
            CheckThat("Victory latches and blocks combat", nav.duel.Outcome == DuelOutcome.Victory
                && !nav.player.GetComponent<PlayerInputReader>().enabled && nav.player.IsDamageStopped);
            CheckResultView(nav, DuelOutcome.Victory, "승리", nav.player.CurrentHealth,
                nav.opponent.CurrentHealth);
            yield return Snapshot("gojo-victory");
            previous = nav.player; nav.rematchButton.onClick.Invoke(); yield return WaitReplacement(previous);
            QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Gojo);
            nav = Nav(); nav.player.ApplyDamage(nav.player.MaximumHealth); yield return null; yield return null;
            CheckThat("Defeat latches", nav.duel.Outcome == DuelOutcome.Defeat);
            CheckResultView(nav, DuelOutcome.Defeat, "패배", nav.player.CurrentHealth,
                nav.opponent.CurrentHealth);
            previous = nav.player; yield return KeyPress(Key.R); yield return WaitReplacement(previous);
            QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Gojo);
            nav = Nav(); nav.player.ApplyDamage(nav.player.MaximumHealth); nav.opponent.ApplyDamage(nav.opponent.MaximumHealth); yield return null; yield return null;
            CheckThat("Same-frame double KO draws", nav.duel.Outcome == DuelOutcome.Draw);
            CheckResultView(nav, DuelOutcome.Draw, "무승부", nav.player.CurrentHealth,
                nav.opponent.CurrentHealth);
            nav.resultReturnButton.onClick.Invoke(); yield return WaitScene(LocalDuelMenu.SelectionScene);
            CheckThat("Result return clears combat and time", FindAnyObjectByType<Health>() == null
                && FindObjectsByType<SpellOrb>().Length == 0 && Mathf.Approximately(Time.timeScale, 1f) && !AudioListener.pause);

            menu = FindAnyObjectByType<LocalDuelMenu>();
            yield return ClickButton(menu.sukunaButton, new[] { Key.Q });
            yield return WaitScene(LocalDuelMenu.SukunaScene);
            nav = Nav(); QuietOpponent();
            CheckThat("Sukuna selection input does not leak", nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 4000
                && !nav.player.GetComponent<DismantleAttack>().HasActiveShots && !nav.player.GetComponent<PunchAttack>().IsAttacking);
            Input(); yield return null; yield return null; yield return null; Fresh(CombatCharacter.Sukuna);
            if (checkSukunaMotion) yield return VerifyReactions(nav.player);
            CheckThat("Sukuna HUD displays actual 15 and 25 CE costs",
                SpellLabel("Ao State").Contains("15") && SpellLabel("Aka State").Contains("25"));
            CheckSpellLayout(CombatCharacter.Sukuna);
            CheckThat("Sukuna HUD has no Gojo technique instructions", FindObjectsByType<TMP_Text>()
                .Where(t => t.name == "Ao State" || t.name == "Aka State" || t.name == "Purple State")
                .All(t => !t.text.Contains("AO ") && !t.text.Contains("AKA ") && !t.text.Contains("PURPLE")));
            Input(position: StageAim(4f)); yield return null; yield return null;
            // Keep the explicit target position while injecting keyboard state.
            // Sample the rendered reticle only after camera and input LateUpdate.
            yield return new WaitForEndOfFrame();
            var aimView = Camera.main;
            var aimInput = nav.player.GetComponent<PlayerInputReader>();
            var aimReticle = nav.player.transform.Find("Aim reticle")?.GetComponent<LineRenderer>();
            Vector3 displayedCenter = Vector3.zero;
            if (aimReticle != null)
            {
                for (int i = 0; i < aimReticle.positionCount; i++) displayedCenter += aimReticle.GetPosition(i);
                displayedCenter /= aimReticle.positionCount;
            }
            float reticleError = Vector2.Distance(aimView.WorldToScreenPoint(displayedCenter),
                aimView.WorldToScreenPoint(aimInput.ResolvedAimPoint));
            CheckThat("Live Sukuna reticle matches the resolved aim point",
                aimReticle != null && aimReticle.enabled && reticleError < 1.5f,
                $"Present {aimReticle != null}; enabled {aimReticle?.enabled}; show {aimInput.ShowsAim}; error {reticleError:F3}px; projected {aimView.WorldToScreenPoint(aimInput.ResolvedAimPoint)}");
            var aim = Camera.main.WorldToScreenPoint(nav.opponent.transform.position);
            Input(new[] { Key.Q }, position: aim); yield return null; yield return null;
            CheckThat("Sukuna Q spends 15 CE", nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 3985);
            CheckThat("Dismantle HUD displays active cooldown", SpellLabel("Ao State").Contains("대기"));
            var shots = FindObjectsByType<SpellOrb>();
            CheckThat("Dismantle has no globally visible or audible flight components", shots.Length > 0
                && shots.All(s => s.GetComponentsInChildren<Renderer>(true).Length == 0
                && s.GetComponentsInChildren<Light>(true).Length == 0 && s.GetComponentsInChildren<AudioSource>(true).Length == 0));
            Input(position: aim); yield return new WaitForSecondsRealtime(0.35f);
            CheckThat("Dismantle deals existing 30 damage", nav.opponent.CurrentHealth == 970, nav.opponent.CurrentHealth);
            // A 1.20 m centre distance leaves a 0.30 m gap between the two 0.45 m bodies.
            Input(position: StageAim(1.20f)); yield return null; yield return null;
            aim = Camera.main.WorldToScreenPoint(nav.opponent.transform.position);
            Input(new[] { Key.E }, position: aim); yield return null; yield return null;
            Input(position: aim);
            float cleaveDeadline = Time.realtimeSinceStartup + .75f;
            yield return new WaitUntil(() => nav.opponent.CurrentHealth < 970 || Time.realtimeSinceStartup >= cleaveDeadline);
            CheckThat("Cleave deals 80 damage for 25 CE", nav.opponent.CurrentHealth == 890
                && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 3960,
                $"HP {nav.opponent.CurrentHealth}; CE {nav.player.GetComponent<CursedEnergy>().CurrentEnergy}");
            var cleaveEffects = nav.opponent.GetComponentsInChildren<CleaveHitVisual>();
            var contactSlashes = cleaveEffects.Length == 1
                ? cleaveEffects[0].GetComponentsInChildren<LineRenderer>() : Array.Empty<LineRenderer>();
            CheckThat("Cleave shows exactly three red contact slashes",
                cleaveEffects.Length == 1 && contactSlashes.Length == 3
                && contactSlashes.All(line => line.positionCount == 2
                    && line.sharedMaterial != null && line.sharedMaterial.color == DuelAimVisuals.SukunaSlashColor),
                cleaveEffects.Length + " effects / " + contactSlashes.Length + " red lines");
            CaptureSnapshot("sukuna-cleave-triple");
            yield return new WaitForSecondsRealtime(0.4f);
            CheckThat("Cleave contact slashes expire after impact",
                nav.opponent.GetComponentsInChildren<CleaveHitVisual>().Length == 0);
            yield return new WaitUntil(() => !nav.player.GetComponent<CleaveAttack>().IsAttacking);
            yield return KeyPress(Key.C);
            var amplification = nav.player.GetComponent<DomainAmplification>();
            CheckThat("Sukuna C activates amplification", amplification.IsActive);
            CheckThat("Amplification HUD shows why offensive techniques are blocked",
                SpellLabel("Ao State").Contains("영역전연")
                && SpellLabel("Aka State").Contains("영역전연")
                && SpellLabel("Purple State").Contains("작동 중"));
            yield return KeyPress(Key.Q);
            CheckThat("Amplification blocks Dismantle", !nav.player.GetComponent<DismantleAttack>().HasActiveShots);
            yield return KeyPress(Key.C);
            CheckThat("Sukuna C deactivates amplification", !amplification.IsActive);
            energyBefore = nav.player.GetComponent<CursedEnergy>().CurrentEnergy;
            if (nav.player.GetComponent<MahoragaSummon>() == null)
            {
                yield return KeyPress(Key.F);
                CheckThat("Sukuna F does not invoke Gojo fusion", nav.player.GetComponent<CursedEnergy>().CurrentEnergy == energyBefore
                    && FindAnyObjectByType<GojoSpellHands>() == null);
            }
            Input(position: StageAim(5f)); yield return null; yield return null;
            yield return Snapshot("sukuna-duel");
            var beforeAttacks = nav.player.GetComponent<GojoTwoHitCombo>().StartedAttacks;
            Input(click: true); yield return null; yield return null; Input(); yield return null;
            CheckThat("Sukuna basic punch reaches existing combo", nav.player.GetComponent<GojoTwoHitCombo>().StartedAttacks == beforeAttacks + 1);
            nav.controls.TrySetPaused(true); yield return Snapshot("sukuna-pause");
            nav.pauseReturnButton.onClick.Invoke(); yield return WaitScene(LocalDuelMenu.SelectionScene);
            CheckThat("Paused return restores time, audio and clears attacks", Mathf.Approximately(Time.timeScale, 1f)
                && !AudioListener.pause && FindAnyObjectByType<Health>() == null && FindObjectsByType<SpellOrb>().Length == 0);
            menu = FindAnyObjectByType<LocalDuelMenu>(); menu.gojoButton.onClick.Invoke(); yield return WaitScene(LocalDuelMenu.GojoScene);
            QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Gojo);
            nav = Nav();
            CheckThat("Switching back restores Gojo spells", Hands() != null && Hands().ao.isActiveAndEnabled
                && nav.player.GetComponent<InfinityDefense>().isActiveAndEnabled);
            if (checkSukunaMotion) yield return VerifyReactions(nav.opponent);
            nav.controls.TrySetPaused(true); nav.pauseReturnButton.onClick.Invoke(); yield return WaitScene(LocalDuelMenu.SelectionScene);
            if (!checkSukunaMotion && !checkMahoraga)
            {
                foreach (var character in new[] { CombatCharacter.Gojo, CombatCharacter.Sukuna })
                {
                    string buttonName = character == CombatCharacter.Gojo ? "고죠 자유 연습" : "스쿠나 자유 연습";
                    var button = GameObject.Find(buttonName)?.GetComponent<UnityEngine.UI.Button>();
                    CheckThat(character + " direct practice button exists", button != null);
                    if (button == null) continue;
                    button.onClick.Invoke();
                    yield return WaitScene(character == CombatCharacter.Gojo ? LocalDuelMenu.GojoScene : LocalDuelMenu.SukunaScene);
                    var options = FindAnyObjectByType<PracticeOpponentOptions>();
                    CheckThat(character + " direct practice selects stationary target",
                        options != null && options.Mode == PracticeOpponentMode.Stationary && options.Opponent.IsPassive);
                    Fresh(character);
                    CheckVitals();
                    var ce = Nav().player.GetComponent<CursedEnergy>();
                    ce.TrySpend(ce.CurrentEnergy);
                    yield return null; yield return null;
                    CheckThat(character + " HUD reports insufficient energy",
                        SpellLabel("Ao State").Contains("주력 부족")
                        && SpellLabel("Aka State").Contains("주력 부족"));
                    Nav().controls.TrySetPaused(true);
                    Nav().pauseReturnButton.onClick.Invoke();
                    yield return WaitScene(LocalDuelMenu.SelectionScene);
                }
            }
            if (!checkSukunaMotion && !checkMahoraga) yield return VerifySpecialHud();
            if (checkSukunaMotion)
            {
                FindAnyObjectByType<LocalDuelMenu>().sukunaButton.onClick.Invoke();
                yield return WaitScene(LocalDuelMenu.SukunaScene);
                QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Sukuna);
                yield return VerifySukunaPunches();
            }
            if (checkMahoraga)
            {
                yield return null; yield return null;
                Nav().resultReturnButton.onClick.Invoke();
                yield return WaitScene(LocalDuelMenu.SelectionScene);
                FindAnyObjectByType<LocalDuelMenu>().sukunaButton.onClick.Invoke();
                yield return WaitScene(LocalDuelMenu.SukunaScene);
                QuietOpponent(); Input(); yield return null; yield return null; Fresh(CombatCharacter.Sukuna);
                yield return VerifyMahoraga();
                Nav().controls.TrySetPaused(true);
                Nav().pauseReturnButton.onClick.Invoke();
                yield return WaitScene(LocalDuelMenu.SelectionScene);
                yield return VerifyDomains();
                Nav().resultReturnButton.onClick.Invoke();
                yield return WaitScene(LocalDuelMenu.SelectionScene);
                yield return VerifyAirCombat();
            }
            CheckThat("Frame loop advanced throughout", Time.frameCount - firstFrame > 100, Time.frameCount - firstFrame);
            Finish(true, null);
        }

        private void Finish(bool finished, string failure)
        {
            completed = true;
            Application.logMessageReceived -= OnLog;
            RestoreInput();
            bool passed = finished && errors == 0 && checks.All(c => c.passed);
            File.WriteAllText(output, JsonUtility.ToJson(new Report { completed = finished, passed = passed,
                errors = errors, framesAdvanced = Time.frameCount - firstFrame, scene = SceneManager.GetActiveScene().path,
                failure = failure, checks = checks }, true));
            Debug.Log("LOCAL_DUEL_QA: " + checks.Count + " checks; passed=" + passed + "; " + output);
            if (quit) Application.Quit(passed ? 0 : 1);
            Destroy(gameObject);
        }

        private void RestoreInput()
        {
            devices?.Dispose();
            devices = null;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            RestoreInput();
        }
    }
}
#endif
