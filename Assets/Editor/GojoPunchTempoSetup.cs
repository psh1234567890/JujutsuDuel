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
    public static class GojoPunchTempoSetup
    {
        private const string ScenePath = "Assets/Scenes/GojoSpellHandsSparring.unity";

        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply faster punch tempo")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != ScenePath) throw new InvalidOperationException("Open the saved current practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved; tempo not changed.");
            var player = GameObject.Find("Player");
            var combo = player != null ? player.GetComponent<GojoTwoHitCombo>() : null;
            if (combo == null || combo.jab == null || combo.straight == null)
                throw new InvalidOperationException("Expected existing full-source punch clips.");
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string backup = "Backups/PunchTempo-" + id;
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            var before = Profile(combo);
            Undo.RecordObject(combo, "Faster punch tempo");
            combo.playbackSpeed = 1.6f;
            combo.straightSpeedMultiplier = 0.9f;
            combo.jabRecoveryMultiplier = 1.6f;
            combo.straightRecoveryMultiplier = 1.25f;
            EditorUtility.SetDirty(combo);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save punch tempo.");
            Directory.CreateDirectory("Logs/PunchTempo-20261027");
            File.WriteAllText("Logs/PunchTempo-20261027/setup.json",
                Newtonsoft.Json.JsonConvert.SerializeObject(new { scene = scene.path, backup, before,
                    after = Profile(combo), originalClipsEdited = false, damageAndCostsChanged = false },
                    Newtonsoft.Json.Formatting.Indented));
            Debug.Log("PUNCH_TEMPO_READY: " + scene.path + "; backup=" + backup);
        }

        private static object Profile(GojoTwoHitCombo combo)
        {
            float jabContact = combo.jab.length * combo.jabContact;
            float straightContact = combo.straight.length * combo.straightContact;
            float straightSpeed = combo.playbackSpeed * combo.straightSpeedMultiplier;
            return new { combo.playbackSpeed, combo.straightSpeedMultiplier, combo.jabRecoveryMultiplier,
                combo.straightRecoveryMultiplier, combo.jabContact, combo.straightContact, combo.followupGrace,
                jabLength = combo.jab.length, straightLength = combo.straight.length,
                jabFrameRate = combo.jab.frameRate, straightFrameRate = combo.straight.frameRate,
                jabWindup = jabContact / combo.playbackSpeed,
                jabRecovery = (combo.jab.length - jabContact) / (combo.playbackSpeed * combo.jabRecoveryMultiplier),
                straightWindup = straightContact / straightSpeed,
                straightRecovery = (combo.straight.length - straightContact) / (straightSpeed * combo.straightRecoveryMultiplier) };
        }
    }
}
#endif
