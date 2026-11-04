#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class GojoV2RetargetSetup
    {
        public const string ScenePath = "Assets/Scenes/GojoV2RetargetSparring.unity";
        public const string Folder = "Assets/Art/Characters/GojoV2";
        public const string ModelPath = Folder + "/Gojo_v2_Idle_Rigged.fbx";

        [MenuItem("Tools/JujutsuDuel/GojoV2/1 Import and build separate retarget trial")]
        public static void Build()
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
                throw new InvalidOperationException("Stop Play and finish compilation first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved; save deliberately first.");
            if (File.Exists(ScenePath))
            {
                EditorSceneManager.OpenScene(ScenePath);
                WriteReport(GameObject.Find("Player").GetComponentInChildren<GojoTwoHitMotion>().gameObject);
                return;
            }

            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string source = Path.Combine(user, "Downloads", "Gojo_v2_Idle_Rigged.fbx");
            string club = Path.Combine(user, @"Desktop\01_학교_입시_오늘끝_묶음\생기부\outputs\동아리\동아리 게임");
            string archive = Path.Combine(club, @"02_Mixamo_다운로드\고죠_v2\Gojo_v2_Idle_Rigged.fbx");
            string albedo = Path.Combine(club, @"c6a29d0b-2b3c-4add-9f98-dd5ca983e89a\texture_diffuse.png");
            if (!File.Exists(source) || !File.Exists(albedo)) throw new FileNotFoundException("Expected the downloaded V2 FBX and its own albedo.");
            Directory.CreateDirectory(Path.GetDirectoryName(archive));
            CopyPreserving(source, archive);
            EnsureFolder(Folder);
            CopyPreserving(source, ModelPath);
            CopyPreserving(albedo, Folder + "/GojoV2_Albedo.png");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            importer.importAnimation = true;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.sourceAvatar = null;
            importer.optimizeGameObjects = false;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.SaveAndReimport();
            importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            var takes = importer.defaultClipAnimations;
            if (takes.Length != 1) throw new InvalidOperationException("Expected one downloaded Idle take.");
            takes[0].name = "GojoV2_Idle";
            takes[0].loopTime = true; takes[0].loopPose = true;
            takes[0].lockRootRotation = false; takes[0].lockRootHeightY = true; takes[0].lockRootPositionXZ = false;
            importer.clipAnimations = takes;
            importer.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isHuman || !avatar.isValid) throw new InvalidOperationException("V2 Humanoid Avatar is not valid; old scenes were not replaced.");

            var textureImporter = (TextureImporter)AssetImporter.GetAtPath(Folder + "/GojoV2_Albedo.png");
            textureImporter.sRGBTexture = true; textureImporter.maxTextureSize = 4096; textureImporter.SaveAndReimport();
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/GojoV2_Lit.mat");
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.name = "GojoV2_Lit";
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/GojoV2_Albedo.png"));
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_Smoothness", 0.25f); material.SetFloat("_Metallic", 0f);
                AssetDatabase.CreateAsset(material, Folder + "/GojoV2_Lit.mat");
            }
            var originalScene = EditorSceneManager.OpenScene(GojoSpellHandsSetup.ScenePath, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(originalScene, ScenePath, true)) throw new IOException("Could not copy the saved trial.");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var player = GameObject.Find("Player");
            var oldMotion = player.GetComponentInChildren<GojoTwoHitMotion>();
            var oldHands = oldMotion.GetComponent<GojoSpellHands>();
            if (oldHands == null || oldMotion.corrections == null) throw new InvalidOperationException("Source trial references are incomplete.");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath), scene);
            model.name = "Gojo V2 Rigged Visual";
            model.transform.SetParent(oldMotion.animator.transform.parent, false);
            var bounds = BoundsOf(model);
            model.transform.localScale *= 1.92f / bounds.size.y;
            bounds = BoundsOf(model);
            Vector3 origin = model.transform.parent != null ? model.transform.parent.position : Vector3.zero;
            model.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) - origin;
            var animator = model.GetComponent<Animator>();
            animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
            var correction = model.AddComponent<GojoPunchReview>();
            EditorUtility.CopySerialized(oldMotion.corrections, correction);
            correction.animator = animator; correction.previewCamera = null; correction.externalPoseOnly = true;
            var motion = model.AddComponent<GojoTwoHitMotion>();
            EditorUtility.CopySerialized(oldMotion, motion);
            motion.animator = animator; motion.corrections = correction;
            motion.idle = GojoAnimationSetup.Clip(ModelPath);
            motion.leftEmpoweredFist = CloneMarker(oldMotion.leftEmpoweredFist, animator, HumanBodyBones.LeftHand);
            motion.rightEmpoweredFist = CloneMarker(oldMotion.rightEmpoweredFist, animator, HumanBodyBones.RightHand);
            var hands = model.AddComponent<GojoSpellHands>();
            EditorUtility.CopySerialized(oldHands, hands);
            hands.animator = animator; hands.motion = motion;
            oldMotion.gameObject.SetActive(false);
            oldMotion.gameObject.name = "Gojo V1 preserved - inactive in V2 trial";
            if (!EditorBuildSettings.scenes.Any(item => item.path == ScenePath))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Concat(new[] { new EditorBuildSettingsScene(ScenePath, true) }).ToArray();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the V2 trial.");
            AssetDatabase.SaveAssets();
            WriteReport(model);
            Selection.activeGameObject = model;
            Debug.Log("GOJO_V2_RETARGET_TRIAL_READY: " + ScenePath);
        }

        private static void WriteReport(GameObject model)
        {
            var motion = model.GetComponent<GojoTwoHitMotion>();
            var avatar = motion.animator.avatar;
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string source = Path.Combine(user, "Downloads", "Gojo_v2_Idle_Rigged.fbx");
            string archive = Path.Combine(user, @"Desktop\01_학교_입시_오늘끝_묶음\생기부\outputs\동아리\동아리 게임\02_Mixamo_다운로드\고죠_v2\Gojo_v2_Idle_Rigged.fbx");
            Vector3 scale = model.transform.localScale, position = model.transform.localPosition;
            Directory.CreateDirectory("Logs/GojoV2Retarget");
            File.WriteAllText("Logs/GojoV2Retarget/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                scene = ScenePath, sourceScene = GojoSpellHandsSetup.ScenePath, source, archive,
                sourceSha256 = Hash(source), importedSha256 = Hash(ModelPath), avatarValid = avatar.isValid, avatarHuman = avatar.isHuman,
                idle = new { motion.idle.name, motion.idle.length, motion.idle.frameRate, motion.idle.humanMotion },
                reused = new[] { motion.walk, motion.combo.jab, motion.combo.straight }.Select(clip => new { clip.name, path = AssetDatabase.GetAssetPath(clip), clip.humanMotion }).ToArray(),
                renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>().Select(r => new { r.name, bones = r.bones.Length, vertices = r.sharedMesh.vertexCount, triangles = TriangleCount(r.sharedMesh) }).ToArray(),
                importedScale = new { x = scale.x, y = scale.y, z = scale.z }, height = BoundsOf(model).size.y,
                localPosition = new { x = position.x, y = position.y, z = position.z },
                oldModelRetainedInactive = true, originalScenesOverwritten = false, gameplayScriptsChanged = false,
                materialNote = "V2 own 4K albedo, baseline URP Lit settings; not final normal/roughness tuning or optimization."
            }, Newtonsoft.Json.Formatting.Indented));
        }

        private static GameObject CloneMarker(GameObject original, Animator animator, HumanBodyBones bone)
        {
            if (original == null) return null;
            var parent = animator.GetBoneTransform(bone);
            if (parent == null) throw new InvalidOperationException("Required V2 hand bone is missing.");
            var copy = UnityEngine.Object.Instantiate(original, parent, false);
            copy.name = original.name; copy.transform.localPosition = Vector3.zero; copy.transform.localRotation = Quaternion.identity;
            Vector3 scale = original.transform.lossyScale, parentScale = parent.lossyScale;
            copy.transform.localScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
            copy.SetActive(false);
            return copy;
        }

        private static void CopyPreserving(string source, string destination)
        {
            if (File.Exists(destination))
            {
                if (Hash(source) != Hash(destination)) throw new IOException("Different existing file preserved: " + destination);
                return;
            }
            File.Copy(source, destination, false);
        }
        private static string Hash(string path)
        {
            using (var hash = SHA256.Create()) using (var stream = File.OpenRead(path))
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
        }
        private static Bounds BoundsOf(GameObject model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("Downloaded FBX has no renderers.");
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }
        private static long TriangleCount(Mesh mesh)
        {
            long result = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) result += (long)mesh.GetIndexCount(i) / 3;
            return result;
        }
        private static void EnsureFolder(string path)
        {
            string current = "Assets";
            foreach (string part in path.Split('/').Skip(1))
            {
                string next = current + "/" + part;
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, part);
                current = next;
            }
        }
    }
}
#endif
