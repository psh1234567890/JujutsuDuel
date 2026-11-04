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
    public static class DuelCameraSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Preserve camera test state and configure")]
        public static void PreserveTestStateAndConfigure()
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
                throw new InvalidOperationException("Stop Play and compilation first.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Unexpected scene; no changes made.");
            if (scene.isDirty)
            {
                // Earlier runtime SerializedObject QA dirtied this scene. Preserve
                // all in-memory work before reopening, even if another edit exists.
                const string folder = "Backups/Gameplay-20261027-start";
                Directory.CreateDirectory(folder);
                string copy = folder + "/CameraTest-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".unity";
                if (!EditorSceneManager.SaveScene(scene, copy, true))
                    throw new IOException("Snapshot failed; in-memory scene left untouched.");
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
                Debug.Log("CAMERA_TEST_STATE_PRESERVED: " + copy);
            }
            Configure();
        }

        [MenuItem("Tools/JujutsuDuel/Gameplay/Configure closer duel camera")]
        public static void Configure()
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
                throw new InvalidOperationException("Stop Play and compilation before configuring.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity" || scene.isDirty)
                throw new InvalidOperationException("Expected clean saved spell-hand trial; other scenes are preserved.");
            var camera = Camera.main.GetComponent<PrototypeCamera>();
            Undo.RecordObject(camera, "Configure duel framing");
            var settings = new SerializedObject(camera);
            settings.FindProperty("duelFraming").boolValue = true;
            settings.FindProperty("secondaryTarget").objectReferenceValue = GameObject.Find("PracticeOpponent").transform;
            settings.FindProperty("secondaryWeight").floatValue = 0.3f;
            settings.FindProperty("maximumFramingOffset").floatValue = 2.2f;
            settings.FindProperty("allowZoom").boolValue = true;
            settings.FindProperty("minimumDistance").floatValue = 6f;
            settings.FindProperty("maximumDistance").floatValue = 12f;
            settings.FindProperty("zoomStep").floatValue = 0.8f;
            // Keep the accepted viewing angle; framing and optional zoom add control.
            settings.FindProperty("offset").vector3Value = new Vector3(0f, 4.2f, -6.2f);
            settings.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Scene save failed.");
            Debug.Log("DUEL_CAMERA_CONFIGURED: " + scene.path);
        }
    }
}
#endif
