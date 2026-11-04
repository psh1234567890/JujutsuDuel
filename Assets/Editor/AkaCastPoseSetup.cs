#if UNITY_EDITOR
using System;
using System.IO;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class AkaCastPoseSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Tune Aka face clearance")]
        public static void Tune()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the current saved practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var hands = GameObject.Find("Player")?.GetComponentInChildren<GojoSpellHands>();
            if (hands == null || !hands.animateAkaCast) throw new InvalidOperationException("Apply the existing Aka trial first.");
            string backup = "Backups/AkaCastPose-Tune-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            object before = new { hold = Position(hands.akaHoldOffset), release = Position(hands.akaReleaseOffset) };
            Undo.RecordObject(hands, "Aka face clearance tuning");
            hands.akaHoldOffset = new Vector3(0.36f, 0.10f, 0.36f);
            hands.akaReleaseOffset = new Vector3(0.28f, 0.08f, 0.48f);
            EditorUtility.SetDirty(hands);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save tuned Aka pose.");
            Directory.CreateDirectory("Logs/AkaCastPose-20261028");
            File.WriteAllText("Logs/AkaCastPose-20261028/tuning.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, before, after = new { hold = Position(hands.akaHoldOffset), release = Position(hands.akaReleaseOffset) },
                gameplayTimingOrCostsChanged = false }, Newtonsoft.Json.Formatting.Indented));
        }

        private static object Position(Vector3 value) => new { x = value.x, y = value.y, z = value.z };

        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply Aka cast presentation trial")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the current saved practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var hands = GameObject.Find("Player")?.GetComponentInChildren<GojoSpellHands>();
            if (hands == null || hands.aka == null || hands.motion == null)
                throw new InvalidOperationException("Existing hand presentation and Aka required.");
            string backup = "Backups/AkaCastPose-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            bool before = hands.animateAkaCast;
            Undo.RecordObject(hands, "Aka cast presentation trial");
            hands.animateAkaCast = true;
            EditorUtility.SetDirty(hands);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Aka presentation.");
            Directory.CreateDirectory("Logs/AkaCastPose-20261028");
            File.WriteAllText("Logs/AkaCastPose-20261028/setup.json",
                Newtonsoft.Json.JsonConvert.SerializeObject(new { scene = scene.path, backup, before,
                    hands.animateAoCast, hands.animateAkaCast, hands.akaCreateSeconds, hands.akaReleaseSeconds,
                    hands.akaRecoverSeconds, originalModelsOrClipsEdited = false, gameplayTimingOrCostsChanged = false },
                    Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
