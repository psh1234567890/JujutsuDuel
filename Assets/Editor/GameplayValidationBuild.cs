#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class GameplayValidationBuild
    {
        private const string ScenePath = "Assets/Scenes/GojoSpellHandsSparring.unity";
        private const string ReportFolder = "Logs/Gameplay-20261027";

        [Serializable] private sealed class BuildRecord
        {
            public string result, failure, output, scene, unityVersion, backend;
            public int errors, warnings;
            public ulong bytes;
            public double seconds;
            public bool development, buildSceneOrderChanged;
            public string[] errorMessages;
        }

        [MenuItem("Tools/JujutsuDuel/Validation/Build latest gameplay Windows player")]
        public static void Schedule()
        {
            ValidatePreconditions();
            // Run inside the explicit command so CLI jobs can track completion.
            // An unfocused Editor may defer delayCall for an unbounded period.
            EditorApplication.delayCall -= Perform;
            Perform();
        }

        [MenuItem("Tools/JujutsuDuel/Validation/Build spell casts Windows player")]
        public static void ScheduleSpellCasts()
        {
            ValidatePreconditions();
            if (SceneManager.GetActiveScene().path != ScenePath)
                throw new InvalidOperationException("Open the saved current practice scene first.");
            var hands = GameObject.Find("Player")?.GetComponentInChildren<JujutsuDuel.Prototype.GojoSpellHands>();
            if (hands == null || !hands.animateAoCast || !hands.animateAkaCast || !hands.animateMurasakiCast)
                throw new InvalidOperationException("The saved current scene must retain all three cast trials.");
            Perform(true);
        }

        [MenuItem("Tools/JujutsuDuel/Validation/Build spell effects Windows player")]
        public static void ScheduleSpellEffects()
        {
            ValidateSpellEffects();
            Perform(true, true);
        }

        [MenuItem("Tools/JujutsuDuel/Validation/Build empowered heavy Windows player")]
        public static void ScheduleEmpoweredHeavy()
        {
            ValidateSpellEffects();
            var player = GameObject.Find("Player");
            var combo = player.GetComponent<JujutsuDuel.Prototype.GojoTwoHitCombo>();
            var motion = player.GetComponentInChildren<JujutsuDuel.Prototype.GojoTwoHitMotion>();
            if (combo == null || combo.empoweredPunch == null || motion == null
                || AssetDatabase.GetAssetPath(combo.empoweredPunch) != "Assets/Art/Characters/Gojo/Punches/01_HeavyRightPunch.fbx"
                || Mathf.Abs(combo.empoweredPunch.length - 2f) > 0.001f
                || !Mathf.Approximately(combo.empoweredPlaybackSpeed, 1f)
                || !Mathf.Approximately(combo.empoweredContact, 0.55f)
                || !Mathf.Approximately(combo.empoweredRecoveryMultiplier, 1f)
                || motion.rightEmpoweredFist == null || motion.leftEmpoweredFist == null)
                throw new InvalidOperationException("The saved current scene must retain the accepted original heavy-right profile.");
            Perform(true, true, true);
        }

        private static void ValidateSpellEffects()
        {
            ValidatePreconditions();
            if (SceneManager.GetActiveScene().path != ScenePath)
                throw new InvalidOperationException("Open the saved current practice scene first.");
            var player = GameObject.Find("Player");
            var hands = player != null ? player.GetComponentInChildren<JujutsuDuel.Prototype.GojoSpellHands>() : null;
            var ao = player != null ? player.GetComponent<JujutsuDuel.Prototype.AoPullFieldPresentation>() : null;
            var aka = player != null ? player.GetComponent<JujutsuDuel.Prototype.AkaImpactPresentation>() : null;
            var purple = player != null ? player.GetComponent<JujutsuDuel.Prototype.MurasakiImpactPresentation>() : null;
            if (hands == null || !hands.animateAoCast || !hands.animateAkaCast || !hands.animateMurasakiCast
                || ao == null || !ao.enabled || !ao.showField || ao.source != hands.ao
                || aka == null || !aka.enabled || !aka.showImpacts || aka.source != hands.aka
                || purple == null || !purple.enabled || !purple.showImpacts || purple.source != hands.murasaki)
                throw new InvalidOperationException("The saved current scene must retain all cast and spell-effect opt-ins.");
        }

        [MenuItem("Tools/JujutsuDuel/Validation/Reload scripting domain for clean build")]
        public static void ReloadScriptingDomain()
        {
            ValidatePreconditions();
            // Discard temporary Roslyn evaluation assemblies before a build. Does
            // not restart the application, install anything or modify assets.
            EditorUtility.RequestScriptReload();
        }

        private static void ValidatePreconditions()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish importing/compiling first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Dirty scene preserved; build not started.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64
                || !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64)
                || PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) != ScriptingImplementation.Mono2x)
                throw new InvalidOperationException("Existing active Windows Mono support required. No target, backend or installation change performed.");
            if (!File.Exists(ScenePath)) throw new FileNotFoundException("Latest gameplay scene not found.", ScenePath);
        }

        private static void Perform()
        {
            Perform(false);
        }

        private static void Perform(bool spellCasts, bool spellEffects = false, bool empoweredHeavy = false)
        {
            ValidatePreconditions();
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string reportFolder = empoweredHeavy ? "Logs/EmpoweredHeavyBuild-20261029" : spellEffects ? "Logs/SpellEffectsBuild-20261028" : spellCasts ? "Logs/SpellCastsBuild-20261028" : ReportFolder;
            string output = "Build/" + (empoweredHeavy ? "EmpoweredHeavy" : spellEffects ? "SpellEffects" : spellCasts ? "SpellCasts" : "Gameplay-20261027") + "-" + id + "/JujutsuDuel.exe";
            string reportPath = reportFolder + "/build-" + id + ".json";
            if (Directory.Exists(Path.GetDirectoryName(output))) throw new IOException("Refusing to overwrite an existing build.");
            Directory.CreateDirectory(reportFolder);
            string sceneOrderBefore = JsonUtility.ToJson(new SceneList { paths = ScenePaths() });
            var record = new BuildRecord { output = Path.GetFullPath(output), scene = ScenePath,
                unityVersion = Application.unityVersion, backend = "Mono", development = true };
            try
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development
                });
                record.result = report.summary.result.ToString();
                record.errors = (int)report.summary.totalErrors;
                record.warnings = (int)report.summary.totalWarnings;
                record.bytes = report.summary.totalSize;
                record.seconds = report.summary.totalTime.TotalSeconds;
                var messages = new List<string>();
                foreach (var step in report.steps)
                    foreach (var message in step.messages)
                        if (message.type == LogType.Error || message.type == LogType.Exception)
                            messages.Add(message.content);
                record.errorMessages = messages.ToArray();
            }
            catch (Exception error)
            {
                record.result = "Exception";
                record.failure = error.ToString();
                Debug.LogException(error);
            }
            finally
            {
                record.buildSceneOrderChanged = sceneOrderBefore != JsonUtility.ToJson(new SceneList { paths = ScenePaths() });
                string json = JsonUtility.ToJson(record, true);
                File.WriteAllText(reportPath, json);
                File.WriteAllText(reportFolder + "/latest-build.json", json);
            }
            if (record.result != BuildResult.Succeeded.ToString() || record.buildSceneOrderChanged)
                Debug.LogError("Latest gameplay validation build failed or changed scene order. Inspect " + reportPath);
            else Debug.Log("GAMEPLAY_VALIDATION_BUILD_READY: " + record.output);
        }

        [Serializable] private sealed class SceneList { public string[] paths; }

        private static string[] ScenePaths()
        {
            var scenes = EditorBuildSettings.scenes;
            var result = new string[scenes.Length];
            for (int i = 0; i < scenes.Length; i++) result[i] = scenes[i].enabled + ":" + scenes[i].path;
            return result;
        }
    }
}
#endif
