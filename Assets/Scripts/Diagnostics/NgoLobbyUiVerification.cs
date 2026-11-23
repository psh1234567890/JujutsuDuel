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
            host.AddComponent<NgoLobbyUiVerification>();
        }

        private IEnumerator Start()
        {
            yield return null;
            var report = new Report();
            void CheckThat(string name, bool passed) =>
                report.checks.Add(new Check { name = name, passed = passed });

            CheckThat("NGO lobby loaded for layout verification",
                FindAnyObjectByType<DuelNgoLobby>() != null);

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
            DuelCameraJuice.MotionScale = savedMotion;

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
