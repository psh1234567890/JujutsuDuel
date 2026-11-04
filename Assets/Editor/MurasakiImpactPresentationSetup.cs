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
    public static class MurasakiImpactPresentationSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply Murasaki impact presentation trial")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the saved current practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var player = GameObject.Find("Player");
            var hands = player != null ? player.GetComponentInChildren<GojoSpellHands>() : null;
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/SpellTrailFeedback.mat");
            if (hands == null || hands.murasaki == null || material == null || material.renderQueue < 3000)
                throw new InvalidOperationException("Existing Murasaki and transparent feedback material required.");
            if (player.GetComponent<MurasakiImpactPresentation>() != null)
                throw new InvalidOperationException("Existing presentation and user tuning preserved.");
            string backup = "Backups/MurasakiImpactVisual-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup); File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            var view = Undo.AddComponent<MurasakiImpactPresentation>(player);
            Undo.RecordObject(view, "Murasaki actual flight resolution presentation");
            view.source = hands.murasaki; view.sharedFeedbackMaterial = material; view.showImpacts = true;
            EditorUtility.SetDirty(view); EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save current scene.");
            Directory.CreateDirectory("Logs/MurasakiImpactVisual-20261028");
            File.WriteAllText("Logs/MurasakiImpactVisual-20261028/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, view.showImpacts, view.hitSeconds, view.dissolveSeconds,
                poolCapacity = MurasakiImpactPresentation.PoolCapacity, rendererBudget = MurasakiImpactPresentation.PoolCapacity * 3,
                vertexBudget = MurasakiImpactPresentation.PoolCapacity * (2 * MurasakiImpactPresentation.RingVertices + MurasakiImpactPresentation.CoreVertices),
                material = AssetDatabase.GetAssetPath(material), prefabsOrGameplayTuningEdited = false,
                scope = "Hand-fused projectile only. Real damage: bright crossed expansion. Collision/range without damage: small collapse. Cancellation: none."
            }, Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
