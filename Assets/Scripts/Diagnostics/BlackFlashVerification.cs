#if UNITY_EDITOR || DEVELOPMENT_BUILD || JUJUTSU_LOCAL_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Diagnostics
{
    // Opt-in: stages combat, injects input, captures images and optionally exits.
    // Never installed in ordinary Play or an executable without the QA flag.
    public sealed class BlackFlashVerification : MonoBehaviour
    {
        [Serializable] public sealed class Item { public string name, detail; public bool passed; }
        [Serializable] public sealed class Report
        {
            public bool completed, passed;
            public int errors, warnings, framesAdvanced;
            public string failure;
            public List<Item> checks;
        }
        private readonly List<Item> checks = new List<Item>();
        private DuelVerificationInput devices;
        private Keyboard keyboard => devices.TestKeyboard;
        private Mouse mouse => devices.TestMouse;
        private string output;
        private bool finished, quit;
        private float deadline;
        private int errors, warnings, firstFrame;
        private LocalDuelNavigation nav;
        private BlackFlashPunch focus;
        private PunchAttack punch;
        private BlackFlashHud hud;
        private AttackKind lastKind;
        private int hitEvents;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Application.isEditor) return;
            const string prefix = "--black-flash-qa=";
            var arg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
            if (arg != null) Begin(arg.Substring(prefix.Length), true);
        }

        public static void Begin(string path, bool quitWhenDone)
        {
            var host = new GameObject("Opt-in Black Flash verification"); DontDestroyOnLoad(host);
            var runner = host.AddComponent<BlackFlashVerification>();
            runner.output = Path.GetFullPath(path); runner.quit = quitWhenDone;
            Directory.CreateDirectory(Path.GetDirectoryName(runner.output));
            runner.devices = new DuelVerificationInput();
            runner.firstFrame = Time.frameCount; runner.deadline = Time.realtimeSinceStartup + 150f;
            Application.logMessageReceived += runner.OnLog;
            runner.StartCoroutine(runner.Run());
        }
        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
            if (type == LogType.Warning) warnings++;
        }
        private void Update()
        {
            if (!finished && output != null && Time.realtimeSinceStartup > deadline)
            {
                StopAllCoroutines(); Finish(false, "QA timed out. Inspect console and last checkpoint.");
            }
        }
        private void Check(string name, bool passed, object detail = null)
        {
            checks.Add(new Item { name = name, passed = passed, detail = detail?.ToString() ?? "" });
            // Preserve incremental evidence if an exception interrupts the suite.
            File.WriteAllText(output + ".progress", name + " / " + passed);
        }
        private void Input(bool left = false, bool right = false, bool shift = false)
        {
            keyboard.MakeCurrent(); mouse.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, shift ? new KeyboardState(Key.LeftShift) : new KeyboardState());
            Vector2 position = nav != null && nav.opponent != null
                ? (Vector2)Camera.main.WorldToScreenPoint(nav.opponent.transform.position)
                : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var state = new MouseState { position = position };
            if (left) state = state.WithButton(MouseButton.Left);
            if (right) state = state.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(mouse, state);
        }
        private IEnumerator Load(string path)
        {
            Input();
            yield return SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
            nav = FindAnyObjectByType<LocalDuelNavigation>();
            if (nav != null)
            {
                nav.opponent.GetComponent<PracticeOpponent>().SetPassive(true);
                focus = nav.player.GetComponent<BlackFlashPunch>(); punch = nav.player.GetComponent<PunchAttack>();
                hud = nav.GetComponent<BlackFlashHud>();
                lastKind = AttackKind.Unknown; hitEvents = 0;
                nav.opponent.Damaged += damage => { lastKind = damage.Attack.Kind; hitEvents++; };
            }
            Input(); yield return null; yield return null; yield return null;
            Check("Loaded fresh " + Path.GetFileNameWithoutExtension(path), SceneManager.GetActiveScene().path == path);
        }
        private static void Place(Transform actor, Vector3 position, Vector3 direction)
        {
            var controller = actor.GetComponent<CharacterController>(); controller.enabled = false;
            actor.SetPositionAndRotation(position, Quaternion.LookRotation(direction)); controller.enabled = true;
            Physics.SyncTransforms();
        }
        private IEnumerator Stage(float distance = 1.35f)
        {
            Place(nav.player.transform, new Vector3(0f, 0f, -2f), Vector3.forward);
            Place(nav.opponent.transform, new Vector3(0f, 0f, -2f + distance), Vector3.back);
            Input(); yield return null; yield return null;
        }
        private IEnumerator StartPunch(bool empowered = false, bool holdRight = false)
        {
            int before = nav.player.GetComponent<GojoTwoHitCombo>().StartedAttacks;
            Input(true, holdRight, empowered); yield return null; yield return null;
            Input(false, holdRight); yield return null;
            Check("Real left click starts " + (empowered ? "empowered" : "basic") + " punch",
                punch.IsAttacking && nav.player.GetComponent<GojoTwoHitCombo>().StartedAttacks == before + 1);
        }
        private IEnumerator FocusAtContact()
        {
            float end = Time.realtimeSinceStartup + 4f;
            while (punch.IsAttacking && !punch.HasResolvedImpact
                && punch.WindupDuration - punch.AttackElapsed > focus.WindowSeconds * 0.6f
                && Time.realtimeSinceStartup < end) yield return null;
            Input(right: true); yield return null; yield return null;
            Check("Right-click focus matches impact timing", focus.Attempted && focus.TimingMatched, focus.LastTimingError);
        }
        private IEnumerator Impact()
        {
            float end = Time.realtimeSinceStartup + 4f;
            while (punch.IsAttacking && !punch.HasResolvedImpact && Time.realtimeSinceStartup < end) yield return null;
            yield return null;
        }
        private IEnumerator EndPunch(bool holdRight = false)
        {
            Input(right: holdRight);
            float end = Time.realtimeSinceStartup + 4f;
            while (punch.IsAttacking && Time.realtimeSinceStartup < end) yield return null;
            yield return null;
        }
        private IEnumerator Snapshot(string name)
        {
            yield return null; yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(output), name + ".png"));
            yield return null;
        }
        private void Audit(string label)
        {
            Canvas.ForceUpdateCanvases();
            var texts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)
                .Where(t => t.gameObject.scene == SceneManager.GetActiveScene()).ToArray();
            var english = new List<string>(); var missing = new List<string>(); var overflow = new List<string>();
            foreach (var text in texts)
            {
                string words = Regex.Replace(text.text ?? "", @"\b(?:WASD|W|A|S|D|Q|E|F|C|G|H|R|X|Shift|Ctrl|Space|Alt|Esc|F1)\b", "");
                if (Regex.IsMatch(words, "[A-Za-z]")) english.Add(text.name + ": " + text.text);
                if (text.font == null || !text.font.HasCharacters(text.text ?? "", out uint[] _, true, false)) missing.Add(text.name);
                if (text.isActiveAndEnabled && !string.IsNullOrEmpty(text.text))
                {
                    text.ForceMeshUpdate(true, true);
                    if (text.isTextOverflowing) overflow.Add(text.name + ": " + text.text);
                }
            }
            Check(label + " Korean text except physical key names", english.Count == 0, string.Join(" / ", english));
            Check(label + " no missing font glyphs", missing.Count == 0, string.Join(" / ", missing));
            Check(label + " visible text fits its box", overflow.Count == 0, string.Join(" / ", overflow));
        }
        private IEnumerator Run()
        {
            Input(); yield return null; yield return null;
            Audit("Selection"); yield return Snapshot("selection-korean");
            yield return Load(LocalDuelMenu.GojoScene); yield return Stage();
            Audit("Gojo HUD");
            yield return StartPunch(); yield return FocusAtContact(); yield return Impact();
            Check("Basic Black Flash is one 50-damage hit", nav.opponent.CurrentHealth == 50 && hitEvents == 1
                && lastKind == AttackKind.BlackFlash, nav.opponent.CurrentHealth + "/" + hitEvents + "/" + lastKind);
            Check("Focus costs 10 once", nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 990);
            Check("Only applied Black Flash creates presentation", focus.LandedCount == 1 && hud.PresentedCount == 1
                && hud.LastBurst != null && hud.banner.gameObject.activeSelf);
            Audit("Black Flash banner"); yield return Snapshot("gojo-black-flash");

            yield return Load(LocalDuelMenu.GojoScene); yield return Stage();
            yield return StartPunch(true); yield return FocusAtContact(); yield return Impact();
            Check("Empowered Black Flash rounds 35 x 2.5 to 88", nav.opponent.CurrentHealth == 12
                && hitEvents == 1 && lastKind == AttackKind.BlackFlash, nav.opponent.CurrentHealth);
            Check("Empowered plus focus costs 20 + 10", nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 970);
            yield return Snapshot("empowered-black-flash");

            yield return Load(LocalDuelMenu.GojoScene); yield return Stage();
            yield return StartPunch(true);
            Input(right: true); yield return null; yield return null;
            Check("Early focus spends once and fails timing", focus.Attempted && !focus.TimingMatched
                && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 970, focus.LastTimingError);
            Check("Second focus request rejected", !focus.TryFocus());
            yield return Impact();
            Check("Early focus keeps ordinary empowered damage", nav.opponent.CurrentHealth == 65
                && lastKind == AttackKind.EmpoweredPunch && focus.LandedCount == 0 && hud.PresentedCount == 0,
                nav.opponent.CurrentHealth + "/" + lastKind);
            yield return EndPunch(true);
            yield return StartPunch(false, true); yield return Impact();
            Check("Holding right through next punch cannot auto-focus", nav.opponent.CurrentHealth == 45
                && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 970 && focus.LandedCount == 0);

            yield return Load(LocalDuelMenu.GojoScene); yield return Stage(5f);
            yield return StartPunch(); yield return FocusAtContact(); yield return Impact();
            Check("Timed miss creates no Black Flash hit or burst", nav.opponent.CurrentHealth == 100
                && focus.LandedCount == 0 && hud.PresentedCount == 0 && FindObjectsByType<BlackFlashBurst>().Length == 0);

            yield return Load(LocalDuelMenu.GojoScene); yield return Stage();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "QA punch obstruction"; wall.transform.position = new Vector3(0f, 1.1f, -1.35f);
            wall.transform.localScale = new Vector3(2f, 3f, 0.16f); Physics.SyncTransforms();
            yield return StartPunch(); yield return FocusAtContact(); yield return Impact();
            Check("Wall blocks timed punch and presentation", nav.opponent.CurrentHealth == 100 && hud.PresentedCount == 0);

            yield return Load(LocalDuelMenu.GojoScene); yield return Stage();
            var defense = nav.opponent.GetComponent<InfinityDefense>() ?? nav.opponent.gameObject.AddComponent<InfinityDefense>();
            Check("QA target Infinity activated", defense.TryActivate());
            yield return StartPunch(); yield return FocusAtContact(); yield return Impact();
            Check("Infinity blocks Black Flash without false hit", nav.opponent.CurrentHealth == 100
                && focus.LandedCount == 0 && hud.PresentedCount == 0);

            yield return Load(LocalDuelMenu.SukunaScene); yield return Stage();
            defense = nav.opponent.GetComponent<InfinityDefense>() ?? nav.opponent.gameObject.AddComponent<InfinityDefense>();
            Check("QA Gojo Infinity activated", defense.TryActivate());
            Check("Sukuna amplification active", nav.player.GetComponent<DomainAmplification>().TryToggle());
            yield return StartPunch(); yield return FocusAtContact(); yield return Impact();
            Check("Amplified Sukuna Black Flash bypasses Infinity in contact range", nav.opponent.CurrentHealth == 50
                && focus.LandedCount == 1 && lastKind == AttackKind.BlackFlash, nav.opponent.CurrentHealth);
            Audit("Sukuna Black Flash HUD"); yield return Snapshot("sukuna-black-flash");

            yield return Load(LocalDuelMenu.GojoScene); yield return Stage();
            yield return StartPunch(true);
            nav.controls.TrySetPaused(true); float elapsed = punch.AttackElapsed;
            Input(right: true); yield return null; yield return null; yield return null;
            Check("Pause blocks focus and preserves attack clock", !focus.Attempted && !focus.TryFocus()
                && Mathf.Approximately(punch.AttackElapsed, elapsed)
                && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 980);
            Audit("Gojo pause"); yield return Snapshot("gojo-pause-korean");
            nav.controls.Resume(); Input(right: true); yield return Impact();
            Check("Held pause click does not focus after resume", nav.opponent.CurrentHealth == 65 && focus.LandedCount == 0);

            yield return Load(LocalDuelMenu.GojoScene); yield return Stage();
            Check("Manual cancellable punch starts", punch.TryPunchTimed(false, 0.4f, 0.2f));
            while (punch.WindupDuration - punch.AttackElapsed > 0.055f) yield return null;
            Check("Cancellable punch focus matched", focus.TryFocus() && focus.TimingMatched);
            punch.CancelAttack(); yield return new WaitForSecondsRealtime(0.3f);
            Check("Cancel clears pending Black Flash without damage", nav.opponent.CurrentHealth == 100
                && !focus.TimingMatched && !focus.Attempted && hud.PresentedCount == 0);
            nav.controls.TrySetPaused(true); var oldHealth = nav.player;
            nav.controls.RestartButton.onClick.Invoke();
            while (oldHealth != null) yield return null;
            nav = FindAnyObjectByType<LocalDuelNavigation>();
            Check("Restart clears focus, presentation and energy", nav.player.GetComponent<BlackFlashPunch>().LandedCount == 0
                && nav.GetComponent<BlackFlashHud>().PresentedCount == 0 && nav.player.GetComponent<CursedEnergy>().CurrentEnergy == 1000
                && FindObjectsByType<BlackFlashBurst>().Length == 0);

            yield return Load(LocalDuelMenu.GojoScene);
            var pacing = nav.GetComponent<PracticeFramePacing>();
            foreach (PracticeFrameMode mode in Enum.GetValues(typeof(PracticeFrameMode)))
            {
                pacing.TrySetMode(mode); yield return null; Audit("Frame mode " + mode);
            }
            pacing.TrySetMode(PracticeFrameMode.DisplaySync);
            var options = nav.GetComponent<PracticeOpponentOptions>();
            options.TrySetMode(PracticeOpponentMode.Stationary); yield return null; Audit("Stationary mode");
            options.TrySetMode(PracticeOpponentMode.Sparring); nav.opponent.GetComponent<PracticeOpponent>().SetPassive(true);
            var energy = nav.player.GetComponent<CursedEnergy>();
            energy.TrySpend(1001); yield return null; Audit("Insufficient energy");
            energy.TrySpend(energy.CurrentEnergy); yield return null; Audit("Empty energy");
            yield return Stage(); yield return StartPunch();
            while (punch.IsAttacking && !punch.HasResolvedImpact && punch.WindupDuration - punch.AttackElapsed > 0.05f) yield return null;
            Check("No energy cannot focus an active punch", !focus.TryFocus() && !focus.Attempted && energy.CurrentEnergy == 0);

            foreach (DuelOutcome outcome in new[] { DuelOutcome.Victory, DuelOutcome.Defeat, DuelOutcome.Draw })
            {
                yield return Load(LocalDuelMenu.GojoScene);
                if (outcome == DuelOutcome.Defeat || outcome == DuelOutcome.Draw) nav.player.ApplyDamage(1000);
                if (outcome == DuelOutcome.Victory || outcome == DuelOutcome.Draw) nav.opponent.ApplyDamage(1000);
                yield return null; yield return null;
                Check("Result " + outcome + " remains correct", nav.duel.Outcome == outcome);
                Check("Result blocks focus", !focus.TryFocus());
                Audit("Result " + outcome);
                if (outcome == DuelOutcome.Victory) yield return Snapshot("victory-korean");
            }
            // Validate layouts in smaller player windows; Editor resolution stays
            // under the user's Game view, so only the standalone changes it.
            if (!Application.isEditor)
            {
                foreach (var resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1024, 768) })
                {
                    Screen.SetResolution(resolution.x, resolution.y, FullScreenMode.Windowed);
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return Load(LocalDuelMenu.SelectionScene); Audit("Selection " + resolution);
                    yield return Snapshot("selection-" + resolution.x + "x" + resolution.y);
                    yield return Load(LocalDuelMenu.SukunaScene); nav.controls.TrySetPaused(true);
                    yield return null; Audit("Sukuna pause " + resolution);
                    yield return Snapshot("pause-" + resolution.x + "x" + resolution.y);
                }
            }
            yield return Load(LocalDuelMenu.SelectionScene);
            Check("Game loop advanced", Time.frameCount - firstFrame > 100);
            Finish(true, null);
        }
        private void Finish(bool complete, string failure)
        {
            finished = true; Application.logMessageReceived -= OnLog;
            devices?.Dispose();
            devices = null;
            bool passed = complete && errors == 0 && checks.All(c => c.passed);
            File.WriteAllText(output, JsonUtility.ToJson(new Report { completed = complete, passed = passed,
                errors = errors, warnings = warnings, framesAdvanced = Time.frameCount - firstFrame,
                failure = failure, checks = checks }, true));
            Debug.Log("BLACK_FLASH_QA: " + checks.Count + " checks; passed=" + passed + "; " + output);
            if (quit) Application.Quit(passed ? 0 : 1);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            devices?.Dispose();
        }
    }
}
#endif
