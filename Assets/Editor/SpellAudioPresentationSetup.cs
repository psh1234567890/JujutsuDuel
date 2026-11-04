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
    public static class SpellAudioPresentationSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply spell audio trial")]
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
            if (hands == null || hands.ao == null || hands.aka == null || hands.murasaki == null
                || hands.ao.transform != player.transform || hands.aka.transform != player.transform
                || hands.murasaki.transform != player.transform)
                throw new InvalidOperationException("Existing player spell sources required.");
            if (player.GetComponent<SpellAudioPresentation>() != null)
                throw new InvalidOperationException("Existing audio tuning preserved, not overwritten.");
            string backup = "Backups/SpellAudio-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            var audio = Undo.AddComponent<SpellAudioPresentation>(player);
            Undo.RecordObject(audio, "Accepted spell action sound trial");
            audio.ao = hands.ao; audio.aka = hands.aka; audio.murasaki = hands.murasaki;
            audio.soundEnabled = true; audio.volume = 0.18f;
            EditorUtility.SetDirty(audio);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save spell audio trial.");
            Directory.CreateDirectory("Logs/SpellAudio-20261028");
            File.WriteAllText("Logs/SpellAudio-20261028/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, audio.soundEnabled, audio.volume,
                voices = SpellAudioPresentation.VoiceCapacity, clips = 9,
                note = "Temporary locally synthesized cues; no paid API, downloads, combat tuning or source changes."
            }, Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
