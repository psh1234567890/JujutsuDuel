#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JujutsuDuel.NgoPrototype;
using JujutsuDuel.Prototype;
using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    // Standalone opt-in verification for the responsive LAN GUI geometry.
    // It never opens ports or modifies real connection state.
    internal sealed class NgoLobbyUiVerification : MonoBehaviour
    {
        [Serializable] internal sealed class Check
        {
            public string name;
            public bool passed;
        }

        [Serializable] internal sealed class Report
        {
            public bool completed;
            public bool passed;
            public List<Check> checks = new List<Check>();
        }

        private const string ArgumentPrefix = "--ngo-lobby-ui-qa=";
        private static string output;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Application.isEditor) return;
            string arg = Environment.GetCommandLineArgs()
                .FirstOrDefault(item => item.StartsWith(ArgumentPrefix, StringComparison.Ordinal));
            if (arg == null) return;
            output = Path.GetFullPath(arg.Substring(ArgumentPrefix.Length));
            var host = new GameObject("Opt-in NGO Lobby UI geometry verification");
            DontDestroyOnLoad(host);
            host.AddComponent<NgoLobbyUiVerification>();
        }

        private IEnumerator Start()
        {
            yield return null;
            float deadline = Time.realtimeSinceStartup + 12f;
            while (FindAnyObjectByType<DuelNgoLobby>() == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            var report = new Report();
            void CheckThat(string name, bool passed) =>
                report.checks.Add(new Check { name = name, passed = passed });

            var lobby = FindAnyObjectByType<DuelNgoLobby>();
            CheckThat("NGO lobby loaded for layout verification", lobby != null);
            Font font = DuelGuiLanguage.KoreanFont;
            CheckThat("NGO uses a bundled font with Korean and Latin glyphs",
                lobby != null && font != null && font == lobby.UiFont &&
                "한국어영어방만들기체력EN".All(font.HasCharacter));
            bool previousKorean = DuelGuiLanguage.Korean;
            string previousLanguage = PlayerPrefs.GetString(DuelGuiLanguage.PreferenceKey, "");
            try
            {
                PlayerPrefs.DeleteKey(DuelGuiLanguage.PreferenceKey);
                CheckThat("New NGO installations default to Korean", DuelGuiLanguage.ReadPreference());
                DuelGuiLanguage.SetKorean(false);
                CheckThat("English applies immediately and saves", !DuelGuiLanguage.Korean
                    && !DuelGuiLanguage.ReadPreference());
                DuelGuiLanguage.SetKorean(true);
                CheckThat("Korean applies immediately and saves", DuelGuiLanguage.Korean
                    && DuelGuiLanguage.ReadPreference());
            }
            finally
            {
                DuelGuiLanguage.SetKorean(previousKorean);
                if (previousLanguage == "") PlayerPrefs.DeleteKey(DuelGuiLanguage.PreferenceKey);
                else PlayerPrefs.SetString(DuelGuiLanguage.PreferenceKey, previousLanguage);
                PlayerPrefs.Save();
            }
            CheckThat("Korean result, English combat and Korean altitude text are available",
                DuelNgoLobby.ResultTitle(DuelNgoFighter.RoundState.Won, true) == "승리"
                && CombatAimCue.Text(true, AkaAimStatus.None, korean: false) == "Black Flash · Right-click now"
                && AerialOpponentCue.DistanceText(Vector3.zero, new Vector3(0f, 12f, 16f), true) == "20m  |  위 12m");

            foreach (Vector2Int size in new[]
            {
                new Vector2Int(800, 600), new Vector2Int(1024, 768),
                new Vector2Int(1280, 720), new Vector2Int(1920, 1080),
                new Vector2Int(2560, 1080)
            })
            {
                Rect expanded = DuelNgoLobby.LayoutBounds(size.x, size.y, false);
                Rect compact = DuelNgoLobby.LayoutBounds(size.x, size.y, true);
                Rect result = DuelNgoLobby.ResultLayoutBounds(size.x, size.y);
                bool Visible(Rect r) => r.xMin >= 0 && r.yMin >= 0
                    && r.xMax <= size.x && r.yMax <= size.y
                    && r.width > 0 && r.height > 0;
                CheckThat("Expanded LAN panel fits " + size.x + "x" + size.y, Visible(expanded));
                CheckThat("Combat panel fits " + size.x + "x" + size.y, Visible(compact));
                CheckThat("Combat panel stays smaller at " + size.x + "x" + size.y,
                    compact.width < expanded.width && compact.height < expanded.height);
                CheckThat("Terminal result modal fits " + size.x + "x" + size.y, Visible(result)
                    && result.width >= 300f && result.height >= 280f);
            }

            foreach (var state in new[]
            {
                DuelNgoFighter.RoundState.Waiting, DuelNgoFighter.RoundState.Active,
                DuelNgoFighter.RoundState.Won, DuelNgoFighter.RoundState.Lost,
                DuelNgoFighter.RoundState.Draw
            })
            {
                bool terminal = state == DuelNgoFighter.RoundState.Won
                    || state == DuelNgoFighter.RoundState.Lost || state == DuelNgoFighter.RoundState.Draw;
                CheckThat("Only terminal states show results: " + state,
                    DuelNgoLobby.IsResult(state) == terminal);
                string label = DuelNgoLobby.ResultTitle(state);
                bool meaningful = state switch
                {
                    DuelNgoFighter.RoundState.Won => label == "VICTORY",
                    DuelNgoFighter.RoundState.Lost => label == "DEFEAT",
                    DuelNgoFighter.RoundState.Draw => label == "DRAW",
                    _ => string.IsNullOrEmpty(label)
                };
                CheckThat("Round presentation maps verified state: " + state, meaningful);
            }

            // Shared camera model is presentation-only; no server RPC involved.
            float savedMotion = DuelCameraJuice.MotionScale;
            DuelCameraJuice.MotionScale = 1f;
            var juice = new DuelCameraJuice();
            juice.Reset(62f, Vector3.zero);
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                false, false, false, false, false, false);
            float rest = juice.FieldOfView;
            juice.Dash();
            juice.Step(new Vector3(0f, 0f, .1f), Quaternion.identity, 1f / 60f,
                false, false, false, false, true, false);
            CheckThat("NGO dynamic dash camera expands FOV", juice.FieldOfView > rest);
            juice.Hit(120, true);
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                false, false, false, false, false, false);
            CheckThat("NGO hit shock remains bounded", juice.Trauma > 0f
                && Mathf.Abs(juice.Roll) <= 1.6f);
            DuelCameraJuice.MotionScale = 0f;
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                false, false, false, false, false, false);
            CheckThat("NGO camera accessibility zeroes shake", juice.Roll == 0f
                && juice.PositionOffset == Vector3.zero);
            DuelCameraJuice.MotionScale = 1f;
            juice.Hit(150, true);
            juice.Dash();
            juice.Step(Vector3.zero, Quaternion.identity, 1f / 60f,
                true, false, false, true, true, false);
            CheckThat("NGO first person retains stable eye position",
                juice.PositionOffset == Vector3.zero && juice.Roll == 0f);
            float ground = DuelCameraOrbit.DesiredFramingScale(0f, false, 100f, 0f, false, false, 1f);
            CheckThat("NGO close duel expands shared framing",
                DuelCameraOrbit.DesiredFramingScale(0f, false, 2f, 0f, false, false, 1f) > ground);
            CheckThat("NGO aerial pursuit expands shared framing",
                DuelCameraOrbit.DesiredFramingScale(42f, true, 30f, 20f, false, false, 1f) > ground);
            CheckThat("NGO reduced motion preserves default framing",
                Mathf.Approximately(DuelCameraOrbit.DesiredFramingScale(42f, true, 2f, 20f,
                    false, false, 0f), ground));
            DuelCameraJuice.MotionScale = savedMotion;

            // Pure serialization checks exercise every independent slot without
            // connecting or mutating a live host/remote player.
            var adaptation = new MahoragaAdaptation();
            foreach (var phenomenon in MahoragaAdaptation.DisplayOrder)
                adaptation.Observe(phenomenon);
            ulong all = adaptation.PackSnapshot(false, false);
            CheckThat("Six distinct adaptation observations round-trip through one ulong",
                adaptation.ObservedCount == 6
                && MahoragaAdaptation.DisplayOrder.All(phenomenon =>
                    MahoragaAdaptation.UnpackProgress(all, phenomenon,
                        out int stage, out int limit, out int seconds)
                    && stage == 0 && limit == MahoragaAdaptation.StageLimit(phenomenon)
                    && seconds == 30));
            adaptation.Observe(MahoragaAdaptation.Phenomenon.Blue);
            adaptation.Tick(20f);
            ulong midway = adaptation.PackSnapshot(true, true);
            CheckThat("Repeated Blue and concurrent Red retain independent timers",
                MahoragaAdaptation.UnpackProgress(midway,
                    MahoragaAdaptation.Phenomenon.Blue, out int blue, out _, out int blueSeconds)
                && blue == 1 && blueSeconds == 30
                && MahoragaAdaptation.UnpackProgress(midway,
                    MahoragaAdaptation.Phenomenon.Red, out int red, out _, out int redSeconds)
                && red == 0 && redSeconds == 10);
            CheckThat("The same snapshot carries pause and summon/borrowed identity",
                MahoragaAdaptation.SnapshotHasWheel(midway)
                && MahoragaAdaptation.SnapshotPaused(midway)
                && MahoragaAdaptation.SnapshotSummoned(midway)
                && !MahoragaAdaptation.SnapshotPaused(all)
                && !MahoragaAdaptation.SnapshotSummoned(all));
            adaptation.Tick(10f);
            CheckThat("Blue and Red remain separate after both have advanced",
                adaptation.StageOf(MahoragaAdaptation.Phenomenon.Blue) == 1
                && adaptation.StageOf(MahoragaAdaptation.Phenomenon.Red) == 1
                && MahoragaAdaptation.SnapshotHasWheel(adaptation.PackSnapshot(false, true)));
            CheckThat("Zero payload hides a non-existent Mahoraga/wheel",
                !MahoragaAdaptation.SnapshotHasWheel(0UL)
                && !MahoragaAdaptation.UnpackProgress(0UL,
                    MahoragaAdaptation.Phenomenon.Blue, out _, out _, out _));
            var emptyWheel = new MahoragaAdaptation();
            CheckThat("Newly borrowed wheel is visible before any adaptation is observed",
                MahoragaAdaptation.SnapshotHasWheel(emptyWheel.PackSnapshot(false, false))
                && MahoragaAdaptation.DisplayOrder.All(phenomenon =>
                    !MahoragaAdaptation.UnpackProgress(emptyWheel.PackSnapshot(false, false),
                        phenomenon, out _, out _, out _)));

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

            var cueActor = new Vector3(0f, 300f, 0f);
            Vector3 cueEye = cueActor + new Vector3(0f, 1.5f, -4f);
            Vector3 cueOpponent = cueActor + Vector3.forward * 8f;
            Vector3 cueChest = SummonOcclusionCue.Chest(cueOpponent);
            var summonBounds = new Bounds(cueEye + Vector3.forward * 2f, new Vector3(2f, 3f, 2f));
            CheckThat("Summon cue detects a nearby summon on the camera ray",
                SummonOcclusionCue.IsOccluding(cueEye, cueChest, summonBounds)
                && SummonOcclusionCue.IsOccluding(summonBounds.center, cueChest, summonBounds));
            summonBounds.center += Vector3.right * 5f;
            CheckThat("Summon cue ignores a nearby summon to the side",
                !SummonOcclusionCue.IsOccluding(cueEye, cueChest, summonBounds));
            summonBounds.center = cueEye + Vector3.forward * 8f;
            CheckThat("Summon cue ignores far and behind-target summons",
                !SummonOcclusionCue.IsOccluding(cueEye, cueChest, summonBounds)
                && !SummonOcclusionCue.IsOccluding(cueEye, cueEye + Vector3.forward, summonBounds));
            CheckThat("Summon cue permits clear sight before adding city geometry",
                SummonOcclusionCue.HasClearSight(cueEye, cueActor, cueOpponent));
            var cueWall = new GameObject("Summon cue test wall");
            cueWall.layer = LayerMask.NameToLayer(CityArena.GeometryLayer);
            cueWall.transform.position = cueActor + new Vector3(0f, 1.5f, 2f);
            cueWall.AddComponent<BoxCollider>().size = new Vector3(4f, 4f, .3f);
            Physics.SyncTransforms();
            CheckThat("Summon cue cannot reveal a fighter behind city geometry",
                !SummonOcclusionCue.HasClearSight(cueEye, cueActor, cueOpponent));
            Destroy(cueWall);

            CheckThat("Trimmed combo blends at entry and recovery while retaining full contact pose",
                GojoTwoHitMotion.TrimmedStrikeBlend(0f, .06f, .18f) == 0f
                && GojoTwoHitMotion.TrimmedStrikeBlend(.02f, .06f, .18f) > 0f
                && GojoTwoHitMotion.TrimmedStrikeBlend(.06f, .06f, .18f) == 1f
                && GojoTwoHitMotion.TrimmedStrikeBlend(.22f, .06f, .18f) < 1f);
            CheckThat("Aim cue distinguishes Blue chanting and readiness",
                CombatAimCue.Text(false, AkaAimStatus.None, false, true, false) == "아오 · 영창 중"
                && CombatAimCue.Text(false, AkaAimStatus.None, false, true, true) == "아오 · Q 발사 가능");
            CheckThat("Domain startup takes precedence over held spell prompts",
                CombatAimCue.Text(false, AkaAimStatus.Ready, true, true, true) == "영역전개 · 전개 중");

            CheckThat("Combo early buffer extends normal grace by 120ms",
                Mathf.Abs(GojoTwoHitCombo.BufferWindow(.3f) - .42f) < .001f);
            CheckThat("Combo early input accepted within extended window only",
                GojoTwoHitCombo.InsideBufferWindow(.36f, .3f)
                && !GojoTwoHitCombo.InsideBufferWindow(.43f, .3f));
            CheckThat("Combo respects zero window and existing larger configured grace",
                !GojoTwoHitCombo.InsideBufferWindow(0f, 0f)
                && Mathf.Approximately(GojoTwoHitCombo.BufferWindow(.5f), .5f));

            bool aimParity = true;
            foreach (float yaw in new[] { -179f, -90f, 0f, 120f, 179f })
            foreach (float pitch in new[] { -80f, -45f, 0f, 45f, 80f })
            foreach (bool eye in new[] { false, true })
            {
                var rotation = Quaternion.Euler(-pitch, yaw, 0f);
                Vector2 angles = DuelCameraOrbit.NetworkAimAngles(rotation * Vector3.forward);
                Vector3 actor = new Vector3(0f, 300f, 0f);
                Vector3 localPoint = DuelCameraOrbit.AimRay(actor, rotation, eye, 1.65f)
                    .GetPoint(DuelCameraOrbit.AimDistance);
                Vector3 networkPoint = DuelCameraOrbit.NetworkAimPoint(actor, angles.x, angles.y, eye, 1.65f);
                aimParity &= Vector3.Distance(localPoint, networkPoint) < .003f;
            }
            CheckThat("NGO aim preview matches server reconstruction for 50 angle and view combinations", aimParity);
            CheckThat("Network pitch stays inside the established 80-degree bound",
                Quaternion.Angle(DuelCameraOrbit.NetworkAimRotation(0f, 120f),
                    Quaternion.Euler(-80f, 0f, 0f)) < .05f);

            report.completed = true;
            report.passed = report.checks.All(check => check.passed);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, JsonUtility.ToJson(report, true));
            Debug.Log("[NGO LOBBY UI] " + (report.passed ? "PASS" : "FAIL") +
                " " + report.checks.Count + " checks");
            Application.Quit(report.passed ? 0 : 1);
        }
    }
}
#endif
