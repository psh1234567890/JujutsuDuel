#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class SukunaCombatMotionSetup
    {
        public const string Evidence = "Logs/SukunaCombatMotion";
        private const string Folder = "Assets/Art/Characters/SukunaCombatMotions";
        private const string JabController = Folder + "/Sukuna_Jab.controller";
        private static readonly string[] Sources = {
            "Walking.fbx", "Punching (3).fbx", "Punching (4).fbx", "Cross Punch (1).fbx",
            "Hook Punch (1).fbx", "Hit To Body.fbx", "Head Hit.fbx", "Big Hit To Head.fbx"
        };
        private static readonly string[] Names = {
            "Sukuna_Walk", "Sukuna_LeftJab", "Sukuna_RightStraight", "Sukuna_HeavyRight",
            "Sukuna_HeavyHook", "Sukuna_BodyHit", "Sukuna_HeadHit", "Sukuna_BigHeadHit"
        };

        [MenuItem("Tools/JujutsuDuel/Sukuna/Connect combat motions")]
        public static void Connect()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
                || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Finish Play, compilation and unsaved scene edits before connecting motions.");

            Directory.CreateDirectory(Evidence);
            var paths = new[] { LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene };
            foreach (string path in paths)
            {
                string backup = Path.Combine(Evidence, "before-" + Path.GetFileName(path));
                if (!File.Exists(backup)) File.Copy(path, backup);
            }
            var clips = ImportClips();
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(JabController)
                ?? AnimatorController.CreateAnimatorControllerAtPath(JabController);
            var machine = controller.layers[0].stateMachine;
            var jab = machine.states.FirstOrDefault(s => s.state.name == "Jab").state ?? machine.AddState("Jab");
            jab.motion = clips[1];
            machine.defaultState = jab;
            EditorUtility.SetDirty(jab);
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BlackFlashKoreanSetup.FontPath);
            if (!font.TryAddCharacters("Ctrl + 클릭강화 오른손 훅 (주력 20)", out string missing))
                throw new InvalidOperationException("Missing control-label glyphs: " + missing);
            EditorUtility.SetDirty(font);
            foreach (var atlas in font.atlasTextures) if (atlas != null) EditorUtility.SetDirty(atlas);
            AssetDatabase.SaveAssetIfDirty(font);

            foreach (string path in paths)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var nav = UnityEngine.Object.FindAnyObjectByType<LocalDuelNavigation>();
                if (path == LocalDuelMenu.SukunaScene) ConfigurePlayer(nav, clips, controller);
                else ConfigureOpponent(nav, clips);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save " + path);
            }
            File.WriteAllText(Evidence + "/imports.json", Newtonsoft.Json.JsonConvert.SerializeObject(
                clips.Select(c => new { c.name, path = AssetDatabase.GetAssetPath(c), c.length, c.frameRate, c.humanMotion, c.isLooping }),
                Newtonsoft.Json.Formatting.Indented));
        }

        private static AnimationClip[] ImportClips()
        {
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            var inventory = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Logs/SukunaMovesIntake-20261030/inventory.json"));
            var files = inventory["files"].ToDictionary(f => (string)f["file"], f => (string)f["sha256"]);
            Directory.CreateDirectory(Folder);
            var clips = new AnimationClip[Sources.Length];
            for (int i = 0; i < Sources.Length; i++)
            {
                string source = Path.Combine(downloads, Sources[i]);
                string path = Folder + "/" + Names[i] + ".fbx";
                if (!File.Exists(path))
                {
                    if (!string.Equals(Hash(source), files[Sources[i]], StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Download differs from the inspected original: " + Sources[i]);
                    File.Copy(source, path);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                }
                if (!string.Equals(Hash(path), files[Sources[i]], StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Imported FBX differs from the inspected original: " + path);

                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.importAnimation = true;
                    importer.animationCompression = ModelImporterAnimationCompression.Off;
                    importer.materialImportMode = ModelImporterMaterialImportMode.None;
                    importer.SaveAndReimport();
                }
                importer = (ModelImporter)AssetImporter.GetAtPath(path);
                var take = importer.defaultClipAnimations.Single();
                take.name = Names[i];
                take.loopTime = take.loopPose = i == 0;
                take.lockRootRotation = take.lockRootHeightY = take.lockRootPositionXZ = true;
                importer.clipAnimations = new[] { take };
                importer.SaveAndReimport();
                var clip = GojoAnimationSetup.Clip(path);
                if (clip == null || !clip.humanMotion || clip.length <= 0f)
                    throw new InvalidOperationException("Missing valid Humanoid clip: " + path);
                clips[i] = clip;
            }
            return clips;
        }

        private static string Hash(string path)
        {
            using var stream = File.OpenRead(path);
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
        }

        private static void ConfigurePlayer(LocalDuelNavigation nav, AnimationClip[] clips, AnimatorController controller)
        {
            var combo = nav.player.GetComponent<GojoTwoHitCombo>();
            var motion = nav.player.GetComponentInChildren<GojoTwoHitMotion>();
            combo.jab = clips[1];
            combo.straight = clips[2];
            combo.empoweredPunch = clips[3];
            combo.empoweredHook = clips[4];
            combo.hookContact = 33f / 65f;
            motion.walk = clips[0];
            motion.jabController = controller;
            SetReactions(motion.gameObject, clips);
            var labels = nav.controls.PausePanel.GetComponentsInChildren<TMP_Text>(true);
            labels.Single(t => t.name == "Key 6").text = "Ctrl + 클릭";
            labels.Single(t => t.name == "Action 6").text = "강화 오른손 훅 (주력 20)";
        }

        private static void ConfigureOpponent(LocalDuelNavigation nav, AnimationClip[] clips)
        {
            var motion = nav.opponent.GetComponentInChildren<GojoMotionPresenter>();
            var serialized = new SerializedObject(motion);
            serialized.FindProperty("walkClip").objectReferenceValue = clips[0];
            serialized.FindProperty("punchClip").objectReferenceValue = clips[1];
            serialized.FindProperty("punchWindow").vector3Value =
                new Vector3(0f, clips[1].length * 0.4833333f, clips[1].length);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SetReactions(motion.gameObject, clips);
        }

        private static void SetReactions(GameObject model, AnimationClip[] clips)
        {
            var motion = model.GetComponent<SukunaHitMotion>() ?? model.AddComponent<SukunaHitMotion>();
            motion.bodyHit = clips[5];
            motion.headHit = clips[6];
            motion.bigHeadHit = clips[7];
        }
    }
}
#endif
