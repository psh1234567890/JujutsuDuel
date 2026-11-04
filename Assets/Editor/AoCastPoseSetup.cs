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
    public static class AoCastPoseSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply Ao cast presentation trial")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the current saved practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var player = GameObject.Find("Player");
            var hands = player != null ? player.GetComponentInChildren<GojoSpellHands>() : null;
            if (hands == null || hands.ao == null || hands.motion == null)
                throw new InvalidOperationException("Existing hand presentation and Ao required.");
            string backup = "Backups/AoCastPose-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            bool before = hands.animateAoCast;
            Undo.RecordObject(hands, "Ao cast presentation trial");
            hands.animateAoCast = true;
            EditorUtility.SetDirty(hands);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Ao presentation.");
            Directory.CreateDirectory("Logs/AoCastPose-20261028");
            File.WriteAllText("Logs/AoCastPose-20261028/setup.json",
                Newtonsoft.Json.JsonConvert.SerializeObject(new { scene = scene.path, backup, before,
                    hands.animateAoCast, hands.aoCreateSeconds, hands.aoReleaseSeconds, hands.aoRecoverSeconds,
                    originalModelsOrClipsEdited = false, gameplayTimingOrCostsChanged = false },
                    Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
