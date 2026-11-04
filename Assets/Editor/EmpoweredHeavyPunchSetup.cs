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
    public static class EmpoweredHeavyPunchSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply original heavy right empowered punch")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the current practice scene in Edit mode.");
            string backup = "Backups/EmpoweredHeavyPunch-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            // Preserve memory too; a dirty flag with identical serialized contents is safe.
            string memoryCopy = backup + "/Scene-memory.unity";
            if (!EditorSceneManager.SaveScene(scene, memoryCopy, true)) throw new IOException("Could not preserve current memory.");
            string saved = File.ReadAllText(scene.path).Replace("\r\n", "\n");
            string memory = File.ReadAllText(memoryCopy).Replace("\r\n", "\n");
            // Script reload adds exactly these new default fields to serialization.
            // Ignore only that known migration when comparing; do not ignore any tuning edits.
            if (!saved.Contains("  empoweredPunch:"))
                memory = memory.Replace("  empoweredPunch: {fileID: 0}\n", "")
                    .Replace("  empoweredPlaybackSpeed: 1\n", "")
                    .Replace("  empoweredRecoveryMultiplier: 1\n", "")
                    .Replace("  empoweredContact: 0.55\n", "");
            if (saved != memory)
                throw new InvalidOperationException("Unsaved scene content differs; preserved and not overwritten: " + memoryCopy);
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i) != scene && SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Other dirty scene preserved.");
            var player = GameObject.Find("Player");
            var combo = player != null ? player.GetComponent<GojoTwoHitCombo>() : null;
            var clip = GojoAnimationSetup.Clip("Assets/Art/Characters/Gojo/Punches/01_HeavyRightPunch.fbx");
            if (combo == null || combo.empoweredPunch != null || clip == null || !clip.humanMotion
                || clip.isLooping || Mathf.Abs(clip.length - 2f) > 0.001f)
                throw new InvalidOperationException("Expected original full two-second clip and no previous heavy assignment.");
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            Undo.RecordObject(combo, "Original heavy right empowered punch");
            combo.empoweredPunch = clip;
            combo.empoweredPlaybackSpeed = 1f;
            combo.empoweredRecoveryMultiplier = 1f;
            combo.empoweredContact = 0.55f; // Source frame33/60: measured near-full extension, before maximum frame34.
            EditorUtility.SetDirty(combo);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save heavy-punch assignment.");
            Directory.CreateDirectory("Logs/EmpoweredHeavyPunch-20261028");
            File.WriteAllText("Logs/EmpoweredHeavyPunch-20261028/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, clip = AssetDatabase.GetAssetPath(clip), clip.length, clip.frameRate,
                combo.empoweredPlaybackSpeed, combo.empoweredRecoveryMultiplier, combo.empoweredContact,
                preparation = clip.length * combo.empoweredContact / combo.empoweredPlaybackSpeed,
                recovery = clip.length * (1f - combo.empoweredContact) / (combo.empoweredPlaybackSpeed * combo.empoweredRecoveryMultiplier),
                basicChainChanged = false, damageCostRangeChanged = false, sourceClipsEdited = false,
                note = "Current scene only; original full heavy-right punch, right fist marker and whole-body orientation. No Black Flash."
            }, Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
