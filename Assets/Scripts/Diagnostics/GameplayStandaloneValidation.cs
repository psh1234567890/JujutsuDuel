// Opt-in, development-player-only QA. Normal Editor/play sessions never install this observer.
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using JujutsuDuel.Prototype;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Diagnostics
{
    public sealed class GameplayStandaloneValidation : MonoBehaviour
    {
        [Serializable] private sealed class Check
        {
            public string name, evidence;
            public bool passed;
        }

        [Serializable] private sealed class Phase
        {
            public string name, mode;
            public int playerFrames, cameraRenders, playerStallsOver33Ms, width, height;
            public int requestedFrameRate, vsync, actualTargetFrameRate, actualVsync;
            public double seconds, playerLoopHz, cameraRenderHz;
            public double playerMedianMs, playerP95Ms, renderMedianMs, renderP95Ms;
        }

        [Serializable] private sealed class LabelLayout
        {
            public string state, name, text;
            public bool textTruncated, rectInsideScreen, glyphsInsideRect, glyphsInsideScreen;
            public float rectMinX, rectMinY, rectMaxX, rectMaxY;
            public int visibleGlyphs;
        }

        [Serializable] private sealed class Report
        {
            public bool completed, passed;
            public int errors, basicHits, distinctBasicAttacks, requestedWidth, requestedHeight;
            public string failure, unityVersion, scene, gpu, cpu, note;
            public List<Check> checks;
            public List<Phase> phases;
            public List<LabelLayout> labels;
            public List<string> captures;
        }

        private const string ScenePath = "Assets/Scenes/GojoSpellHandsSparring.unity";
        private static bool installed;
        private readonly List<Check> checks = new List<Check>();
        private readonly List<Phase> phases = new List<Phase>();
        private readonly List<LabelLayout> labels = new List<LabelLayout>();
        private readonly List<string> captures = new List<string>();
        private readonly HashSet<long> basicIds = new HashSet<long>();
        private readonly List<double> renderIntervals = new List<double>(16384);
        private string reportPath, folder;
        private GameObject player, opponent;
        private Health playerHealth, enemyHealth;
        private CursedEnergy energy;
        private GojoTwoHitCombo combo;
        private GojoSpellHands hands;
        private PracticeSessionControls session;
        private PracticeFramePacing framePacing;
        private PracticeOpponentOptions opponentOptions;
        private PracticeOpponentMode originalOpponentMode;
        private bool savedOpponentMode;
        private PracticeFrameMode originalFrameMode;
        private bool savedFrameMode, oldAudioPause;
        private float oldTimeScale;
        private int restarts;
        private Camera mainCamera;
        private int errors, basicHits, cameraRenders;
        private double deadline, previousRender;
        private bool measuring, finished, oldBackground;
        private int oldTarget, oldVsync;
        private int requestedWidth, requestedHeight;
        private bool resolutionArgumentsValid;
        private string resolutionArgumentError;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (installed) return;
            const string prefix = "--gameplay-qa-report=";
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (!argument.StartsWith(prefix, StringComparison.Ordinal)) continue;
                installed = true;
                var host = new GameObject("Opt-in standalone gameplay validation");
                DontDestroyOnLoad(host);
                var runner = host.AddComponent<GameplayStandaloneValidation>();
                runner.resolutionArgumentsValid = GameplayQaResolution.TryParse(Environment.GetCommandLineArgs(),
                    out runner.requestedWidth, out runner.requestedHeight, out runner.resolutionArgumentError);
                runner.reportPath = Path.GetFullPath(argument.Substring(prefix.Length));
                // Fresh capture directory prevents an old PNG satisfying a new run's write check.
                runner.folder = Path.Combine(Path.GetDirectoryName(runner.reportPath),
                    Path.GetFileNameWithoutExtension(runner.reportPath) + "-captures-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Directory.CreateDirectory(runner.folder);
                runner.oldBackground = Application.runInBackground;
                runner.oldTarget = Application.targetFrameRate;
                runner.oldVsync = QualitySettings.vSyncCount;
                runner.oldTimeScale = Time.timeScale;
                runner.oldAudioPause = AudioListener.pause;
                Application.runInBackground = true;
                runner.deadline = Time.realtimeSinceStartupAsDouble + 90.0;
                Application.logMessageReceived += runner.OnLog;
                RenderPipelineManager.endCameraRendering += runner.OnCameraRendered;
                runner.StartCoroutine(runner.RunSafely(runner.Verify()));
                break;
            }
        }

        private void Update()
        {
            if (!finished && deadline > 0 && Time.realtimeSinceStartupAsDouble >= deadline)
                Finish(false, "90-second in-player watchdog expired.");
        }

        private IEnumerator RunSafely(IEnumerator initial)
        {
            // Flatten nested iterators so their exceptions cannot skip the report/quit path.
            var stack = new Stack<IEnumerator>();
            stack.Push(initial);
            while (stack.Count > 0 && !finished)
            {
                object next = null;
                bool advanced = false;
                Exception failure = null;
                try
                {
                    advanced = stack.Peek().MoveNext();
                    if (advanced) next = stack.Peek().Current;
                }
                catch (Exception error) { failure = error; }
                if (failure != null)
                {
                    Finish(false, failure.ToString());
                    yield break;
                }
                if (!advanced)
                {
                    (stack.Pop() as IDisposable)?.Dispose();
                    continue;
                }
                if (next is IEnumerator nested) stack.Push(nested);
                else yield return next;
            }
            if (!finished) Finish(true, null);
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        }

        private void OnCameraRendered(ScriptableRenderContext context, Camera camera)
        {
            if (camera != mainCamera) return;
            cameraRenders++;
            if (!measuring) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (previousRender > 0) renderIntervals.Add((now - previousRender) * 1000.0);
            previousRender = now;
        }

        private void AddCheck(string name, bool passed, string evidence)
        {
            checks.Add(new Check { name = name, passed = passed, evidence = evidence });
        }

        private void OnDamage(DamageResult damage)
        {
            if (player == null || damage.Attack.Attacker != player.transform
                || damage.Attack.Kind != AttackKind.BasicPunch) return;
            basicHits++;
            basicIds.Add(damage.Attack.AttackId);
        }

        private void Prepare()
        {
            if (enemyHealth != null) enemyHealth.Damaged -= OnDamage;
            player = GameObject.Find("Player");
            opponent = GameObject.Find("PracticeOpponent");
            if (player == null || opponent == null) throw new InvalidOperationException("Expected practice actors.");
            player.GetComponent<PlayerInputReader>().enabled = false;
            opponent.GetComponent<PracticeOpponent>().enabled = false;
            playerHealth = player.GetComponent<Health>();
            enemyHealth = opponent.GetComponent<Health>();
            energy = player.GetComponent<CursedEnergy>();
            combo = player.GetComponent<GojoTwoHitCombo>();
            hands = player.GetComponentInChildren<GojoSpellHands>();
            mainCamera = Camera.main;
            enemyHealth.Damaged += OnDamage;
            var feedback = FindObjectsByType<GojoImpactFeedback>();
            AddCheck("Exactly one impact-feedback owner", feedback.Length == 1, "count=" + feedback.Length);
            if (feedback.Length != 1) throw new InvalidOperationException("Expected exactly one impact-feedback owner.");
            feedback[0].soundEnabled = false; // No audio-device claim in this QA run.
            // Silence the already-existing temporary spell cues in this opt-in QA only.
            // Normal gameplay keeps the saved audio state; no clips or audio tuning change.
            var spellAudio = player.GetComponent<SpellAudioPresentation>();
            if (spellAudio != null) spellAudio.soundEnabled = false;
            var pacing = FindObjectsByType<PracticeFramePacing>();
            AddCheck("Exactly one frame-pacing owner", pacing.Length == 1 && pacing[0].IsOwner, "count=" + pacing.Length);
            if (pacing.Length != 1 || !pacing[0].IsOwner) throw new InvalidOperationException("Expected one active frame-pacing owner.");
            framePacing = pacing[0];
            if (!savedFrameMode) { originalFrameMode = framePacing.Mode; savedFrameMode = true; }
            AddCheck("QA explicitly selects Unlimited for existing benchmarks", framePacing.TrySetMode(PracticeFrameMode.Unlimited)
                && framePacing.Mode == PracticeFrameMode.Unlimited && Application.targetFrameRate == -1 && QualitySettings.vSyncCount == 0,
                "mode=" + framePacing.Mode + ", target=" + Application.targetFrameRate + ", vsync=" + QualitySettings.vSyncCount);
            var sessions = FindObjectsByType<PracticeSessionControls>();
            if (sessions.Length != 1) throw new InvalidOperationException("Expected one practice session controller.");
            session = sessions[0];
            var options = FindObjectsByType<PracticeOpponentOptions>();
            AddCheck("Exactly one opponent-options controller references the live AI", options.Length == 1
                && options[0].Opponent == opponent.GetComponent<PracticeOpponent>(), "count=" + options.Length);
            if (options.Length != 1) throw new InvalidOperationException("Expected one opponent-options controller.");
            opponentOptions = options[0];
            if (!savedOpponentMode) { originalOpponentMode = opponentOptions.Mode; savedOpponentMode = true; }
        }

        private static void Place(GameObject actor, Vector3 position, Vector3 forward)
        {
            var controller = actor.GetComponent<CharacterController>();
            controller.enabled = false;
            actor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private IEnumerator Measure(string name, double seconds, bool movingPunch = false)
        {
            yield return new WaitForSecondsRealtime(1.0f);
            var intervals = new List<double>(16384);
            int firstPlayer = Time.frameCount, firstCamera = cameraRenders, stalls = 0;
            double start = Time.realtimeSinceStartupAsDouble;
            previousRender = 0;
            renderIntervals.Clear();
            measuring = true;
            float highestLegWeight = 0f;
            int firstStarts = combo.StartedAttacks;
            while (Time.realtimeSinceStartupAsDouble - start < seconds)
            {
                if (movingPunch)
                {
                    // A small circular path stays inside the same arena. No
                    // synthetic device or normal-run observer is installed.
                    float angle = (float)(Time.realtimeSinceStartupAsDouble - start) * 3f;
                    player.GetComponent<PlayerMotor>().Tick(new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)),
                        player.transform.position + Vector3.forward * 8, Time.deltaTime);
                    if (combo.Stage < 0) combo.RequestPunch();
                    else if (combo.Stage == 0 && !combo.FollowupBuffered) combo.RequestPunch();
                    highestLegWeight = Mathf.Max(highestLegWeight, hands.motion.MovingLegWeight);
                }
                yield return null;
                double frameMs = Time.unscaledDeltaTime * 1000.0;
                intervals.Add(frameMs);
                if (frameMs > 33.333) stalls++;
            }
            measuring = false;
            double elapsed = Time.realtimeSinceStartupAsDouble - start;
            intervals.Sort(); renderIntervals.Sort();
            phases.Add(new Phase { name = name, seconds = elapsed,
                mode = framePacing.Mode.ToString(), requestedFrameRate = framePacing.RequestedFrameRate,
                vsync = framePacing.RequestedVsync, actualTargetFrameRate = Application.targetFrameRate, actualVsync = QualitySettings.vSyncCount,
                playerFrames = Time.frameCount - firstPlayer, cameraRenders = cameraRenders - firstCamera,
                playerLoopHz = (Time.frameCount - firstPlayer) / elapsed,
                cameraRenderHz = (cameraRenders - firstCamera) / elapsed,
                playerMedianMs = Percentile(intervals, 0.5), playerP95Ms = Percentile(intervals, 0.95),
                renderMedianMs = Percentile(renderIntervals, 0.5), renderP95Ms = Percentile(renderIntervals, 0.95),
                playerStallsOver33Ms = stalls, width = Screen.width, height = Screen.height });
            if (movingPunch)
                AddCheck("Moving punch phase uses the live leg layer without spending energy", hands.motion.keepMovingLegs
                    && highestLegWeight > 0.99f && combo.StartedAttacks >= firstStarts + 2 && energy.CurrentEnergy == 1000,
                    "maxLegWeight=" + highestLegWeight + ", starts=" + (combo.StartedAttacks - firstStarts)
                    + ", energy=" + energy.CurrentEnergy);
            AddCheck(name + " actually rendered main-camera frames", cameraRenders - firstCamera >= 30,
                (cameraRenders - firstCamera) + " camera callbacks in " + elapsed.ToString("F2") + " seconds");
            if (framePacing.Mode == PracticeFrameMode.Limit60 || framePacing.Mode == PracticeFrameMode.Limit120)
                AddCheck(name + " camera-render rate respects the selected upper bound",
                    (cameraRenders - firstCamera) / elapsed <= framePacing.RequestedFrameRate * 1.1,
                    "renderHz=" + ((cameraRenders - firstCamera) / elapsed).ToString("F2") + ", requested=" + framePacing.RequestedFrameRate
                    + "; no minimum-performance guarantee");
        }

        private static double Percentile(List<double> sorted, double percentile)
        {
            return sorted.Count == 0 ? -1 : sorted[(int)((sorted.Count - 1) * percentile)];
        }

        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(folder, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            double until = Time.realtimeSinceStartupAsDouble + 2;
            while ((!File.Exists(path) || new FileInfo(path).Length == 0)
                && Time.realtimeSinceStartupAsDouble < until) yield return null;
            AddCheck(name + " screenshot written", File.Exists(path) && new FileInfo(path).Length > 0, path);
            if (File.Exists(path) && new FileInfo(path).Length > 0) captures.Add(path);
        }

        private static bool Inside(Vector2 point, Rect bounds, float tolerance = 1.5f)
        {
            return point.x >= bounds.xMin - tolerance && point.x <= bounds.xMax + tolerance
                && point.y >= bounds.yMin - tolerance && point.y <= bounds.yMax + tolerance;
        }

        private static Rect ScreenRect(RectTransform transform, Camera camera)
        {
            var corners = new Vector3[4];
            transform.GetWorldCorners(corners);
            Vector2 first = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            float minX = first.x, maxX = first.x, minY = first.y, maxY = first.y;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                minX = Mathf.Min(minX, point.x); maxX = Mathf.Max(maxX, point.x);
                minY = Mathf.Min(minY, point.y); maxY = Mathf.Max(maxY, point.y);
            }
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private void ValidateLayout(string state)
        {
            Canvas.ForceUpdateCanvases();
            var canvas = GameObject.Find("Prototype HUD").GetComponent<Canvas>();
            if (canvas == null) throw new InvalidOperationException("Expected gameplay Canvas.");
            Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            Rect canvasRect = ScreenRect(canvas.GetComponent<RectTransform>(), uiCamera);
            AddCheck(state + " Canvas rect stays within the actual requested screen",
                Inside(canvasRect.min, screen) && Inside(canvasRect.max, screen),
                "canvas=" + canvasRect + ", screen=" + Screen.width + "x" + Screen.height);
            int checkedLabels = 0;
            foreach (var label in canvas.GetComponentsInChildren<TMPro.TMP_Text>(false))
            {
                if (!label.isActiveAndEnabled || string.IsNullOrEmpty(label.text)) continue;
                label.ForceMeshUpdate();
                Rect rect = ScreenRect(label.rectTransform, uiCamera);
                bool glyphsInsideRect = true, glyphsInsideScreen = true;
                int visible = 0;
                for (int i = 0; i < label.textInfo.characterCount; i++)
                {
                    var character = label.textInfo.characterInfo[i];
                    if (!character.isVisible) continue;
                    visible++;
                    Vector3[] local = { character.bottomLeft, character.topLeft, character.topRight, character.bottomRight };
                    foreach (Vector3 corner in local)
                    {
                        Vector2 point = RectTransformUtility.WorldToScreenPoint(uiCamera, label.transform.TransformPoint(corner));
                        glyphsInsideRect &= Inside(point, rect);
                        glyphsInsideScreen &= Inside(point, screen);
                    }
                }
                bool rectInside = Inside(rect.min, screen) && Inside(rect.max, screen);
                labels.Add(new LabelLayout { state = state, name = label.name, text = label.text,
                    textTruncated = label.isTextTruncated, rectInsideScreen = rectInside,
                    glyphsInsideRect = glyphsInsideRect, glyphsInsideScreen = glyphsInsideScreen,
                    rectMinX = rect.xMin, rectMinY = rect.yMin, rectMaxX = rect.xMax, rectMaxY = rect.yMax, visibleGlyphs = visible });
                AddCheck(state + " visible TMP fits its rect and screen: " + label.name,
                    !label.isTextTruncated && rectInside && glyphsInsideRect && glyphsInsideScreen && visible > 0,
                    "rect=" + rect + ", truncated=" + label.isTextTruncated + ", glyphs=" + visible
                    + ", glyphsInRect=" + glyphsInsideRect + ", glyphsOnScreen=" + glyphsInsideScreen);
                checkedLabels++;
            }
            AddCheck(state + " checked active TMP labels", checkedLabels > 0, "count=" + checkedLabels);
        }

        private IEnumerator MeasureFrameModes()
        {
            foreach (var mode in new[] { PracticeFrameMode.DisplaySync, PracticeFrameMode.Limit60,
                PracticeFrameMode.Limit120, PracticeFrameMode.Unlimited })
            {
                int expectedTarget = mode == PracticeFrameMode.Limit60 ? 60 : mode == PracticeFrameMode.Limit120 ? 120 : -1;
                int expectedVsync = mode == PracticeFrameMode.DisplaySync ? 1 : 0;
                AddCheck("Apply frame mode " + mode, framePacing.TrySetMode(mode) && framePacing.Mode == mode
                    && framePacing.RequestedFrameRate == expectedTarget && framePacing.RequestedVsync == expectedVsync
                    && Application.targetFrameRate == expectedTarget && QualitySettings.vSyncCount == expectedVsync,
                    "target=" + Application.targetFrameRate + ", vsync=" + QualitySettings.vSyncCount);
                yield return Measure("frame-mode-" + mode, 3);
            }
        }

        private IEnumerator VerifyHeldPause()
        {
            int health = playerHealth.CurrentHealth, enemyHp = enemyHealth.CurrentHealth, ce = energy.CurrentEnergy;
            var blue = hands.ao.ActiveOrb; var red = hands.aka.ActiveOrb;
            Vector3 left = hands.LeftHand.position, right = hands.RightHand.position;
            Vector3 bluePosition = blue != null ? blue.transform.position : Vector3.zero;
            Vector3 redPosition = red != null ? red.transform.position : Vector3.zero;
            double scaled = Time.timeAsDouble, wall = Time.realtimeSinceStartupAsDouble;
            int frame = Time.frameCount;
            bool audio = AudioListener.pause;
            bool accepted = session.TrySetPaused(true);
            yield return new WaitForSecondsRealtime(0.25f);
            AddCheck("Standalone pause preserves scaled time HP energy and held pose", accepted && session.IsPaused
                && Mathf.Approximately(Time.timeScale, 0) && session.PausePanel.activeInHierarchy && AudioListener.pause
                && Math.Abs(Time.timeAsDouble - scaled) < 0.0001 && playerHealth.CurrentHealth == health && enemyHealth.CurrentHealth == enemyHp
                && energy.CurrentEnergy == ce && blue != null && red != null && hands.ao.ActiveOrb == blue && hands.aka.ActiveOrb == red
                && hands.ao.State == SpellState.Holding && hands.aka.State == SpellState.Holding
                && Vector3.Distance(left, hands.LeftHand.position) < 0.0001f && Vector3.Distance(right, hands.RightHand.position) < 0.0001f
                && Vector3.Distance(bluePosition, blue.transform.position) < 0.0001f && Vector3.Distance(redPosition, red.transform.position) < 0.0001f
                && Time.frameCount > frame && Time.realtimeSinceStartupAsDouble > wall + 0.2,
                "scaledDelta=" + (Time.timeAsDouble - scaled) + ", frames=" + (Time.frameCount - frame)
                + ", hp=" + playerHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy);
            ValidateLayout("paused");
            yield return Capture("paused-dual-hold");
            session.Resume();
            yield return null; yield return null;
            AddCheck("Standalone resume restores1x and held state", !session.IsPaused && Mathf.Approximately(Time.timeScale, 1)
                && AudioListener.pause == audio && !session.PausePanel.activeSelf && hands.ao.ActiveOrb == blue && hands.aka.ActiveOrb == red
                && energy.CurrentEnergy == ce && playerHealth.CurrentHealth == health && enemyHealth.CurrentHealth == enemyHp,
                "timeScale=" + Time.timeScale + ", ce=" + energy.CurrentEnergy);
        }

        private IEnumerator Restart(string label)
        {
            var previous = player;
            PracticeOpponentMode selectedOpponent = opponentOptions.Mode;
            PracticeFrameMode selected = restarts++ == 0 ? PracticeFrameMode.Limit60 : PracticeFrameMode.DisplaySync;
            bool selectedMode = framePacing.TrySetMode(selected);
            int expectedTarget = framePacing.RequestedFrameRate, expectedVsync = framePacing.RequestedVsync;
            playerHealth.ApplyDamage(9999);
            yield return null; yield return null;
            var result = GameObject.Find("Prototype HUD").GetComponent<DuelResult>();
            bool accepted = result.Outcome == DuelOutcome.Defeat && result.TryRestart();
            double until = Time.realtimeSinceStartupAsDouble + 8;
            while ((GameObject.Find("Player") == null || GameObject.Find("Player") == previous)
                && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return null;
            var pacing = FindObjectsByType<PracticeFramePacing>();
            AddCheck(label + " preserves selected pacing mode before QA resets it", selectedMode && pacing.Length == 1
                && pacing[0].IsOwner && pacing[0].Mode == selected && pacing[0].RequestedFrameRate == expectedTarget
                && pacing[0].RequestedVsync == expectedVsync && Application.targetFrameRate == expectedTarget && QualitySettings.vSyncCount == expectedVsync,
                "selected=" + selected + ", count=" + pacing.Length + ", target=" + Application.targetFrameRate + ", vsync=" + QualitySettings.vSyncCount);
            Prepare();
            AddCheck(label + " preserves selected opponent mode", opponentOptions.Mode == selectedOpponent
                && opponentOptions.Opponent.IsPassive == (selectedOpponent == PracticeOpponentMode.Stationary),
                "selected=" + selectedOpponent + ", actual=" + opponentOptions.Mode);
            AddCheck(label + " reloads HP100 and energy1000", accepted && player != previous
                && playerHealth.CurrentHealth == 100 && enemyHealth.CurrentHealth == 100
                && energy.CurrentEnergy == 1000 && combo.Stage == -1 && hands.motion.GraphReady,
                "accepted=" + accepted + ", playerHP=" + playerHealth.CurrentHealth + ", energy=" + energy.CurrentEnergy);
        }

        private IEnumerator Verify()
        {
            Prepare();
            yield return null; yield return null;
            AddCheck("Latest hand-linked gameplay scene loaded", SceneManager.GetActiveScene().path == ScenePath, SceneManager.GetActiveScene().path);
            AddCheck("Original humanoid graph is active", hands != null && hands.motion.GraphReady
                && hands.animator.avatar.isHuman && hands.animator.avatar.isValid && !hands.animator.applyRootMotion,
                "Original production model; no replacement meshes or animations loaded by QA");
            AddCheck("Initial HP100 and energy1000", playerHealth.CurrentHealth == 100
                && enemyHealth.CurrentHealth == 100 && energy.CurrentEnergy == 1000,
                "playerHP=" + playerHealth.CurrentHealth + ", enemyHP=" + enemyHealth.CurrentHealth + ", energy=" + energy.CurrentEnergy);
            AddCheck("Requested window dimensions applied", resolutionArgumentsValid
                && Screen.width == requestedWidth && Screen.height == requestedHeight,
                "requested=" + requestedWidth + "x" + requestedHeight + ", actual=" + Screen.width + "x" + Screen.height
                + (resolutionArgumentsValid ? "" : ", invalid arguments: " + resolutionArgumentError));
            Place(player, new Vector3(0, 0, -3), Vector3.forward);
            Place(opponent, new Vector3(6, 0, 6), Vector3.back);
            yield return Measure("idle", 10);
            yield return Capture("idle");
            ValidateLayout("fighting");
            yield return MeasureFrameModes();
            Place(player, new Vector3(0, 0, -4), Vector3.forward);
            Place(opponent, new Vector3(6, 0, 6), Vector3.back);
            yield return Measure("moving-punch", 3, true);
            yield return Capture("moving-punch");
            yield return Restart("After moving punches");
            yield return VerifyOpponentModes();
            yield return VerifyCastPresentations();

            Place(player, new Vector3(0, 0, -0.6f), Vector3.forward);
            Place(opponent, new Vector3(0, 0, 0.6f), Vector3.back);
            yield return null;
            Vector3 oldHand = hands.LeftHand.position;
            bool first = combo.RequestPunch(), second = combo.RequestPunch(), third = combo.RequestPunch();
            double until = Time.realtimeSinceStartupAsDouble + 8;
            float movement = 0;
            var basicAudio = UnityEngine.Object.FindAnyObjectByType<GojoImpactFeedback>();
            basicAudio.soundEnabled = true; // Explicit audio section; Prepare mutes performance-only sections.
            float basicAudioPeak = 0f;
            var basicAudioSamples = new float[1024];
            while ((combo.Stage != -1 || combo.Punch.IsAttacking) && Time.realtimeSinceStartupAsDouble < until)
            {
                yield return null;
                movement = Mathf.Max(movement, Vector3.Distance(oldHand, hands.LeftHand.position));
                basicAudio.impactSource.GetOutputData(basicAudioSamples, 0);
                foreach (float value in basicAudioSamples) basicAudioPeak = Mathf.Max(basicAudioPeak, Mathf.Abs(value));
            }
            AddCheck("Only jab and one straight accepted", first && second && !third && combo.StartedAttacks == 2,
                "started=" + combo.StartedAttacks);
            AddCheck("Two distinct 20-damage impacts", basicHits == 2 && basicIds.Count == 2 && enemyHealth.CurrentHealth == 60,
                "hits=" + basicHits + ", ids=" + basicIds.Count + ", enemyHP=" + enemyHealth.CurrentHealth);
            AddCheck("Basic chain moves bones and spends no energy", movement > 0.01f && energy.CurrentEnergy == 1000
                && !combo.Punch.IsAttacking && Mathf.Approximately(Time.timeScale, 1f), "handTravel=" + movement);
            AddCheck("Player basic chain plays its imported impact twice with nonzero DSP", basicAudio.PlayedImpactCount == 2
                && basicAudio.basicImpactClip != null && basicAudio.LastImpactClip == basicAudio.basicImpactClip
                && basicAudio.LastImpactKind == AttackKind.BasicPunch && basicAudio.impactSource.pitch == 1f && basicAudioPeak > 0.00001f,
                "cues=" + basicAudio.PlayedImpactCount + ", peak=" + basicAudioPeak);
            yield return Capture("after-two-hit");
            yield return Restart("After punches");
            yield return VerifyEmpoweredHeavyPunch();
            yield return VerifyReceivedDashAudio();

            Place(player, new Vector3(0, 0, -3), Vector3.forward);
            Place(opponent, new Vector3(6, 0, 6), Vector3.back);
            hands.aimMarker.position = new Vector3(0, 0, 8);
            bool blue = hands.ao.TryToggle(hands.aimMarker.position);
            bool red = hands.aka.TryToggle(hands.aimMarker.position);
            yield return new WaitForSecondsRealtime(0.3f);
            AddCheck("Ao and Aka each cost25 and remain held", blue && red && energy.CurrentEnergy == 950
                && hands.ao.State == SpellState.Holding && hands.aka.State == SpellState.Holding,
                "energy=" + energy.CurrentEnergy);
            AddCheck("Two held orbs block a punch", !combo.RequestPunch(), "Staged public gameplay API request");
            yield return Measure("dual-hold", 3);
            yield return Capture("dual-hold");
            ValidateLayout("dual-hold");
            yield return VerifyHeldPause();
            bool fused = hands.murasaki.TryToggle(hands.aimMarker.position);
            yield return new WaitForSecondsRealtime(0.3f);
            AddCheck("Fusion consumes ingredients with no extra cost", fused && energy.CurrentEnergy == 950
                && hands.ao.State == SpellState.Empty && hands.aka.State == SpellState.Empty
                && hands.murasaki.State == SpellState.Holding, "energy=" + energy.CurrentEnergy);
            yield return Measure("murasaki-hold", 3);
            yield return Capture("murasaki-hold");
            Place(opponent, new Vector3(0, 0, 1), Vector3.back);
            hands.aimMarker.position = opponent.transform.position;
            yield return null;
            bool launched = hands.murasaki.TryToggle(hands.aimMarker.position);
            until = Time.realtimeSinceStartupAsDouble + 4;
            while (enemyHealth.CurrentHealth == 100 && Time.realtimeSinceStartupAsDouble < until) yield return null;
            AddCheck("Released Murasaki deals80 without charging again", launched && enemyHealth.CurrentHealth == 20
                && energy.CurrentEnergy == 950, "enemyHP=" + enemyHealth.CurrentHealth + ", energy=" + energy.CurrentEnergy);
            yield return Capture("after-murasaki");
            yield return Restart("After spells");
            yield return VerifySpellEffects();
            AddCheck("No runtime error observed", errors == 0, "errors=" + errors);
        }

        private void Finish(bool completed, string failure)
        {
            if (finished) return;
            finished = true;
            measuring = false;
            Application.logMessageReceived -= OnLog;
            RenderPipelineManager.endCameraRendering -= OnCameraRendered;
            if (enemyHealth != null) enemyHealth.Damaged -= OnDamage;
            bool restoredMode = !savedFrameMode;
            bool restoredOpponent = !savedOpponentMode;
            try
            {
                if (session != null && session.IsPaused) session.Resume();
                if (savedOpponentMode && opponentOptions != null)
                    restoredOpponent = opponentOptions.TrySetMode(originalOpponentMode) && opponentOptions.Mode == originalOpponentMode;
                if (savedFrameMode && framePacing != null) restoredMode = framePacing.TrySetMode(originalFrameMode)
                    && framePacing.Mode == originalFrameMode;
            }
            catch (Exception error)
            {
                completed = false;
                failure = (failure ?? "") + " Cleanup: " + error;
            }
            finally
            {
                Application.targetFrameRate = oldTarget;
                QualitySettings.vSyncCount = oldVsync;
                Application.runInBackground = oldBackground;
                Time.timeScale = oldTimeScale;
                AudioListener.pause = oldAudioPause;
            }
            AddCheck("QA restores original pacing mode target vsync time and audio", restoredMode
                && Application.targetFrameRate == oldTarget && QualitySettings.vSyncCount == oldVsync
                && Mathf.Approximately(Time.timeScale, oldTimeScale) && AudioListener.pause == oldAudioPause,
                "mode=" + (savedFrameMode ? originalFrameMode.ToString() : "not acquired") + ", target=" + Application.targetFrameRate
                + ", vsync=" + QualitySettings.vSyncCount + ", timeScale=" + Time.timeScale + ", audioPaused=" + AudioListener.pause);
            AddCheck("QA restores original opponent option", restoredOpponent, originalOpponentMode.ToString());
            bool passed = completed && errors == 0 && checks.TrueForAll(item => item.passed);
            var report = new Report { completed = completed, passed = passed, failure = failure,
                errors = errors, basicHits = basicHits, distinctBasicAttacks = basicIds.Count,
                requestedWidth = requestedWidth, requestedHeight = requestedHeight,
                unityVersion = Application.unityVersion, scene = SceneManager.GetActiveScene().path,
                gpu = SystemInfo.graphicsDeviceName, cpu = SystemInfo.processorType, checks = checks, phases = phases,
                labels = labels, captures = captures,
                note = "Staged public-API checks, not physical mouse/keyboard or human visual approval. Camera callbacks measure renders, not monitor presentation. Existing idle/spell phases explicitly select Unlimited; four additional pacing phases record applied mode/target/vsync. DisplaySync does not promise a specific FPS; limited modes check only the upper bound, not a performance minimum. UI evidence uses actual active TMP glyph/rect/screen bounds plus real captures. No audio-device or GPU-timing claim." };
            try { File.WriteAllText(reportPath, JsonUtility.ToJson(report, true)); }
            catch (Exception error) { Debug.LogException(error); passed = false; }
            Application.Quit(passed ? 0 : 2);
        }

        private IEnumerator VerifyEmpoweredHeavyPunch()
        {
            UnityEngine.Object.FindAnyObjectByType<GojoImpactFeedback>().soundEnabled = true;
            var motion = hands.motion;
            var clip = combo.empoweredPunch;
            Quaternion neutralHeavyRotation = motion.animator.transform.localRotation;
            AddCheck("Player contains the accepted full original heavy-right clip and timing profile", clip != null
                && clip.name == "01_HeavyRightPunch" && clip.humanMotion && !clip.isLooping && Mathf.Abs(clip.length - 2f) < 0.001f
                && Mathf.Approximately(combo.empoweredPlaybackSpeed, 1f) && Mathf.Approximately(combo.empoweredContact, 0.55f)
                && Mathf.Approximately(combo.empoweredRecoveryMultiplier, 1f), clip != null ? clip.name : "Missing heavy clip");
            if (clip == null) throw new InvalidOperationException("Expected saved heavy-right punch clip.");
            Place(opponent, new Vector3(0, 0, 6), Vector3.back);
            foreach (int heading in new[] { 0, 90, 180, 270 })
            {
                Place(player, new Vector3(0, 0, -2), Quaternion.Euler(0, heading, 0) * Vector3.forward);
                yield return new WaitForSeconds(0.2f);
                int ce = energy.CurrentEnergy, starts = combo.StartedAttacks;
                bool accepted = combo.RequestPunch(true);
                bool extra = combo.RequestPunch(), extraPower = combo.RequestPunch(true);
                AddCheck("Player heavy heading" + heading + " accepts exactly one strike for20 energy", accepted && !extra && !extraPower
                    && combo.UsesEmpoweredClip && combo.CurrentClip == clip && !combo.FollowupBuffered
                    && combo.StartedAttacks == starts + 1 && energy.CurrentEnergy == ce - 20
                    && Mathf.Abs(combo.Punch.WindupDuration - 1.1f) < 0.001f,
                    "ce=" + energy.CurrentEnergy + ", windup=" + combo.Punch.WindupDuration);
                if (heading == 0)
                {
                    yield return new WaitForSeconds(0.04f); yield return new WaitForEndOfFrame();
                    float entryWeight = motion.AttackBlendWeight;
                    AddCheck("Player heavy eases its entry and extra whole-model right turn", entryWeight > 0f && entryWeight < 1f
                        && Mathf.Abs(entryWeight - Mathf.SmoothStep(0f, 1f, combo.Punch.AttackElapsed / 0.1f)) < 0.001f
                        && Mathf.Abs(motion.HeavyLookYaw - 15f * entryWeight) < 1.5f,
                        "weight=" + entryWeight + ", elapsed=" + combo.Punch.AttackElapsed);
                    float time = motion.SourceTime, elapsed = combo.Punch.AttackElapsed;
                    float rootYaw = motion.AppliedFacingYaw;
                    AddCheck("Player heavy draws back with an actual whole-model right turn", Mathf.Abs(motion.HeavyLookYaw - 15f * entryWeight) < 1.5f
                        && rootYaw > 3f && rootYaw < 75f, "look=" + motion.HeavyLookYaw + ", modelYaw=" + rootYaw);
                    int frame = Time.frameCount;
                    bool paused = session.TrySetPaused(true);
                    yield return new WaitForSecondsRealtime(0.1f);
                    AddCheck("Player pause freezes heavy motion and pending contact while frames render", paused && Time.frameCount > frame
                        && motion.SourceTime == time && combo.Punch.AttackElapsed == elapsed && enemyHealth.CurrentHealth == 100
                        && motion.AttackBlendWeight == entryWeight
                        && motion.AppliedFacingYaw == rootYaw
                        && Mathf.Abs(Quaternion.Angle(motion.animator.transform.localRotation, neutralHeavyRotation) - Mathf.Abs(rootYaw)) < 0.1f,
                        "source=" + motion.SourceTime + ", frameDelta=" + (Time.frameCount - frame));
                    session.Resume();
                    double pullbackUntil = Time.realtimeSinceStartupAsDouble + 3;
                    while (combo.Punch.IsAttacking && motion.SourceTime < 0.75f && Time.realtimeSinceStartupAsDouble < pullbackUntil) yield return null;
                    yield return new WaitForEndOfFrame();
                    AddCheck("Player heavy adds15 degrees right during the actual mid-pullback pose", motion.SourceTime < 0.83f
                        && Mathf.Abs(motion.HeavyLookYaw - 15f) < 1.5f && motion.AppliedFacingYaw > 30f && motion.AppliedFacingYaw < 65f,
                        "source=" + motion.SourceTime + ", look=" + motion.HeavyLookYaw + ", modelYaw=" + motion.AppliedFacingYaw);
                    Vector3 chest = motion.animator.GetBoneTransform(HumanBodyBones.Chest).position;
                    Vector3 left = motion.animator.GetBoneTransform(HumanBodyBones.LeftHand).position - chest;
                    Vector3 right = motion.animator.GetBoneTransform(HumanBodyBones.RightHand).position - chest;
                    float leftForward = Vector3.Dot(left, player.transform.forward);
                    float rightForward = Vector3.Dot(right, player.transform.forward);
                    float priorLeftForward = Vector3.Dot(Quaternion.AngleAxis(-15f, player.transform.up) * left, player.transform.forward);
                    AddCheck("Player pullback presents the left guard hand farther forward", leftForward > 0.3f
                        && rightForward < -0.14f && leftForward - priorLeftForward > 0.06f && leftForward - rightForward > 0.5f,
                        "left=" + leftForward + ", right=" + rightForward + ", priorLeft=" + priorLeftForward);
                    yield return Capture("empowered-heavy-pullback");
                }
                double until = Time.realtimeSinceStartupAsDouble + 4;
                while (combo.Punch.IsAttacking && combo.Punch.AttackElapsed < combo.Punch.WindupDuration
                    && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return new WaitForEndOfFrame();
                var animator = motion.animator;
                Vector3 upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm).position;
                Vector3 hand = animator.GetBoneTransform(HumanBodyBones.RightHand).position;
                Vector3 handFromHips = hand - animator.GetBoneTransform(HumanBodyBones.Hips).position;
                float angle = Vector3.Angle(Vector3.ProjectOnPlane(handFromHips, Vector3.up), player.transform.forward);
                float sideways = Vector3.Dot(handFromHips, player.transform.right);
                float forwardReach = Vector3.Dot(handFromHips, player.transform.forward);
                float armYaw = Vector3.SignedAngle(player.transform.forward, Vector3.ProjectOnPlane(hand - upper, Vector3.up), Vector3.up);
                float oldForwardReach = Vector3.Dot(Quaternion.AngleAxis(-armYaw, Vector3.up) * handFromHips, player.transform.forward);
                AddCheck("Player heavy heading" + heading + " turns left and extends the right fist ahead of the body", combo.Punch.IsAttacking
                    && motion.VisibleEmpoweredPunch && motion.rightEmpoweredFist.activeSelf && !motion.leftEmpoweredFist.activeSelf
                    && angle < 2f && Mathf.Abs(sideways) < 0.02f && forwardReach > 0.55f && forwardReach > oldForwardReach + 0.005f
                    && motion.AppliedFacingYaw < -20f && Mathf.Abs(Mathf.DeltaAngle(motion.AppliedFacingYaw, motion.EmpoweredFacingYaw)) < 0.1f
                    && motion.AttackBlendWeight > 0.999f
                    && Mathf.Abs(Quaternion.Angle(motion.animator.transform.localRotation, neutralHeavyRotation) - Mathf.Abs(motion.AppliedFacingYaw)) < 0.1f,
                    "angle=" + angle + ", source=" + motion.SourceTime + ", yaw=" + motion.AppliedFacingYaw
                        + ", forward=" + forwardReach + ", priorForward=" + oldForwardReach + ", sideways=" + sideways);
                while (combo.Punch.IsAttacking && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return new WaitForSeconds(0.25f);
                AddCheck("Player heavy heading" + heading + " completes its full source with no miss damage", combo.Stage == -1
                    && Mathf.Abs(motion.SourceTime - clip.length) < 0.001f && !motion.rightEmpoweredFist.activeSelf
                    && !motion.leftEmpoweredFist.activeSelf && enemyHealth.CurrentHealth == 100 && energy.CurrentEnergy == ce - 20,
                    "source=" + motion.SourceTime + ", enemyHP=" + enemyHealth.CurrentHealth);
            }

            Place(player, new Vector3(0, 0, -0.6f), Vector3.forward);
            Place(opponent, new Vector3(0, 0, 0.6f), Vector3.back);
            yield return new WaitForSeconds(0.2f);
            int beforeEnergy = energy.CurrentEnergy, impacts = 0;
            float hitTime = 0, expectedTime = 0;
            Action<DamageResult> observe = hit =>
            {
                if (hit.Attack.Attacker != player.transform || hit.Attack.Kind != AttackKind.EmpoweredPunch) return;
                impacts++; hitTime = combo.Punch.AttackElapsed; expectedTime = combo.Punch.WindupDuration;
            };
            enemyHealth.Damaged += observe;
            try
            {
                bool accepted = combo.RequestPunch(true);
                yield return new WaitForSeconds(0.2f);
                AddCheck("Player real heavy hit has no early damage", accepted && enemyHealth.CurrentHealth == 100 && impacts == 0
                    && energy.CurrentEnergy == beforeEnergy - 20, "elapsed=" + combo.Punch.AttackElapsed);
                double until = Time.realtimeSinceStartupAsDouble + 4;
                while (impacts == 0 && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return new WaitForEndOfFrame();
                AddCheck("Player real heavy contact deals35 once at the original1.10-second source time", impacts == 1
                    && enemyHealth.CurrentHealth == 65 && energy.CurrentEnergy == beforeEnergy - 20
                    && hitTime >= expectedTime && hitTime - expectedTime < 0.1f && Mathf.Abs(expectedTime - 1.1f) < 0.001f
                    && motion.VisibleEmpoweredPunch && motion.rightEmpoweredFist.activeSelf && !motion.leftEmpoweredFist.activeSelf,
                    "hits=" + impacts + ", enemyHP=" + enemyHealth.CurrentHealth + ", elapsed=" + hitTime + ", expected=" + expectedTime);
                yield return Capture("empowered-heavy-contact");
                var impactAudio = UnityEngine.Object.FindAnyObjectByType<GojoImpactFeedback>();
                AddCheck("Player actual empowered hit selects the saved heavy SFX once at pitch1", impactAudio.PlayedImpactCount == 1
                    && impactAudio.empoweredImpactClip != null && impactAudio.LastImpactClip == impactAudio.empoweredImpactClip
                    && impactAudio.LastImpactKind == AttackKind.EmpoweredPunch && impactAudio.impactSource.pitch == 1f,
                    "cues=" + impactAudio.PlayedImpactCount + ", clip=" + (impactAudio.LastImpactClip != null ? impactAudio.LastImpactClip.name : "missing"));
                yield return ObserveCombatDsp(impactAudio.impactSource, "Player heavy impact");
                while (combo.Punch.IsAttacking && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return new WaitForSeconds(0.25f);
                AddCheck("Player heavy recovery clears right marker without another damage pulse", impacts == 1 && enemyHealth.CurrentHealth == 65
                    && combo.Stage == -1 && !motion.rightEmpoweredFist.activeSelf && !motion.leftEmpoweredFist.activeSelf
                    && Mathf.Abs(motion.AppliedFacingYaw) < 0.1f
                    && Mathf.Approximately(Time.timeScale, 1f) && Mathf.Abs(motion.SourceTime - clip.length) < 0.001f,
                    "hits=" + impacts + ", source=" + motion.SourceTime + ", timeScale=" + Time.timeScale);
            }
            finally { if (enemyHealth != null) enemyHealth.Damaged -= observe; }
            yield return Restart("After heavy right punch");
            AddCheck("Player actual reload retains heavy assignment with no pending power strike", combo.empoweredPunch != null
                && combo.empoweredPunch.name == "01_HeavyRightPunch" && combo.Stage == -1 && !combo.Punch.IsAttacking
                && !hands.motion.rightEmpoweredFist.activeSelf && energy.CurrentEnergy == 1000,
                "clip=" + (combo.empoweredPunch != null ? combo.empoweredPunch.name : "Missing"));
        }

        private IEnumerator ObserveCombatDsp(AudioSource source, string label)
        {
            var buffer = new float[1024]; float peak = 0f;
            double start = AudioSettings.dspTime;
            for (int i = 0; i < 6; i++)
            {
                source.GetOutputData(buffer, 0);
                foreach (float value in buffer) peak = Mathf.Max(peak, Mathf.Abs(value));
                yield return new WaitForSecondsRealtime(0.02f);
            }
            AddCheck(label + " has nonzero source DSP and an advancing sample clock", peak > 0.00001f && AudioSettings.dspTime > start,
                "peak=" + peak + ", elapsedDSP=" + (AudioSettings.dspTime - start));
        }

        private IEnumerator VerifyReceivedDashAudio()
        {
            var motor = player.GetComponent<PlayerMotor>();
            var dash = player.GetComponent<DashAudioPresentation>();
            var impact = UnityEngine.Object.FindAnyObjectByType<GojoImpactFeedback>();
            AddCheck("Player keeps three saved short trial clips on separate nonlooping2D sources", dash != null && dash.clip != null
                && dash.clip.name == "DashAccepted_Trial" && impact.basicImpactClip != null && impact.empoweredImpactClip != null
                && dash.source != impact.impactSource && dash.source.spatialBlend == 0f && !dash.source.loop && !dash.source.playOnAwake
                && dash.clip.length < 0.4f && impact.basicImpactClip.length < 0.6f && impact.empoweredImpactClip.length < 0.81f,
                "Received trial cuts, original source recordings and other scene settings preserved");
            if (dash == null || dash.source == null) throw new InvalidOperationException("Saved dash audio required.");
            Place(player, new Vector3(0, 0, -5), Vector3.forward); Place(opponent, new Vector3(7, 0, 7), Vector3.back);
            int before = energy.CurrentEnergy, cues = dash.PlayedCueCount;
            bool first = motor.TryDash(Vector3.forward), duplicate = motor.TryDash(Vector3.forward);
            yield return new WaitForSecondsRealtime(0.04f);
            AddCheck("Player accepted dash emits once and duplicate remains silent", first && !duplicate
                && energy.CurrentEnergy == before - 10 && dash.PlayedCueCount == cues + 1
                && dash.LastClip == dash.clip && dash.source.timeSamples > 0,
                "cues=" + dash.PlayedCueCount + ", energy=" + energy.CurrentEnergy + ", samples=" + dash.source.timeSamples);
            yield return ObserveCombatDsp(dash.source, "Player accepted dash");
            bool paused = session.TrySetPaused(true); yield return null;
            AddCheck("Player pause stops transient dash and impact audio", paused && !dash.source.isPlaying && !impact.impactSource.isPlaying,
                "audioPaused=" + AudioListener.pause);
            session.Resume(); yield return null;
            AddCheck("Player resume does not replay a past dash cue", dash.PlayedCueCount == cues + 1 && !dash.source.isPlaying,
                "cues=" + dash.PlayedCueCount);
            double until = Time.realtimeSinceStartupAsDouble + 1;
            while (motor.IsDashing && Time.realtimeSinceStartupAsDouble < until)
            {
                motor.Tick(Vector3.zero, player.transform.position + Vector3.forward * 10f, Time.deltaTime);
                yield return null;
            }
            yield return new WaitForSeconds(0.85f);
            energy.TrySpend(energy.CurrentEnergy);
            AddCheck("Player empty energy rejects dash without an audio cue", !motor.TryDash(Vector3.forward)
                && dash.PlayedCueCount == cues + 1, "energy=" + energy.CurrentEnergy + ", cues=" + dash.PlayedCueCount);
            yield return Restart("After received dash audio");
            dash = player.GetComponent<DashAudioPresentation>();
            impact = UnityEngine.Object.FindAnyObjectByType<GojoImpactFeedback>();
            AddCheck("Player restart retains imported audio and clears transient counters", dash.PlayedCueCount == 0
                && impact.PlayedImpactCount == 0 && dash.clip != null && impact.empoweredImpactClip != null && !dash.source.isPlaying,
                "dash=" + dash.PlayedCueCount + ", impacts=" + impact.PlayedImpactCount);
        }

        private IEnumerator StageCastReview()
        {
            Place(player, new Vector3(0, 0, -3), Vector3.forward);
            Place(opponent, new Vector3(6, 0, 6), Vector3.back);
            hands.aimMarker.position = new Vector3(0, 0, 8);
            var motor = player.GetComponent<PlayerMotor>();
            for (int i = 0; i < 15; i++)
            {
                motor.Tick(Vector3.zero, hands.aimMarker.position, Time.deltaTime);
                yield return null;
            }
        }

        private IEnumerator VerifyCastPresentations()
        {
            yield return StageCastReview();
            AddCheck("Player contains all three saved cast opt-ins", hands.animateAoCast && hands.animateAkaCast && hands.animateMurasakiCast,
                "Ao=" + hands.animateAoCast + ", Aka=" + hands.animateAkaCast + ", Murasaki=" + hands.animateMurasakiCast);
            bool blue = hands.ao.TryToggle(hands.aimMarker.position), red = hands.aka.TryToggle(hands.aimMarker.position);
            var blueOrb = hands.ao.ActiveOrb; var redOrb = hands.aka.ActiveOrb;
            AddCheck("Player accepted ingredients enter both Creating phases immediately", blue && red && energy.CurrentEnergy == 950
                && hands.AoPhase == AoCastPhase.Creating && hands.AkaPhase == AkaCastPhase.Creating, "ce=" + energy.CurrentEnergy);
            yield return new WaitForSecondsRealtime(0.06f);
            yield return new WaitForEndOfFrame();
            AddCheck("Player blends both ingredient arms during creation", hands.AoPhase == AoCastPhase.Creating
                && hands.AkaPhase == AkaCastPhase.Creating && hands.AoPoseWeight > 0f && hands.AoPoseWeight < 1f
                && hands.AkaPoseWeight > 0f && hands.AkaPoseWeight < 1f,
                "Ao=" + hands.AoPoseWeight + ", Aka=" + hands.AkaPoseWeight);
            yield return Capture("casts-ingredient-creating");
            float aoTime = hands.AoPhaseElapsed, akaTime = hands.AkaPhaseElapsed;
            Vector3 left = hands.LeftHand.position, right = hands.RightHand.position;
            bool paused = session.TrySetPaused(true);
            yield return new WaitForSecondsRealtime(0.10f);
            AddCheck("Player pause freezes ingredient cast time and actual hands", paused && hands.AoPhaseElapsed == aoTime
                && hands.AkaPhaseElapsed == akaTime && Vector3.Distance(left, hands.LeftHand.position) < 0.0001f
                && Vector3.Distance(right, hands.RightHand.position) < 0.0001f, "paused=" + paused);
            session.Resume();
            yield return new WaitForSecondsRealtime(0.32f);
            AddCheck("Player ingredients reach Holding with both sockets tracked", hands.AoPhase == AoCastPhase.Holding
                && hands.AkaPhase == AkaCastPhase.Holding && hands.LeftPoseWeight > 0.99f && hands.RightPoseWeight > 0.99f
                && Vector3.Distance(blueOrb.transform.position, hands.aoSocket.position) < 0.0001f
                && Vector3.Distance(redOrb.transform.position, hands.akaSocket.position) < 0.0001f, "ce=" + energy.CurrentEnergy);
            yield return Capture("casts-ingredient-holding");
            blue = hands.ao.TryToggle(hands.aimMarker.position); red = hands.aka.TryToggle(hands.aimMarker.position);
            AddCheck("Player ingredient release is immediate and free", blue && red && blueOrb.IsLaunched && redOrb.IsLaunched
                && blueOrb.transform.parent == null && redOrb.transform.parent == null && energy.CurrentEnergy == 950
                && hands.AoPhase == AoCastPhase.Releasing && hands.AkaPhase == AkaCastPhase.Releasing, "ce=" + energy.CurrentEnergy);
            yield return new WaitForSecondsRealtime(0.05f);
            yield return Capture("casts-ingredient-releasing");
            yield return new WaitForSecondsRealtime(0.11f);
            AddCheck("Player ingredient releases enter Recovering", hands.AoPhase == AoCastPhase.Recovering
                && hands.AkaPhase == AkaCastPhase.Recovering, hands.AoPhase + "/" + hands.AkaPhase);
            yield return new WaitForSecondsRealtime(0.35f);
            AddCheck("Player ingredient recovery returns both arms to neutral", hands.AoPhase == AoCastPhase.Neutral
                && hands.AkaPhase == AkaCastPhase.Neutral && hands.LeftPoseWeight < 0.001f && hands.RightPoseWeight < 0.001f,
                "L=" + hands.LeftPoseWeight + ", R=" + hands.RightPoseWeight);
            yield return Restart("After ingredient cast review");
            yield return StageCastReview();
            hands.ao.TryToggle(hands.aimMarker.position); hands.aka.TryToggle(hands.aimMarker.position);
            bool fused = hands.murasaki.TryToggle(hands.aimMarker.position);
            var purple = hands.murasaki.ActiveOrb;
            AddCheck("Player same-frame fusion consumes both ingredients with zero extra fee", fused && purple != null && energy.CurrentEnergy == 950
                && hands.ao.ActiveOrb == null && hands.aka.ActiveOrb == null && hands.MurasakiPhase == MurasakiCastPhase.Fusing,
                "ce=" + energy.CurrentEnergy);
            yield return new WaitForSecondsRealtime(0.07f);
            yield return new WaitForEndOfFrame();
            AddCheck("Player fusion has two temporary convergence rings and blended arms", hands.ConvergenceRingCount == 2
                && hands.MurasakiPhase == MurasakiCastPhase.Fusing && hands.MurasakiPoseWeight > 0f && hands.MurasakiPoseWeight < 1f,
                "rings=" + hands.ConvergenceRingCount + ", weight=" + hands.MurasakiPoseWeight);
            yield return Capture("casts-murasaki-fusing");
            float fusionTime = hands.MurasakiPhaseElapsed; right = hands.RightHand.position;
            paused = session.TrySetPaused(true);
            yield return new WaitForSecondsRealtime(0.10f);
            AddCheck("Player pause freezes fusion pose and retains convergence", paused && hands.MurasakiPhaseElapsed == fusionTime
                && Vector3.Distance(right, hands.RightHand.position) < 0.0001f && hands.ConvergenceRingCount == 2, "paused=" + paused);
            session.Resume();
            yield return new WaitForSecondsRealtime(0.35f);
            AddCheck("Player fusion reaches tracked Holding and removes temporary rings", hands.MurasakiPhase == MurasakiCastPhase.Holding
                && hands.ConvergenceRingCount == 0 && hands.LeftPoseWeight > 0.99f && hands.RightPoseWeight > 0.99f
                && hands.murasaki.ActiveOrb == purple && Vector3.Distance(purple.transform.position, hands.fusionSocket.position) < 0.0001f,
                "phase=" + hands.MurasakiPhase);
            yield return Capture("casts-murasaki-holding");
            bool released = hands.murasaki.TryToggle(hands.aimMarker.position);
            AddCheck("Player fusion launch remains immediate and free", released && purple.IsLaunched && purple.transform.parent == null
                && hands.MurasakiPhase == MurasakiCastPhase.Releasing && energy.CurrentEnergy == 950, "ce=" + energy.CurrentEnergy);
            yield return new WaitForSecondsRealtime(0.055f);
            yield return Capture("casts-murasaki-releasing");
            yield return new WaitForSecondsRealtime(0.13f);
            AddCheck("Player fusion enters weighted recovery", hands.MurasakiPhase == MurasakiCastPhase.Recovering
                && hands.MurasakiPoseWeight > 0f && hands.MurasakiPoseWeight < 1f, "weight=" + hands.MurasakiPoseWeight);
            yield return new WaitForSecondsRealtime(0.35f);
            AddCheck("Player fusion returns neutral with no pose or ring leftovers", hands.MurasakiPhase == MurasakiCastPhase.Neutral
                && hands.LeftPoseWeight < 0.001f && hands.RightPoseWeight < 0.001f && hands.ConvergenceRingCount == 0,
                "rings=" + hands.ConvergenceRingCount);
            yield return Restart("After fusion cast review");
            AddCheck("Player real reload resets all cast phases and resources", hands.AoPhase == AoCastPhase.Neutral
                && hands.AkaPhase == AkaCastPhase.Neutral && hands.MurasakiPhase == MurasakiCastPhase.Neutral
                && hands.ConvergenceRingCount == 0 && energy.CurrentEnergy == 1000, "ce=" + energy.CurrentEnergy);
        }

        private IEnumerator StageSpellEffectTarget()
        {
            Place(player, new Vector3(0, 0, -4), Vector3.forward);
            Place(opponent, Vector3.zero, Vector3.back);
            hands.aimMarker.position = opponent.transform.position;
            var motor = player.GetComponent<PlayerMotor>();
            for (int i = 0; i < 10; i++)
            { motor.Tick(Vector3.zero, hands.aimMarker.position, Time.deltaTime); yield return null; }
        }

        private IEnumerator VerifySpellEffects()
        {
            yield return StageSpellEffectTarget();
            var ao = player.GetComponent<AoPullFieldPresentation>();
            var aka = player.GetComponent<AkaImpactPresentation>();
            var purple = player.GetComponent<MurasakiImpactPresentation>();
            AddCheck("Player contains saved Ao/Aka/Murasaki effect opt-ins and no idle geometry", ao != null && ao.enabled && ao.showField
                && ao.source == hands.ao && aka != null && aka.enabled && aka.showImpacts && aka.source == hands.aka
                && purple != null && purple.enabled && purple.showImpacts && purple.source == hands.murasaki
                && ao.GeneratedRendererCount == 0 && aka.GeneratedRendererCount == 0 && purple.GeneratedRendererCount == 0,
                "Existing current-scene effect components; not enabled by QA");
            if (ao == null || aka == null || purple == null) throw new InvalidOperationException("Saved spell effects missing from the player.");
            bool created = hands.ao.TryToggle(hands.aimMarker.position);
            yield return new WaitForSeconds(0.25f);
            bool launched = hands.ao.TryToggle(hands.aimMarker.position);
            double until = Time.realtimeSinceStartupAsDouble + 3;
            while (hands.ao.ActiveOrb != null && !hands.ao.ActiveOrb.IsPersistent && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return new WaitForEndOfFrame();
            var field = hands.ao.ActiveOrb;
            AddCheck("Player real Ao hit retains40 damage25 cost and its 15m field display", created && launched && field != null
                && field.IsPersistent && enemyHealth.CurrentHealth == 60 && energy.CurrentEnergy == 975
                && ao.IsVisible && ao.DisplayedRadius == 15f && ao.GeneratedRendererCount == 4
                && aka.TotalEffectsStarted == 0 && purple.TotalHitsStarted == 0,
                "hp=" + enemyHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy + ", radius=" + ao.DisplayedRadius);
            if (field == null || ao.Boundary == null) throw new InvalidOperationException("Real Ao display staging failed.");
            // The field intentionally fades in over0.12s. Capturing its first
            // allocated frame checks geometry but cannot show the visible ring.
            yield return new WaitForSeconds(0.14f); yield return new WaitForEndOfFrame();
            AddCheck("Player Ao field reaches visible opacity before capture", ao.IsVisible && ao.Boundary.enabled
                && ao.Boundary.startColor.a > 0.40f && ao.DisplayAge >= 0.12f,
                "age=" + ao.DisplayAge + ", alpha=" + ao.Boundary.startColor.a);
            float fieldAge = ao.DisplayAge; Vector3 point = ao.Boundary.GetPosition(0); float remaining = field.PersistentSecondsRemaining;
            bool paused = session.TrySetPaused(true);
            yield return new WaitForSecondsRealtime(0.08f);
            AddCheck("Player pause freezes Ao display and real field lifetime", paused && ao.DisplayAge == fieldAge
                && ao.Boundary.GetPosition(0) == point && field.PersistentSecondsRemaining == remaining,
                "age=" + ao.DisplayAge + ", remaining=" + remaining);
            session.Resume(); yield return Capture("effects-ao-field");
            yield return Restart("After Ao effect review");
            yield return StageSpellEffectTarget(); aka = player.GetComponent<AkaImpactPresentation>(); purple = player.GetComponent<MurasakiImpactPresentation>();
            created = hands.aka.TryToggle(hands.aimMarker.position); yield return new WaitForSeconds(0.25f);
            launched = hands.aka.TryToggle(hands.aimMarker.position); until = Time.realtimeSinceStartupAsDouble + 3;
            while (aka.TotalEffectsStarted == 0 && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return new WaitForSeconds(0.04f); yield return new WaitForEndOfFrame();
            AddCheck("Player real Aka hit retains40 damage25 cost and one shared feedback pool", created && launched && enemyHealth.CurrentHealth == 60
                && energy.CurrentEnergy == 975 && aka.TotalEffectsStarted == 1 && aka.LastImpact.Damage.ActualDamage == 40
                && aka.LastImpact.KnockbackAccepted && aka.GeneratedRendererCount == 2 && purple.TotalHitsStarted == 0,
                "hp=" + enemyHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy + ", effects=" + aka.TotalEffectsStarted);
            AddCheck("Player Aka ring and measured displacement streak actually render", aka.LastShockRing != null && aka.LastShockRing.enabled
                && aka.LastDirectionStreak.enabled && aka.LastShockRing.sharedMaterial == aka.sharedFeedbackMaterial,
                "age=" + aka.LastEffectAge);
            float age = aka.LastEffectAge; point = aka.LastShockRing.GetPosition(0); paused = session.TrySetPaused(true);
            yield return new WaitForSecondsRealtime(0.08f);
            AddCheck("Player pause freezes Aka hit feedback", paused && aka.LastEffectAge == age && aka.LastShockRing.GetPosition(0) == point, "age=" + age);
            session.Resume(); yield return Capture("effects-aka-hit"); yield return new WaitForSeconds(0.3f);
            AddCheck("Player Aka feedback expires without additional damage or cost", aka.ActiveEffectCount == 0
                && enemyHealth.CurrentHealth == 60 && energy.CurrentEnergy == 975, "active=" + aka.ActiveEffectCount);
            yield return Restart("After Aka effect review");
            yield return StageSpellEffectTarget(); purple = player.GetComponent<MurasakiImpactPresentation>();
            hands.ao.TryToggle(hands.aimMarker.position); hands.aka.TryToggle(hands.aimMarker.position);
            bool fused = hands.murasaki.TryToggle(hands.aimMarker.position); yield return new WaitForSeconds(0.32f);
            launched = hands.murasaki.TryToggle(hands.aimMarker.position); until = Time.realtimeSinceStartupAsDouble + 3;
            while (purple.TotalHitsStarted == 0 && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return new WaitForSeconds(0.04f); yield return new WaitForEndOfFrame();
            AddCheck("Player real Murasaki hit retains80 damage50 cost and bright crossed geometry", fused && launched
                && enemyHealth.CurrentHealth == 20 && energy.CurrentEnergy == 950 && purple.TotalHitsStarted == 1 && purple.TotalDissolvesStarted == 0
                && purple.LastResolution.Damage.ActualDamage == 80 && purple.LastPrimaryRing.enabled && purple.LastSecondaryRing.enabled
                && purple.LastCore.enabled && purple.GeneratedRendererCount == 3,
                "hp=" + enemyHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy + ", hits=" + purple.TotalHitsStarted);
            age = purple.LastEffectAge; point = purple.LastPrimaryRing.GetPosition(0); paused = session.TrySetPaused(true);
            yield return new WaitForSecondsRealtime(0.08f);
            AddCheck("Player pause freezes Murasaki hit feedback", paused && purple.LastEffectAge == age
                && purple.LastPrimaryRing.GetPosition(0) == point, "age=" + age);
            session.Resume(); yield return Capture("effects-murasaki-hit"); yield return new WaitForSeconds(0.4f);
            AddCheck("Player Murasaki hit expires without another damage pulse", purple.ActiveEffectCount == 0
                && enemyHealth.CurrentHealth == 20 && energy.CurrentEnergy == 950, "active=" + purple.ActiveEffectCount);
            yield return Restart("After Murasaki hit review");

            yield return StageSpellEffectTarget(); purple = player.GetComponent<MurasakiImpactPresentation>();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Opt-in QA-only spell wall"; wall.transform.position = new Vector3(0, 1.2f, -1.5f);
            wall.transform.localScale = new Vector3(3, 3, 0.2f); Physics.SyncTransforms();
            hands.ao.TryToggle(hands.aimMarker.position); hands.aka.TryToggle(hands.aimMarker.position);
            hands.murasaki.TryToggle(hands.aimMarker.position); yield return new WaitForSeconds(0.32f);
            hands.murasaki.TryToggle(hands.aimMarker.position); until = Time.realtimeSinceStartupAsDouble + 3;
            while (purple.TotalDissolvesStarted == 0 && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return new WaitForEndOfFrame();
            AddCheck("Player preserves user-kept wall blocking with dissolve, not damage flash", enemyHealth.CurrentHealth == 100
                && energy.CurrentEnergy == 950 && purple.TotalHitsStarted == 0 && purple.TotalDissolvesStarted == 1
                && purple.LastResolution.Reason == SpellFlightEndReason.Collision && !purple.LastResolution.Damage.Applied
                && purple.LastPrimaryRing.enabled && !purple.LastSecondaryRing.enabled, "wall rule unchanged; ce=" + energy.CurrentEnergy);
            yield return Capture("effects-murasaki-wall"); Destroy(wall);
            yield return Restart("After Murasaki wall review");

            purple = player.GetComponent<MurasakiImpactPresentation>();
            Place(player, new Vector3(40, 0, -4), Vector3.forward); Place(opponent, new Vector3(8, 0, 8), Vector3.back);
            hands.aimMarker.position = new Vector3(40, 0, 40);
            hands.ao.TryToggle(hands.aimMarker.position); hands.aka.TryToggle(hands.aimMarker.position);
            hands.murasaki.TryToggle(hands.aimMarker.position); yield return new WaitForSeconds(0.32f);
            var orb = hands.murasaki.ActiveOrb; Vector3 start = orb.transform.position;
            hands.murasaki.TryToggle(hands.aimMarker.position); until = Time.realtimeSinceStartupAsDouble + 3;
            while (purple.TotalDissolvesStarted == 0 && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return new WaitForEndOfFrame();
            float travel = Vector3.Distance(start, purple.LastResolution.Point);
            AddCheck("Player real20m exhaustion has one non-damage dissolve", orb == null && purple.TotalHitsStarted == 0
                && purple.TotalDissolvesStarted == 1 && purple.LastResolution.Reason == SpellFlightEndReason.RangeLimit
                && Mathf.Abs(travel - 20f) < 0.002f && enemyHealth.CurrentHealth == 100 && energy.CurrentEnergy == 950,
                "travel=" + travel + ", hp=" + enemyHealth.CurrentHealth);
            yield return new WaitForSeconds(0.25f);
            AddCheck("Player range dissolve expires and releases the destroyed orb reference", purple.ActiveEffectCount == 0
                && purple.TrackedOrb == null, "active=" + purple.ActiveEffectCount);
            yield return Restart("After Murasaki range review");
            yield return StageSpellEffectTarget(); purple = player.GetComponent<MurasakiImpactPresentation>();
            hands.ao.TryToggle(hands.aimMarker.position); hands.aka.TryToggle(hands.aimMarker.position);
            hands.murasaki.TryToggle(hands.aimMarker.position); playerHealth.ApplyDamage(9999);
            yield return null; yield return new WaitForEndOfFrame();
            AddCheck("Player KO cancellation never fabricates a Murasaki explosion", hands.murasaki.ActiveOrb == null
                && purple.TotalHitsStarted == 0 && purple.TotalDissolvesStarted == 0 && purple.GeneratedRendererCount == 0,
                "hits=" + purple.TotalHitsStarted + ", dissolves=" + purple.TotalDissolvesStarted);
            yield return Restart("After spell effect cancellation review");
            ao = player.GetComponent<AoPullFieldPresentation>(); aka = player.GetComponent<AkaImpactPresentation>();
            purple = player.GetComponent<MurasakiImpactPresentation>();
            AddCheck("Player reload restores full resources with all three effect pools empty", playerHealth.CurrentHealth == 100
                && enemyHealth.CurrentHealth == 100 && energy.CurrentEnergy == 1000 && ao.GeneratedRendererCount == 0
                && aka.GeneratedRendererCount == 0 && purple.GeneratedRendererCount == 0,
                "hp=" + playerHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy);
        }

        private IEnumerator VerifyOpponentModes()
        {
            var ai = opponent.GetComponent<PracticeOpponent>();
            var punch = opponent.GetComponent<PunchAttack>();
            Place(player, new Vector3(0, 0, -0.65f), Vector3.forward);
            Place(opponent, new Vector3(0, 0, 0.65f), Vector3.back);
            int hp = playerHealth.CurrentHealth, ce = energy.CurrentEnergy;
            Vector3 position = opponent.transform.position;
            bool selected = opponentOptions.TrySetMode(PracticeOpponentMode.Stationary);
            ai.enabled = true;
            yield return new WaitForSecondsRealtime(1.3f);
            AddCheck("Enabled stationary AI neither moves nor attacks after its opening interval", selected && ai.enabled
                && ai.IsPassive && Vector3.Distance(position, opponent.transform.position) < 0.0001f
                && playerHealth.CurrentHealth == hp && energy.CurrentEnergy == ce && !punch.IsAttacking,
                "hp=" + playerHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy + ", passive=" + ai.IsPassive);
            bool sparring = opponentOptions.TrySetMode(PracticeOpponentMode.Sparring);
            yield return new WaitForSecondsRealtime(0.3f);
            AddCheck("Returning to sparring preserves the existing opening grace", sparring && !ai.IsPassive
                && playerHealth.CurrentHealth == hp && !punch.IsAttacking, "hp=" + playerHealth.CurrentHealth);
            double until = Time.realtimeSinceStartupAsDouble + 3;
            while (playerHealth.CurrentHealth == hp && Time.realtimeSinceStartupAsDouble < until) yield return null;
            AddCheck("Sparring uses one ordinary20-damage hit without player-energy cost", playerHealth.CurrentHealth == hp - 20
                && energy.CurrentEnergy == ce, "hp=" + playerHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy);
            opponentOptions.TrySetMode(PracticeOpponentMode.Stationary);
            int after = playerHealth.CurrentHealth;
            yield return new WaitForSecondsRealtime(0.9f);
            AddCheck("Stationary cancels autonomous followup without refunding applied damage", ai.IsPassive
                && !punch.IsAttacking && playerHealth.CurrentHealth == after && energy.CurrentEnergy == ce,
                "hp=" + playerHealth.CurrentHealth);
            ai.enabled = false;
            opponentOptions.TrySetMode(PracticeOpponentMode.Sparring);
            bool attack = punch.TryPunchTimed(false, 0.5f, 0.5f);
            bool stationary = opponentOptions.TrySetMode(PracticeOpponentMode.Stationary);
            yield return new WaitForSecondsRealtime(0.7f);
            AddCheck("Stationary cancels a pending windup before future damage", attack && stationary && !punch.IsAttacking
                && playerHealth.CurrentHealth == after && energy.CurrentEnergy == ce, "hp=" + playerHealth.CurrentHealth);
            yield return RestartPracticeFromPause();
        }

        private IEnumerator RestartPracticeFromPause()
        {
            var duel = GameObject.Find("Prototype HUD").GetComponent<DuelResult>();
            AddCheck("Practice reset cannot bypass fighting R or unpaused eligibility", !duel.TryRestart()
                && !duel.TryRestartPractice() && !duel.IsRestarting, "Outcome=" + duel.Outcome);
            bool selected = framePacing.TrySetMode(PracticeFrameMode.Limit120)
                && opponentOptions.TrySetMode(PracticeOpponentMode.Stationary);
            hands.aimMarker.position = new Vector3(0, 0, 8);
            bool blue = hands.ao.TryToggle(hands.aimMarker.position);
            bool red = hands.aka.TryToggle(hands.aimMarker.position);
            var oldBlue = hands.ao.ActiveOrb; var oldRed = hands.aka.ActiveOrb;
            bool paused = session.TrySetPaused(true);
            yield return null; yield return null;
            AddCheck("Practice reset stages damaged HP spent energy and held spells", selected && blue && red && paused
                && playerHealth.CurrentHealth == 80 && energy.CurrentEnergy == 950 && oldBlue != null && oldRed != null
                && session.IsPaused && session.RestartButton != null && session.RestartButton.interactable,
                "hp=" + playerHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy);
            ValidateLayout("paused-before-practice-reset");
            yield return Capture("paused-before-practice-reset");
            var previous = player;
            var previousSession = session;
            int loads = 0;
            UnityEngine.Events.UnityAction<Scene, LoadSceneMode> countLoad = (scene, mode) =>
            { if (scene.path == ScenePath) loads++; };
            SceneManager.sceneLoaded += countLoad;
            try
            {
                // Invoke the configured real button's callback. Pointer hit testing is
                // covered separately by the Editor synthetic-input fixture.
                session.RestartButton.onClick.Invoke();
                AddCheck("Practice button accepts only one load and freezes old combat", duel.IsRestarting
                    && !duel.TryRestartPractice() && !duel.TryRestart() && !session.TrySetPaused(false)
                    && playerHealth.IsDamageStopped && enemyHealth.IsDamageStopped,
                    "restarting=" + duel.IsRestarting);
                double until = Time.realtimeSinceStartupAsDouble + 8;
                while ((GameObject.Find("Player") == null || GameObject.Find("Player") == previous)
                    && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return null; yield return null;
                var pacing = FindObjectsByType<PracticeFramePacing>();
                AddCheck("Practice reset preserves120 selected frame mode before QA changes it", pacing.Length == 1
                    && pacing[0].Mode == PracticeFrameMode.Limit120 && Application.targetFrameRate == 120
                    && QualitySettings.vSyncCount == 0, "count=" + pacing.Length + ", target=" + Application.targetFrameRate);
                Prepare();
                AddCheck("Practice reset creates one fresh full-resource round without old spell objects", loads == 1
                    && player != previous && previousSession == null && oldBlue == null && oldRed == null
                    && playerHealth.CurrentHealth == 100 && enemyHealth.CurrentHealth == 100 && energy.CurrentEnergy == 1000
                    && combo.Stage == -1 && !combo.FollowupBuffered && combo.StartedAttacks == 0 && hands.motion.GraphReady
                    && hands.ao.State == SpellState.Empty && hands.aka.State == SpellState.Empty
                    && hands.murasaki.State == SpellState.Empty && FindObjectsByType<SpellOrb>().Length == 0
                    && FindObjectsByType<SpellVisualFeedback>().Length == 0,
                    "loads=" + loads + ", hp=" + playerHealth.CurrentHealth + ", ce=" + energy.CurrentEnergy);
                AddCheck("Practice reset restores time audio hidden pause and selected opponent mode", !session.IsPaused
                    && !session.PausePanel.activeSelf && Mathf.Approximately(Time.timeScale, 1) && !AudioListener.pause
                    && opponentOptions.Mode == PracticeOpponentMode.Stationary && opponentOptions.Opponent.IsPassive,
                    "time=" + Time.timeScale + ", audio=" + AudioListener.pause + ", mode=" + opponentOptions.Mode);
                yield return Capture("after-practice-reset");
            }
            finally { SceneManager.sceneLoaded -= countLoad; }
        }
    }
}
#endif
