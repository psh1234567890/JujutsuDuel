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
    public static class AkaImpactPresentationSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply Aka impact presentation trial")]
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
            if (hands == null || hands.aka == null || material == null || material.renderQueue < 3000)
                throw new InvalidOperationException("Existing Aka and transparent feedback material required.");
            if (player.GetComponent<AkaImpactPresentation>() != null)
                throw new InvalidOperationException("Existing impact presentation and tuning preserved; not overwritten.");
            string backup = "Backups/AkaImpactVisual-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            var view = Undo.AddComponent<AkaImpactPresentation>(player);
            Undo.RecordObject(view, "Aka accepted impact presentation");
            view.source = hands.aka;
            view.sharedFeedbackMaterial = material;
            view.showImpacts = true;
            EditorUtility.SetDirty(view);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Aka impact presentation.");
            Directory.CreateDirectory("Logs/AkaImpactVisual-20261028");
            File.WriteAllText("Logs/AkaImpactVisual-20261028/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, view.showImpacts, view.effectSeconds,
                poolCapacity = AkaImpactPresentation.PoolCapacity, rendererBudget = AkaImpactPresentation.PoolCapacity * 2,
                vertexBudget = AkaImpactPresentation.PoolCapacity * (AkaImpactPresentation.RingVertices + AkaImpactPresentation.StreakVertices),
                material = AssetDatabase.GetAssetPath(material), prefabsOrGameplayTuningEdited = false,
                streak = "Measured target displacement after an accepted push; no predicted endpoint."
            }, Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
