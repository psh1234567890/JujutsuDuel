#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JujutsuDuel.NgoPrototype;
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
                bool Visible(Rect r) => r.xMin >= 0 && r.yMin >= 0
                    && r.xMax <= size.x && r.yMax <= size.y
                    && r.width > 0 && r.height > 0;
                CheckThat("Expanded LAN panel fits " + size.x + "x" + size.y, Visible(expanded));
                CheckThat("Combat panel fits " + size.x + "x" + size.y, Visible(compact));
                CheckThat("Combat panel stays smaller at " + size.x + "x" + size.y,
                    compact.width < expanded.width && compact.height < expanded.height);
            }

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
