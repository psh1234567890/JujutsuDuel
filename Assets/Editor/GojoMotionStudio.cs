using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    [InitializeOnLoad]
    internal static class GojoMotionStudio
    {
        private const string ScenePath = "Assets/Scenes/GojoMotionStudio.unity";
        internal const string GojoFolder = "Assets/Art/Characters/GojoV10/";
        private const string RigName = "Gojo Motion Rig";
        private static readonly Color JointColor = new Color(.31f, .84f, 1f);
        private static readonly Color FingerColor = new Color(.72f, .69f, 1f);
        private static readonly Color SelectedColor = new Color(1f, .72f, .28f);

        static GojoMotionStudio() => SceneView.duringSceneGui += DrawStudio;

        [MenuItem("Tools/JujutsuDuel/Gojo/Motion Studio (Scene View)", priority = 19)]
        private static void OpenSceneView()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath);
            }
            if (FindRig() is not Animator rig) return;
            Selection.activeObject = null;
            var view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            view.orthographic = true;
            view.drawGizmos = false;
            view.LookAtDirect(rig.transform.position + Vector3.up * .98f, Quaternion.Euler(5f, 180f, 0f), 1.30f);
            view.Focus();
        }

        // Run from a separate editor project when creating the studio asset.
        public static void CreateScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                throw new InvalidOperationException("The motion studio scene already exists.");

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(GojoFolder + "GojoV10.fbx");
            var material = AssetDatabase.LoadAssetAtPath<Material>(GojoFolder + "GojoV10_Lit.mat");
            if (model == null || material == null)
                throw new InvalidOperationException("The Gojo model or material is missing.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stage = new GameObject(RigName);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            instance.transform.SetParent(stage.transform, false);
            var animator = instance.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
                throw new InvalidOperationException("The Gojo rig must be a Humanoid Avatar.");
            animator.applyRootMotion = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var materials = skin.sharedMaterials;
                if (materials.Length == 0) continue;
                materials[0] = material;
                skin.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
            }
            ApplyStandingPose(animator);

            var camera = new GameObject("Studio Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.position = new Vector3(0f, 1.25f, 4f);
            camera.transform.LookAt(Vector3.up * .96f);
            camera.orthographic = true;
            camera.orthographicSize = 1.19f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.10f, .125f, .16f);

            MakeLight("Key Light", new Vector3(27f, -155f, 0f), 1.45f);
            MakeLight("Fill Light", new Vector3(22f, 35f, 0f), .62f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.48f, .51f, .57f);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save the motion studio scene.");
        }

        private static void DrawStudio(SceneView view)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || FindRig() is not Animator rig) return;

            // Keep covered joints selectable in a front or side view.
            CompareFunction previousDepth = Handles.zTest;
            Handles.zTest = CompareFunction.Always;
            Transform selected = Selection.activeTransform;
            string selectedName = null;
            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            {
                var joint = (HumanBodyBones)i;
                Transform bone = rig.GetBoneTransform(joint);
                if (bone == null) continue;
                bool finger = joint is >= HumanBodyBones.LeftThumbProximal and <= HumanBodyBones.RightLittleDistal;
                float size = HandleUtility.GetHandleSize(bone.position) * (finger ? .028f : .05f);
                if (selected == bone)
                {
                    selectedName = ObjectNames.NicifyVariableName(joint.ToString());
                    if (Event.current.type == EventType.Repaint)
                        using (new Handles.DrawingScope(SelectedColor))
                            Handles.DotHandleCap(0, bone.position, Quaternion.identity, size * 1.2f, EventType.Repaint);
                    continue;
                }
                using (new Handles.DrawingScope(finger ? FingerColor : JointColor))
                {
                    if (!Handles.Button(bone.position, Quaternion.identity, size, size * 1.2f, Handles.DotHandleCap))
                        continue;
                    Selection.activeTransform = bone;
                    Tools.current = Tool.Rotate;
                    Tools.pivotRotation = PivotRotation.Local;
                    view.Repaint();
                }
            }
            Handles.zTest = previousDepth;

            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(54f, 28f, 246f, 121f), EditorStyles.helpBox);
            GUILayout.Label("고죠 모션 제작", EditorStyles.boldLabel);
            GUILayout.Label(selectedName ?? "관절점을 눌러 회전할 관절 선택", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("기본 자세")) ResetStandingPose(rig);
                if (GUILayout.Button("포즈 클립 저장")) SavePose(rig);
            }
            if (GUILayout.Button("슬라이더 편집 창 열기")) GojoMotionStudioWindow.Open();
            if (GUILayout.Button("애니메이션 창 열기"))
            {
                Selection.activeGameObject = rig.gameObject;
                EditorApplication.ExecuteMenuItem("Window/Animation/Animation");
            }
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        internal static Animator FindRig()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) return null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == RigName && root.GetComponentInChildren<Animator>() is Animator rig && rig.isHuman)
                    return rig;
            return null;
        }

        private static void ResetStandingPose(Animator rig)
        {
            Undo.RegisterFullObjectHierarchyUndo(rig.gameObject, "Reset Gojo standing pose");
            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            {
                var joint = rig.GetBoneTransform((HumanBodyBones)i);
                if (joint == null || PrefabUtility.GetCorrespondingObjectFromSource(joint) is not Transform original)
                    continue;
                joint.SetLocalPositionAndRotation(original.localPosition, original.localRotation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(joint);
            }
            ApplyStandingPose(rig);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
        }

        internal static void ApplyStandingPose(Animator rig)
        {
            RelaxArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            RelaxArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);

            void RelaxArm(HumanBodyBones shoulder, HumanBodyBones elbow, HumanBodyBones wrist)
            {
                Transform upper = rig.GetBoneTransform(shoulder);
                Transform lower = rig.GetBoneTransform(elbow);
                Transform hand = rig.GetBoneTransform(wrist);
                Transform reference = rig.transform;
                Transform hips = rig.GetBoneTransform(HumanBodyBones.Hips);
                float side = Mathf.Sign(Vector3.Dot(upper.position - hips.position, reference.right));
                Orient(upper, lower, new Vector3(side * .19f, -1f, -.02f));
                Orient(lower, hand, new Vector3(side * .045f, -1f, .07f));

                void Orient(Transform bone, Transform child, Vector3 direction)
                {
                    bone.rotation = Quaternion.FromToRotation(child.position - bone.position,
                        reference.TransformDirection(direction)) * bone.rotation;
                    if (PrefabUtility.IsPartOfPrefabInstance(bone))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(bone);
                }
            }
        }

        private static void MakeLight(string name, Vector3 rotation, float intensity)
        {
            var light = new GameObject(name, typeof(Light)).GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.transform.rotation = Quaternion.Euler(rotation);
        }

        internal static void SavePose(Animator rig)
        {
            string path = EditorUtility.SaveFilePanelInProject("고죠 포즈 클립 저장", "GojoPose", "anim",
                "현재 자세를 Unity 애니메이션 클립으로 저장합니다.");
            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) != null) return;
            var clip = CapturePose(rig);
            AssetDatabase.CreateAsset(clip, path);
            AssetDatabase.SaveAssetIfDirty(clip);
            EditorGUIUtility.PingObject(clip);
        }

        private static AnimationClip CapturePose(Animator rig)
        {
            const float framesPerSecond = 30f;
            var clip = new AnimationClip { frameRate = framesPerSecond };
            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            {
                var bone = rig.GetBoneTransform((HumanBodyBones)i);
                if (bone == null) continue;
                string path = AnimationUtility.CalculateTransformPath(bone, rig.transform);
                Vector3 p = bone.localPosition;
                Quaternion q = bone.localRotation;
                Write("m_LocalPosition.x", p.x);
                Write("m_LocalPosition.y", p.y);
                Write("m_LocalPosition.z", p.z);
                Write("m_LocalRotation.x", q.x);
                Write("m_LocalRotation.y", q.y);
                Write("m_LocalRotation.z", q.z);
                Write("m_LocalRotation.w", q.w);

                void Write(string property, float value) => AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(path, typeof(Transform), property),
                    AnimationCurve.Constant(0f, 1f / framesPerSecond, value));
            }
            clip.EnsureQuaternionContinuity();
            return clip;
        }
    }
}
