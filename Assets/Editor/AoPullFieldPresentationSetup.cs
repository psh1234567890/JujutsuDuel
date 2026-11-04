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
    public static class AoPullFieldPresentationSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply Ao pull field presentation trial")]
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
            if (hands == null || hands.ao == null || material == null || material.renderQueue < 3000)
                throw new InvalidOperationException("Existing Ao and transparent feedback material required.");
            if (player.GetComponent<AoPullFieldPresentation>() != null)
                throw new InvalidOperationException("Existing field presentation and tuning preserved; not overwritten.");
            string backup = "Backups/AoPullFieldVisual-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            var view = Undo.AddComponent<AoPullFieldPresentation>(player);
            Undo.RecordObject(view, "Ao maximum pull reach presentation");
            view.source = hands.ao;
            view.sharedFeedbackMaterial = material;
            view.showField = true;
            EditorUtility.SetDirty(view);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save field presentation.");
            Directory.CreateDirectory("Logs/AoPullFieldVisual-20261028");
            File.WriteAllText("Logs/AoPullFieldVisual-20261028/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, view.showField, view.floorY,
                material = AssetDatabase.GetAssetPath(material), rendererBudget = 4,
                vertexBudget = AoPullFieldPresentation.BoundaryVertices + AoPullFieldPresentation.FlowCount * AoPullFieldPresentation.FlowVertices,
                prefabsOrGameplayTuningEdited = false, interpretation = "Maximum horizontal reach, subject to target eligibility and walls. Not fusion contact range."
            }, Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
