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
    public static class CombatSfxSetup
    {
        [MenuItem("Tools/JujutsuDuel/Gameplay/Apply received combat SFX trial")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != "Assets/Scenes/GojoSpellHandsSparring.unity")
                throw new InvalidOperationException("Current practice scene in stopped, ready Editor required.");
            string backup = "Backups/CombatSfxScene-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Directory.CreateDirectory(backup);
            string copy = backup + "/Scene-memory.unity";
            if (!EditorSceneManager.SaveScene(scene, copy, true)) throw new IOException("Could not preserve scene memory.");
            string saved = File.ReadAllText(scene.path).Replace("\r\n", "\n");
            string memory = File.ReadAllText(copy).Replace("\r\n", "\n");
            if (!saved.Contains("  basicImpactClip:"))
                memory = memory.Replace("  basicImpactClip: {fileID: 0}\n", "")
                    .Replace("  empoweredImpactClip: {fileID: 0}\n", "")
                    .Replace("  importedImpactGain: 1\n", "");
            if (saved != memory) throw new InvalidOperationException("Unsaved scene edits preserved: " + copy);
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i) != scene && SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Other dirty scene preserved.");
            var player = GameObject.Find("Player");
            var motor = player != null ? player.GetComponent<PlayerMotor>() : null;
            var life = player != null ? player.GetComponent<CombatantDefeat>() : null;
            var feedback = UnityEngine.Object.FindAnyObjectByType<GojoImpactFeedback>();
            const string folder = "Assets/Audio/Combat/Trial20261030/";
            var basic = AssetDatabase.LoadAssetAtPath<AudioClip>(folder + "BasicImpact_Trial.wav");
            var heavy = AssetDatabase.LoadAssetAtPath<AudioClip>(folder + "EmpoweredImpact_Trial.wav");
            var dash = AssetDatabase.LoadAssetAtPath<AudioClip>(folder + "DashAccepted_Trial.wav");
            if (player == null || motor == null || life == null || feedback == null || feedback.attacker != player.transform
                || feedback.impactSource == null || basic == null || heavy == null || dash == null)
                throw new InvalidOperationException("Existing player/feedback and three trial clips required.");
            if (feedback.basicImpactClip != null || feedback.empoweredImpactClip != null
                || player.GetComponent<DashAudioPresentation>() != null)
                throw new InvalidOperationException("Existing audio assignment preserved; do not apply twice.");
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            Undo.RecordObject(feedback, "Received basic and empowered impact SFX");
            feedback.basicImpactClip = basic; feedback.empoweredImpactClip = heavy; feedback.importedImpactGain = 1f;
            var voiceObject = new GameObject("Accepted dash SFX");
            Undo.RegisterCreatedObjectUndo(voiceObject, "Accepted dash SFX source");
            voiceObject.transform.SetParent(player.transform, false);
            var voice = Undo.AddComponent<AudioSource>(voiceObject);
            voice.playOnAwake = false; voice.loop = false; voice.spatialBlend = 0f;
            voice.pitch = 1f; voice.volume = 0.6f; voice.ignoreListenerPause = false; voice.clip = dash;
            var presentation = Undo.AddComponent<DashAudioPresentation>(player);
            presentation.motor = motor; presentation.life = life; presentation.source = voice; presentation.clip = dash;
            EditorUtility.SetDirty(feedback); EditorUtility.SetDirty(presentation); EditorUtility.SetDirty(voice);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save trial SFX references.");
            Directory.CreateDirectory("Logs/CombatSfx-20261030");
            File.WriteAllText("Logs/CombatSfx-20261030/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                scene = scene.path, backup, basic = AssetDatabase.GetAssetPath(basic),
                heavy = AssetDatabase.GetAssetPath(heavy), dash = AssetDatabase.GetAssetPath(dash),
                basicSeconds = basic.length, heavySeconds = heavy.length, dashSeconds = dash.length,
                mixerCreated = false, combatTimingChanged = false, originalAudioChanged = false,
                note = "Waveform-based trial cuts; physical listening approval still required."
            }, Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
