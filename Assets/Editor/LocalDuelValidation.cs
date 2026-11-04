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
    public static class LocalDuelValidation
    {
        private const string Key = "JujutsuDuel.LocalDuelQA";
        static LocalDuelValidation() { EditorApplication.playModeStateChanged += OnState; }

        [MenuItem("Tools/JujutsuDuel/Local Duel/2 Verify complete game flow")]
        public static void Verify()
        {
            Guard();
            EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }
        private static void OnState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
            SessionState.SetBool(Key, false);
            LocalDuelVerification.Begin("Logs/LocalDuel-20261102/Editor/verification.json", false);
        }
        private static void Guard()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish importing/compiling first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene preserved.");
        }

        [MenuItem("Tools/JujutsuDuel/Local Duel/3 Build Windows game")]
        public static void Build()
        {
            Guard();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("Existing Windows target required; no platform change made.");
            string folder = "Build/LocalDuel-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Directory.CreateDirectory(folder);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { LocalDuelMenu.SelectionScene, LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene },
                locationPathName = folder + "/JujutsuDuel.exe", target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            File.WriteAllText("Logs/LocalDuel-20261102/build.json", JsonUtility.ToJson(new BuildRecord {
                result = report.summary.result.ToString(), errors = report.summary.totalErrors,
                warnings = report.summary.totalWarnings, executable = Path.GetFullPath(folder + "/JujutsuDuel.exe")
            }, true));
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Local Duel build failed.");
        }
        [Serializable] private sealed class BuildRecord
        {
            public string result, executable;
            public int errors, warnings;
        }
    }
}
#endif
