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
    // Opt-in test staging only. A normal press of Play retains normal opponent AI.
    [InitializeOnLoad]
    public static class GameplayEditorVerification
    {
        private const string Key = "JujutsuDuel.StageSafeVerification";

        static GameplayEditorVerification()
        {
            EditorApplication.playModeStateChanged += OnState;
        }

        [MenuItem("Tools/JujutsuDuel/Validation/Start safe verification Play")]
        public static void Start()
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
                throw new InvalidOperationException("Stop Play and finish compiling first.");
            if (SceneManager.GetActiveScene().path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Open the saved current gameplay scene first.");
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        private static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                SessionState.SetBool(Key, false);
                var opponent = UnityEngine.Object.FindFirstObjectByType<PracticeOpponent>();
                if (opponent != null) opponent.enabled = false;
                Debug.Log("SAFE_VERIFICATION_PLAY_READY: AI paused before test setup; normal Play unchanged.");
            }
            else if (state == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Key, false);
        }

        [MenuItem("Tools/JujutsuDuel/Validation/Preserve current scene memory copy")]
        public static void PreserveSceneMemory()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish compiling first.");
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(scene.path))
                throw new InvalidOperationException("An existing saved scene is required.");
            string source = scene.path;
            bool wasDirty = scene.isDirty;
            string backup = "Backups/SceneMemory-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            string copy = backup + "/Scene-memory.unity";
            if (!EditorSceneManager.SaveScene(scene, copy, true)) throw new IOException("Could not preserve scene memory.");
            if (scene.path != source) throw new InvalidOperationException("Original scene path unexpectedly changed.");
            Directory.CreateDirectory("Logs/GameplayLoop2-20261027");
            File.WriteAllText("Logs/GameplayLoop2-20261027/scene-memory-snapshot.json",
                Newtonsoft.Json.JsonConvert.SerializeObject(new { source, copy, wasDirty, afterDirty = scene.isDirty,
                    originalSceneSaved = false, originalSceneReopened = false }, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("SCENE_MEMORY_PRESERVED: " + copy + "; original scene not saved or reopened.");
        }
    }
}
#endif
