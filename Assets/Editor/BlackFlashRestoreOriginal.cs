#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class BlackFlashRestoreOriginal
    {
        [MenuItem("Tools/JujutsuDuel/Black Flash/6 Restore original timing")]
        public static void Restore()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish compiling first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene preserved.");
            foreach (string path in new[] { LocalDuelMenu.SelectionScene, LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (path == LocalDuelMenu.SelectionScene)
                {
                    var menu = UnityEngine.Object.FindAnyObjectByType<LocalDuelMenu>();
                    Text(menu.transform, "Controls", DuelAirSetup.SelectionControls);
                }
                else
                {
                    var source = GameObject.Find("Player").GetComponent<BlackFlashPunch>();
                    var settings = new SerializedObject(source);
                    settings.FindProperty("timingWindow").floatValue = 0.07f;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    var feedback = UnityEngine.Object.FindAnyObjectByType<BlackFlashHud>();
                    var prompt = feedback.transform.Find("Focus Timing Prompt");
                    if (prompt != null) UnityEngine.Object.DestroyImmediate(prompt.gameObject);
                    Text(feedback.GetComponent<LocalDuelNavigation>().controls.PausePanel.transform,
                        "Held Warning", "흑섬: 펀치 적중 직전 오른쪽 클릭으로 주력 집중 (주력 10)");
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not restore original Black Flash scene.");
            }
            EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
            Debug.Log("BLACK_FLASH_ORIGINAL_RESTORED: 0.07 second timing, no centre cue, Korean UI retained.");
        }

        private static void Text(Transform root, string name, string value)
        {
            var label = root.GetComponentsInChildren<TMP_Text>(true).First(t => t.name == name);
            label.text = value;
        }
    }
}
#endif
