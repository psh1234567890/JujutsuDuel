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
    public static class MovementTransitionSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply moving punch transitions")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the saved current practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var player = GameObject.Find("Player");
            var motion = player != null ? player.GetComponentInChildren<GojoTwoHitMotion>() : null;
            if (motion == null || motion.motor == null || motion.combo == null)
                throw new InvalidOperationException("Existing motion/motor/combination required.");
            string backup = "Backups/MovementTransitions-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup); File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            bool before = motion.keepMovingLegs;
            Undo.RecordObject(motion, "Moving punch transitions");
            motion.keepMovingLegs = true;
            motion.movingLegBlendSeconds = 0.1f;
            motion.maxDashWalkRate = 2f;
            EditorUtility.SetDirty(motion); EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save movement transitions.");
            Directory.CreateDirectory("Logs/MovementTransitions-20261027");
            File.WriteAllText("Logs/MovementTransitions-20261027/setup.json",
                Newtonsoft.Json.JsonConvert.SerializeObject(new { scene = scene.path, backup, before,
                    motion.keepMovingLegs, motion.movingLegBlendSeconds, motion.maxDashWalkRate,
                    originalModelsOrClipsEdited = false, motorTuningChanged = false,
                    damageOrEnergyRulesChanged = false }, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("MOVING_PUNCH_TRANSITIONS_READY: " + scene.path);
        }
    }
}
#endif
