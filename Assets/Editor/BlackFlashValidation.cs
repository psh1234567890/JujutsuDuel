#if UNITY_EDITOR
using System;
using System.IO;
using JujutsuDuel.Diagnostics;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    [InitializeOnLoad]
    public static class BlackFlashValidation
    {
        private const string Key = "JujutsuDuel.BlackFlashQA";
        static BlackFlashValidation() { EditorApplication.playModeStateChanged += OnState; }

        [MenuItem("Tools/JujutsuDuel/Black Flash/2 Verify Black Flash and Korean UI")]
        public static void VerifyFeature() { Start("feature"); }
        [MenuItem("Tools/JujutsuDuel/Black Flash/3 Verify existing game flow")]
        public static void VerifyFlow() { Start("flow"); }
        [MenuItem("Tools/JujutsuDuel/Sukuna/Verify combat motions")]
        public static void VerifySukuna() { Start("sukuna"); }
        [MenuItem("Tools/JujutsuDuel/Mahoraga/Verify summon")]
        public static void VerifyMahoraga() { Start("mahoraga"); }
        private static void Start(string suite)
        {
            Guard();
            EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
            SessionState.SetString(Key, suite);
            EditorApplication.EnterPlaymode();
        }
        private static void OnState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            string suite = SessionState.GetString(Key, "");
            SessionState.EraseString(Key);
            if (suite == "feature") BlackFlashVerification.Begin(BlackFlashKoreanSetup.Evidence + "/Editor/feature.json", false);
            else if (suite == "flow") LocalDuelVerification.Begin(BlackFlashKoreanSetup.Evidence + "/Editor/game-flow.json", false);
            else if (suite == "sukuna") LocalDuelVerification.Begin(SukunaCombatMotionSetup.Evidence + "/Editor/game-flow.json", false, true);
            else if (suite == "mahoraga") LocalDuelVerification.Begin(MahoragaCombatSetup.Evidence + "/Editor/game-flow.json", false, true, true);
        }
        private static void Guard()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish compiling/importing first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene preserved.");
        }
        [MenuItem("Tools/JujutsuDuel/Black Flash/4 Build Korean Windows game")]
        public static void Build() { BuildPlayer("BlackFlash-Korean", BlackFlashKoreanSetup.Evidence); }

        [MenuItem("Tools/JujutsuDuel/Sukuna/Build Windows game")]
        public static void BuildSukuna() { BuildPlayer("SukunaCombatMotion", SukunaCombatMotionSetup.Evidence); }

        [MenuItem("Tools/JujutsuDuel/Mahoraga/Build Windows game")]
        public static void BuildMahoraga() { BuildPlayer("MahoragaCombat", MahoragaCombatSetup.Evidence); }

        [MenuItem("Tools/JujutsuDuel/Domain Expansion/Build Windows game")]
        public static void BuildDomains() { BuildPlayer("DuelDomain", DuelDomainSetup.Evidence); }

        [MenuItem("Tools/JujutsuDuel/Air Combat/Build Windows game")]
        public static void BuildAirCombat() { BuildPlayer("DuelAir", DuelAirSetup.Evidence); }

        private static void BuildPlayer(string label, string evidence)
        {
            Guard();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("Existing Windows target required.");
            string folder = "Build/" + label + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Directory.CreateDirectory(folder);
            Directory.CreateDirectory(evidence);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { LocalDuelMenu.SelectionScene, LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene },
                locationPathName = folder + "/JujutsuDuel.exe", target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None, extraScriptingDefines = new[] { "JUJUTSU_LOCAL_QA" }
            });
            File.WriteAllText(evidence + "/build.json", JsonUtility.ToJson(new BuildRecord {
                result = report.summary.result.ToString(), errors = report.summary.totalErrors,
                warnings = report.summary.totalWarnings, executable = Path.GetFullPath(folder + "/JujutsuDuel.exe")
            }, true));
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Korean Black Flash build failed.");
            Directory.CreateDirectory(folder + "/Licenses");
            File.Copy("Assets/Fonts/Korean/OFL.txt", folder + "/Licenses/NotoSansKR-OFL.txt", false);
        }
        [Serializable] private sealed class BuildRecord
        {
            public string result, executable;
            public int errors, warnings;
        }
    }
}
#endif
