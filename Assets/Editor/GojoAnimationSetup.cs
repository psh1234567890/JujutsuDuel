#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class GojoAnimationSetup
    {
        public const string Folder = "Assets/Art/Characters/Gojo";
        public const string ModelPath = Folder + "/Gojo_Idle_Rigged.fbx";
        public const string ReviewPath = "Assets/Scenes/GojoMotionReview.unity";
        public const string SparringPath = "Assets/Scenes/GojoSparringPreview.unity";
        private const string ReviewRunning = "JujutsuDuel.GojoReviewRunning";
        private static double deadline;

        [MenuItem("Tools/JujutsuDuel/Gojo/1 Import and build motion review")]
        public static void ImportAndBuildReview()
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
            {
                throw new InvalidOperationException("Stop Play and finish compilation first.");
            }
            foreach (var sceneIndex in Enumerable.Range(0, SceneManager.sceneCount))
            {
                if (SceneManager.GetSceneAt(sceneIndex).isDirty)
                {
                    throw new InvalidOperationException("An open scene has unsaved changes; nothing was discarded.");
                }
            }
            EnsureFolder(Folder);
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            string original = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                @"Desktop\01_학교_입시_오늘끝_묶음\생기부\outputs\동아리\동아리 게임\2950bd2f-f9fb-45da-b3d8-c123c66f7cb2");
            CopyIfMissing(Path.Combine(downloads, "Gojo_Idle_Rigged.fbx"), ModelPath);
            CopyIfMissing(Path.Combine(downloads, "Gojo_Walk.fbx"), Folder + "/Gojo_Walk.fbx");
            CopyIfMissing(Path.Combine(downloads, "Gojo_Punch.fbx"), Folder + "/Gojo_Punch.fbx");
            CopyIfMissing(Path.Combine(original, "texture_diffuse.png"), Folder + "/Gojo_Albedo.png");
            CopyIfMissing(Path.Combine(original, "shaded.png"), Folder + "/Gojo_Shaded.png");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ImportMotion(ModelPath, null, "Idle", true);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isHuman || !avatar.isValid)
            {
                throw new InvalidOperationException("The Gojo Humanoid Avatar is invalid.");
            }
            ImportMotion(Folder + "/Gojo_Walk.fbx", avatar, "Walk", true);
            ImportMotion(Folder + "/Gojo_Punch.fbx", avatar, "PunchCombo", false);
            var idle = Clip(ModelPath);
            var walk = Clip(Folder + "/Gojo_Walk.fbx");
            var punch = Clip(Folder + "/Gojo_Punch.fbx");
            if (new[] { idle, walk, punch }.Any(item => !item.humanMotion))
            {
                throw new InvalidOperationException("Every motion must import as a Humanoid clip.");
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Gojo_Lit.mat");
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.name = "Gojo_Lit";
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Gojo_Albedo.png"));
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_Smoothness", 0.25f);
                material.SetFloat("_Metallic", 0f);
                AssetDatabase.CreateAsset(material, Folder + "/Gojo_Lit.mat");
            }
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "/Gojo_Review.controller");
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/Gojo_Review.controller");
                foreach (var pair in new[] { ("Idle", idle), ("Walk", walk), ("PunchCombo", punch) })
                {
                    var state = controller.layers[0].stateMachine.AddState(pair.Item1);
                    state.motion = pair.Item2;
                    if (pair.Item1 == "Idle")
                    {
                        controller.layers[0].stateMachine.defaultState = state;
                    }
                }
            }
            AssetDatabase.SaveAssets();
            Scene scene;
            if (File.Exists(ReviewPath))
            {
                scene = EditorSceneManager.OpenScene(ReviewPath, OpenSceneMode.Single);
            }
            else
            {
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var character = CreateCharacter(scene, null);
                var animator = character.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                var bounds = BoundsOf(character);
                var cameraObject = new GameObject("Gojo Review Camera");
                var camera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.83f, 0.87f, 0.92f);
                camera.orthographic = true;
                camera.orthographicSize = 1.18f;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 100f;
                camera.transform.position = bounds.center + new Vector3(2.5f, 0.3f, 3.5f);
                camera.transform.LookAt(bounds.center);
                AddLight(new Vector3(40, 160, 0), 1.25f);
                AddLight(new Vector3(25, 20, 0), 0.45f);
                RenderSettings.ambientLight = new Color(0.65f, 0.68f, 0.72f);
                var review = cameraObject.AddComponent<JujutsuDuel.Prototype.GojoClipReview>();
                review.animator = animator;
                review.previewCamera = camera;
                review.idle = idle;
                review.walk = walk;
                review.punch = punch;
                if (!EditorSceneManager.SaveScene(scene, ReviewPath))
                {
                    throw new IOException("Could not save the new motion review scene.");
                }
                Selection.activeGameObject = character;
                SceneView.lastActiveSceneView?.Frame(bounds, true);
            }
            var info = new
            {
                model = ModelPath, avatarValid = avatar.isValid, avatarHuman = avatar.isHuman,
                clips = new[] { idle, walk, punch }.Select(item => new { item.name, item.length, item.frameRate, item.isLooping, item.humanMotion }).ToArray(),
                scene = scene.path, rootMotion = false, material = "URP Lit, source albedo; final normal/roughness tuning deferred"
            };
            Directory.CreateDirectory("Logs/GojoAnimation");
            File.WriteAllText("Logs/GojoAnimation/import.json", Newtonsoft.Json.JsonConvert.SerializeObject(info, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("GOJO_MOTION_IMPORT_READY: " + scene.path);
        }

        [MenuItem("Tools/JujutsuDuel/Gojo/2 Run bounded motion review")]
        public static void RunReview()
        {
            if (Application.isPlaying || SceneManager.GetActiveScene().path != ReviewPath)
            {
                throw new InvalidOperationException("Open the saved GojoMotionReview scene outside Play first.");
            }
            if (File.Exists("Logs/GojoAnimation/clip-review.json"))
            {
                string backup = "Logs/GojoAnimation/clip-review-" + DateTime.Now.ToString("HHmmssfff") + ".json";
                File.Move("Logs/GojoAnimation/clip-review.json", backup);
            }
            SessionState.SetBool(ReviewRunning, true);
            deadline = EditorApplication.timeSinceStartup + 90;
            EditorApplication.update -= ObserveReview;
            EditorApplication.update += ObserveReview;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void ResumeMonitor()
        {
            if (SessionState.GetBool(ReviewRunning, false))
            {
                deadline = EditorApplication.timeSinceStartup + 90;
                EditorApplication.update += ObserveReview;
            }
        }

        private static void ObserveReview()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            if (!EditorApplication.isPlaying)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorApplication.timeSinceStartup > deadline)
                {
                    SessionState.SetBool(ReviewRunning, false);
                    EditorApplication.update -= ObserveReview;
                }
                return;
            }
            if (File.Exists("Logs/GojoAnimation/clip-review.json") || EditorApplication.timeSinceStartup > deadline)
            {
                SessionState.SetBool(ReviewRunning, false);
                EditorApplication.update -= ObserveReview;
                EditorApplication.ExitPlaymode();
            }
        }

        [MenuItem("Tools/JujutsuDuel/Gojo/3 Build Gojo sparring test")]
        public static void BuildSparringTest()
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
            {
                throw new InvalidOperationException("Finish compilation and stop Play first.");
            }
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                if (SceneManager.GetSceneAt(index).isDirty)
                {
                    throw new InvalidOperationException("An open scene is dirty; it was preserved.");
                }
            }
            if (File.Exists(SparringPath))
            {
                EditorSceneManager.OpenScene(SparringPath, OpenSceneMode.Single);
                PolishSparringVisuals();
                return;
            }
            var sourceScene = EditorSceneManager.OpenScene("Assets/Scenes/Sparring.unity", OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(sourceScene, SparringPath, true))
            {
                throw new IOException("Could not create a separate Gojo sparring scene.");
            }
            var scene = EditorSceneManager.OpenScene(SparringPath, OpenSceneMode.Single);
            var player = GameObject.Find("Player");
            var oldVisual = player.transform.Find("Visual");
            if (oldVisual == null)
            {
                throw new InvalidOperationException("The preserved player visual could not be found.");
            }
            foreach (var renderer in oldVisual.GetComponentsInChildren<Renderer>())
            {
                renderer.enabled = false;
            }
            var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
            var punchSettings = new SerializedObject(punch);
            var fist = punchSettings.FindProperty("fist").objectReferenceValue as Transform;
            if (fist != null)
            {
                foreach (var renderer in fist.GetComponentsInChildren<Renderer>())
                {
                    renderer.enabled = false;
                }
            }
            var presentation = new GameObject("Gojo Presentation");
            presentation.transform.SetParent(player.transform, false);
            var character = CreateCharacter(scene, presentation.transform);
            var animator = character.GetComponent<Animator>();
            animator.runtimeAnimatorController = null;
            var motion = character.AddComponent<JujutsuDuel.Prototype.GojoMotionPresenter>();
            var properties = new SerializedObject(motion);
            void Reference(string name, UnityEngine.Object value)
            {
                properties.FindProperty(name).objectReferenceValue = value;
            }
            Reference("animator", animator);
            Reference("actor", player.transform);
            Reference("motor", player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>());
            Reference("punch", punch);
            Reference("health", player.GetComponent<JujutsuDuel.Prototype.Health>());
            Reference("life", player.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>());
            Reference("idleClip", Clip(ModelPath));
            Reference("walkClip", Clip(Folder + "/Gojo_Walk.fbx"));
            Reference("punchClip", Clip(Folder + "/Gojo_Punch.fbx"));
            properties.ApplyModifiedPropertiesWithoutUndo();
            var reaction = new SerializedObject(player.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>());
            reaction.FindProperty("visual").objectReferenceValue = presentation.transform;
            reaction.FindProperty("bodyRenderer").objectReferenceValue = character.GetComponentInChildren<SkinnedMeshRenderer>();
            reaction.ApplyModifiedPropertiesWithoutUndo();
            var input = new SerializedObject(player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>());
            input.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Gojo;
            input.ApplyModifiedPropertiesWithoutUndo();
            var camera = UnityEngine.Object.FindFirstObjectByType<JujutsuDuel.Prototype.PrototypeCamera>();
            if (camera != null)
            {
                var cameraSettings = new SerializedObject(camera);
                cameraSettings.FindProperty("offset").vector3Value = new Vector3(0f, 4.2f, -6.2f);
                cameraSettings.FindProperty("lookHeight").floatValue = 0.95f;
                cameraSettings.ApplyModifiedPropertiesWithoutUndo();
            }
            var buildScenes = EditorBuildSettings.scenes.ToList();
            if (!buildScenes.Any(item => item.path == SparringPath))
            {
                buildScenes.Add(new EditorBuildSettingsScene(SparringPath, true));
                EditorBuildSettings.scenes = buildScenes.ToArray();
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new IOException("Could not save the Gojo test scene.");
            }
            AssetDatabase.SaveAssets();
            PolishSparringVisuals();
            Selection.activeGameObject = character;
            SceneView.lastActiveSceneView?.Frame(BoundsOf(character), true);
            Debug.Log("GOJO_SPARRING_PREVIEW_READY: " + SparringPath);
        }

        [MenuItem("Tools/JujutsuDuel/Gojo/4 Clean placeholders and bind empowered fist")]
        public static void PolishSparringVisuals()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || scene.path != SparringPath)
            {
                throw new InvalidOperationException("Open GojoSparringPreview outside Play first.");
            }
            var player = GameObject.Find("Player");
            var presenter = player.GetComponentInChildren<JujutsuDuel.Prototype.GojoMotionPresenter>();
            if (presenter == null)
            {
                throw new InvalidOperationException("The Gojo presenter is missing.");
            }
            string[] placeholders = { "Facing Marker", "Left Fist", "Right Fist", "Ao Hand Anchor", "Aka Hand Anchor" };
            foreach (var item in player.GetComponentsInChildren<Transform>(true))
            {
                if (placeholders.Contains(item.name))
                {
                    var renderer = item.GetComponent<Renderer>();
                    if (renderer != null)
                    {
                        renderer.enabled = false;
                    }
                }
            }
            var hand = presenter.GetComponentsInChildren<Transform>().FirstOrDefault(item => item.name.EndsWith(":RightHand", StringComparison.Ordinal) || item.name == "RightHand");
            if (hand == null)
            {
                throw new InvalidOperationException("The rigged right hand could not be found.");
            }
            var marker = hand.Find("Empowered Fist Visual");
            if (marker == null)
            {
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = "Empowered Fist Visual";
                UnityEngine.Object.DestroyImmediate(sphere.GetComponent<Collider>());
                sphere.transform.SetParent(hand, false);
                sphere.transform.localPosition = Vector3.zero;
                Vector3 scale = hand.lossyScale;
                sphere.transform.localScale = new Vector3(0.15f / Mathf.Abs(scale.x), 0.15f / Mathf.Abs(scale.y), 0.15f / Mathf.Abs(scale.z));
                var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Gojo_EmpoweredFist.mat");
                if (material == null)
                {
                    material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Gojo_EmpoweredFist" };
                    material.SetColor("_BaseColor", new Color(1f, 0.65f, 0.08f));
                    AssetDatabase.CreateAsset(material, Folder + "/Gojo_EmpoweredFist.mat");
                }
                var renderer = sphere.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                marker = sphere.transform;
            }
            marker.gameObject.SetActive(false);
            var properties = new SerializedObject(presenter);
            properties.FindProperty("empoweredFistVisual").objectReferenceValue = marker.gameObject;
            properties.ApplyModifiedPropertiesWithoutUndo();
            var followCamera = UnityEngine.Object.FindFirstObjectByType<JujutsuDuel.Prototype.PrototypeCamera>();
            if (followCamera != null)
            {
                var cameraSettings = new SerializedObject(followCamera);
                Vector3 offset = cameraSettings.FindProperty("offset").vector3Value;
                float lookHeight = cameraSettings.FindProperty("lookHeight").floatValue;
                followCamera.transform.position = player.transform.position + offset;
                followCamera.transform.LookAt(player.transform.position + Vector3.up * lookHeight);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("GOJO_SPARRING_VISUALS_CLEANED");
        }

        public static GameObject CreateCharacter(Scene scene, Transform parent)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                throw new InvalidOperationException("Import the downloaded Gojo model first.");
            }
            var character = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            character.name = "Gojo Rigged Visual";
            character.transform.SetParent(parent, false);
            var bounds = BoundsOf(character);
            character.transform.localScale *= 1.92f / bounds.size.y;
            bounds = BoundsOf(character);
            var offset = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            character.transform.position -= offset - (parent != null ? parent.position : Vector3.zero);
            var animator = character.GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Gojo_Lit.mat");
            foreach (var renderer in character.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return character;
        }

        public static AnimationClip Clip(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().First(item => !item.name.StartsWith("__preview__", StringComparison.Ordinal));
        }

        private static void ImportMotion(string path, Avatar source, string name, bool loop)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.importAnimation = true;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = source == null ? ModelImporterAvatarSetup.CreateFromThisModel : ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = source;
            importer.optimizeGameObjects = false;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.SaveAndReimport();
            importer = (ModelImporter)AssetImporter.GetAtPath(path);
            var clips = importer.defaultClipAnimations;
            if (clips.Length != 1)
            {
                throw new InvalidOperationException("Expected one take in " + path);
            }
            clips[0].name = name;
            clips[0].loopTime = loop;
            clips[0].loopPose = loop;
            clips[0].lockRootRotation = false;
            clips[0].lockRootHeightY = true;
            clips[0].lockRootPositionXZ = false;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        private static void CopyIfMissing(string source, string destination)
        {
            if (File.Exists(destination))
            {
                return;
            }
            if (!File.Exists(source))
            {
                throw new FileNotFoundException("The local source asset is missing", source);
            }
            File.Copy(source, destination, false);
        }

        private static void EnsureFolder(string path)
        {
            string current = "Assets";
            foreach (string part in path.Split('/').Skip(1))
            {
                string next = current + "/" + part;
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, part);
                }
                current = next;
            }
        }

        private static Bounds BoundsOf(GameObject character)
        {
            var renderers = character.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }

        private static void AddLight(Vector3 rotation, float intensity)
        {
            var light = new GameObject("Gojo Review Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.transform.rotation = Quaternion.Euler(rotation);
        }
    }
}
#endif
