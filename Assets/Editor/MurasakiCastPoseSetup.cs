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
    public static class MurasakiCastPoseSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply Murasaki cast presentation trial")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the saved current practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var hands = GameObject.Find("Player")?.GetComponentInChildren<GojoSpellHands>();
            if (hands == null || hands.murasaki == null || !hands.animateAoCast || !hands.animateAkaCast)
                throw new InvalidOperationException("Retain the existing Ao/Aka trial first.");
            string backup = "Backups/MurasakiCastPose-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            bool before = hands.animateMurasakiCast;
            Undo.RecordObject(hands, "Murasaki cast presentation trial");
            hands.animateMurasakiCast = true;
            EditorUtility.SetDirty(hands);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Murasaki trial.");
            Directory.CreateDirectory("Logs/MurasakiCastPose-20261028");
            File.WriteAllText("Logs/MurasakiCastPose-20261028/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, before, hands.animateMurasakiCast, hands.animateAoCast, hands.animateAkaCast,
                hands.murasakiFuseSeconds, hands.murasakiReleaseSeconds, hands.murasakiRecoverSeconds,
                originalModelsOrClipsEdited = false, fusionOrLaunchDelayed = false
            }, Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
