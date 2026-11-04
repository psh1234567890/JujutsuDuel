#if UNITY_EDITOR
using System;
using System.IO;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class GojoTwoHitBuild
    {
        public const string Output = "Build/GojoTwoHit-20261025-overnight/JujutsuDuelTwoHit.exe";
        private const string Report = "Logs/GojoTwoHit/standalone-build.json";

        [MenuItem("Tools/JujutsuDuel/TwoHit/3 Build isolated Windows smoke player")]
        public static void Schedule()
        {
            if (Application.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Stop Play and finish compiling first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved; build not started.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64
                || !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64)
                || PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) != ScriptingImplementation.Mono2x)
                throw new InvalidOperationException("Existing Windows Mono support required. No install, target switch or backend change performed.");
            if (Directory.Exists(Path.GetDirectoryName(Output))) throw new IOException("Smoke output already exists; no prior build overwritten.");
            EditorApplication.delayCall += Perform;
        }

        private static void Perform()
        {
            Directory.CreateDirectory("Logs/GojoTwoHit");
            try
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    // Explicit list: do not edit the project's scene order or default startup.
                    scenes = new[] { GojoTwoHitSetup.ScenePath },
                    locationPathName = Output,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development
                });
                File.WriteAllText(Report, Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    result = report.summary.result.ToString(), errors = report.summary.totalErrors,
                    warnings = report.summary.totalWarnings, bytes = report.summary.totalSize,
                    seconds = report.summary.totalTime.TotalSeconds,
                    output = Output, scene = GojoTwoHitSetup.ScenePath,
                    development = true, backend = "Mono", buildSceneOrderChanged = false
                }, Newtonsoft.Json.Formatting.Indented));
                if (report.summary.result != BuildResult.Succeeded) Debug.LogError("Two-hit standalone build did not succeed.");
            }
            catch (Exception error)
            {
                File.WriteAllText(Report, Newtonsoft.Json.JsonConvert.SerializeObject(new
                { result = "Exception", error = error.Message, output = Output }, Newtonsoft.Json.Formatting.Indented));
                Debug.LogException(error);
            }
        }
    }
}
#endif
