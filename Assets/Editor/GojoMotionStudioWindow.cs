using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace JujutsuDuel.EditorTools
{
    internal sealed class GojoMotionStudioWindow : EditorWindow
    {
        private const int JointCount = (int)HumanBodyBones.LastBone;
        private const float PanelWidth = 310f;
        private static readonly Vector3 FullBodyCenter = Vector3.up * .96f;
        private static readonly string[] Digits = { "엄지", "검지", "중지", "약지", "새끼" };
        private static readonly Color JointColor = new Color(.31f, .84f, 1f);
        private static readonly Color FingerColor = new Color(.72f, .69f, 1f);
        private static readonly Color SelectedColor = new Color(1f, .74f, .26f);

        [Serializable]
        private struct JointPose
        {
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 angles;
        }

        [SerializeField] private JointPose[] workingPose;
        [SerializeField] private int selected = (int)HumanBodyBones.Chest;
        [SerializeField] private float yaw, pitch = 6f, zoom = 1.06f;
        [SerializeField] private Vector3 center = new Vector3(0f, .96f, 0f);
        [SerializeField] private float hipOffset;
        [SerializeField] private AnimationClip savedClip;
        [SerializeField] private bool showFingers = true;

        private PreviewRenderUtility preview;
        private Animator rig;
        private Transform[] joints;
        private Quaternion[] frames;
        private JointPose[] standingPose;
        private string[] jointLabels;
        private int[] jointValues;
        private string previewError;
        private string clipError;
        private bool poseDirty = true;
        private Vector2 controlsScroll;

        [MenuItem("Tools/JujutsuDuel/Gojo/Motion Studio", priority = 18)]
        internal static void Open()
        {
            var window = GetWindow<GojoMotionStudioWindow>();
            window.titleContent = new GUIContent("고죠 모션 편집");
            window.minSize = new Vector2(720f, 430f);
            window.Focus();
        }

        private void OnEnable()
        {
            poseDirty = true;
            Undo.undoRedoPerformed += Refresh;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Refresh;
            preview?.Cleanup();
            preview = null;
            rig = null;
        }

        private void OnGUI()
        {
            if (preview == null && string.IsNullOrEmpty(previewError)) InitializePreview();
            if (preview == null)
            {
                EditorGUILayout.HelpBox(previewError, MessageType.Error);
                return;
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                ViewButton("정면", 0f, 6f);
                ViewButton("측면", 90f, 6f);
                ViewButton("위에서", 0f, 85f);
                if (GUILayout.Button("전신", EditorStyles.toolbarButton))
                {
                    center = FullBodyCenter;
                    zoom = 1.06f;
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("기본 자세", EditorStyles.toolbarButton))
                    ReplacePose((JointPose[])standingPose.Clone());
                if (GUILayout.Button("포즈 클립 저장", EditorStyles.toolbarButton))
                {
                    ApplyPreviewPose();
                    GojoMotionStudio.SavePose(rig);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                float width = Mathf.Max(280f, position.width - PanelWidth - 10f);
                Rect area = GUILayoutUtility.GetRect(width, Mathf.Max(245f, position.height - 22f),
                    GUILayout.Width(width), GUILayout.ExpandHeight(true));
                DrawPreview(area);
                using var side = new EditorGUILayout.ScrollViewScope(controlsScroll, GUILayout.Width(PanelWidth));
                controlsScroll = side.scrollPosition;
                DrawControls();
            }
        }

        private void InitializePreview()
        {
            string folder = GojoMotionStudio.GojoFolder;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "GojoV10.fbx");
            if (asset == null)
            {
                previewError = "고죠 모델을 찾을 수 없어.";
                return;
            }

            preview = new PreviewRenderUtility();
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(.105f, .125f, .155f);
            preview.camera.orthographic = true;
            preview.ambientColor = new Color(.55f, .59f, .67f);
            preview.lights[0].intensity = 1.35f;
            preview.lights[0].transform.rotation = Quaternion.Euler(28f, -35f, 0f);
            preview.lights[1].intensity = .85f;
            preview.lights[1].transform.rotation = Quaternion.Euler(24f, 155f, 0f);

            var actor = new GameObject("Gojo pose preview");
            preview.AddSingleGO(actor);
            var model = Instantiate(asset, actor.transform, false);
            rig = model.GetComponentInChildren<Animator>();
            if (rig == null || !rig.isHuman)
            {
                previewError = "고죠 Humanoid Avatar를 읽을 수 없어.";
                preview.Cleanup();
                preview = null;
                return;
            }
            rig.runtimeAnimatorController = null;
            rig.applyRootMotion = false;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var material = AssetDatabase.LoadAssetAtPath<Material>(folder + "GojoV10_Lit.mat");
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var materials = skin.sharedMaterials;
                if (material != null && materials.Length > 0)
                {
                    materials[0] = material;
                    skin.sharedMaterials = materials;
                }
                skin.updateWhenOffscreen = true;
            }

            joints = new Transform[JointCount];
            frames = new Quaternion[JointCount];
            var labels = new List<string>();
            var values = new List<int>();
            for (int i = 0; i < JointCount; i++)
            {
                joints[i] = rig.GetBoneTransform((HumanBodyBones)i);
                if (joints[i] == null) continue;
                labels.Add(JointName(i));
                values.Add(i);
            }
            jointLabels = labels.ToArray();
            jointValues = values.ToArray();
            if (selected < 0 || selected >= JointCount || joints[selected] == null)
                selected = jointValues[0];

            GojoMotionStudio.ApplyStandingPose(rig);
            standingPose = ReadPose(rig);
            if (workingPose == null || workingPose.Length != JointCount)
                workingPose = ReadPose(GojoMotionStudio.FindRig() ?? rig);
            poseDirty = true;
        }

        private void DrawPreview(Rect area)
        {
            if (poseDirty) ApplyPreviewPose();
            var camera = preview.camera;
            Quaternion orbit = Quaternion.Euler(-pitch, yaw, 0f);
            camera.transform.position = center + orbit * Vector3.forward * 5f;
            camera.transform.LookAt(center);
            camera.aspect = area.width / Mathf.Max(1f, area.height);
            camera.orthographicSize = zoom;

            Event current = Event.current;
            if (area.Contains(current.mousePosition))
            {
                if (current.type == EventType.MouseDown && current.button == 0)
                {
                    int index = PickJoint(area, current.mousePosition);
                    if (index >= 0)
                    {
                        selected = index;
                        current.Use();
                        Repaint();
                    }
                }
                else if (current.type == EventType.MouseDrag && current.button == 0)
                {
                    yaw += current.delta.x * .6f;
                    pitch = Mathf.Clamp(pitch - current.delta.y * .6f, -30f, 85f);
                    current.Use();
                    Repaint();
                }
                else if (current.type == EventType.ScrollWheel)
                {
                    zoom = Mathf.Clamp(zoom * Mathf.Exp(current.delta.y * .065f), .10f, 2.4f);
                    current.Use();
                    Repaint();
                }
            }
            if (current.type != EventType.Repaint) return;

            preview.BeginPreview(area, GUIStyle.none);
            preview.Render(true);
            GUI.DrawTexture(area, preview.EndPreview(), ScaleMode.StretchToFill, false);
            foreach (int index in jointValues)
                if (index != selected && (showFingers || !IsFinger(index))) DrawDot(area, index);
            DrawDot(area, selected);
            var caption = new Rect(area.x + 12f, area.yMax - 27f, area.width - 24f, 18f);
            GUI.Label(caption, "점 클릭으로 선택 · 드래그로 회전 · 휠로 확대", EditorStyles.whiteMiniLabel);
        }

        private int PickJoint(Rect area, Vector2 cursor)
        {
            int result = -1;
            float nearest = float.PositiveInfinity;
            float depth = float.PositiveInfinity;
            foreach (int index in jointValues)
            {
                if (!showFingers && IsFinger(index)) continue;
                if (!ProjectJoint(area, index, out Vector2 point, out float z)) continue;
                float distance = Vector2.SqrMagnitude(cursor - point);
                float radius = IsFinger(index) ? 7f : 10f;
                if (distance > radius * radius || distance > nearest ||
                    (Mathf.Approximately(distance, nearest) && z >= depth)) continue;
                result = index;
                nearest = distance;
                depth = z;
            }
            return result;
        }

        private bool ProjectJoint(Rect area, int index, out Vector2 point, out float depth)
        {
            Vector3 screen = preview.camera.WorldToViewportPoint(joints[index].position);
            point = new Vector2(area.x + screen.x * area.width, area.y + (1f - screen.y) * area.height);
            depth = screen.z;
            return depth > 0f && area.Contains(point);
        }

        private void DrawDot(Rect area, int index)
        {
            if (!ProjectJoint(area, index, out Vector2 point, out _)) return;
            bool active = index == selected;
            float radius = active ? 5f : IsFinger(index) ? 2.6f : 3.5f;
            var dot = new Rect(point.x - radius, point.y - radius, radius * 2f, radius * 2f);
            EditorGUI.DrawRect(new Rect(dot.x - 1f, dot.y - 1f, dot.width + 2f, dot.height + 2f),
                new Color(.07f, .09f, .12f, .87f));
            EditorGUI.DrawRect(dot, active ? SelectedColor : IsFinger(index) ? FingerColor : JointColor);
        }

        private void DrawControls()
        {
            EditorGUILayout.LabelField("관절 조절", EditorStyles.boldLabel);
            selected = EditorGUILayout.IntPopup(selected, jointLabels, jointValues);
            EditorGUILayout.Space(6f);

            Vector3 angles = workingPose[selected].angles;
            float height = hipOffset;
            bool finger = IsFinger(selected);
            float swingLimit = finger ? 110f : 180f;
            float twistLimit = finger ? 60f : 180f;
            using (var change = new EditorGUI.ChangeCheckScope())
            {
                angles.x = EditorGUILayout.Slider("앞뒤 굽힘 (°)", angles.x, -swingLimit, swingLimit);
                angles.y = EditorGUILayout.Slider("좌우 돌림 (°)", angles.y, -twistLimit, twistLimit);
                angles.z = EditorGUILayout.Slider("옆으로 기울임 (°)", angles.z, -swingLimit, swingLimit);
                if (selected == (int)HumanBodyBones.Hips)
                    height = EditorGUILayout.Slider("골반 높이 (cm)", height * 100f, -85f, 40f) / 100f;
                if (change.changed)
                {
                    Undo.RecordObject(this, "Adjust Gojo joint");
                    workingPose[selected].angles = angles;
                    hipOffset = height;
                    Refresh();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("이 관절 초기화"))
                {
                    Undo.RecordObject(this, "Reset Gojo joint");
                    workingPose[selected].angles = Vector3.zero;
                    if (selected == (int)HumanBodyBones.Hips) hipOffset = 0f;
                    Refresh();
                }
                if (GUILayout.Button("선택 확대"))
                {
                    center = joints[selected].position;
                    zoom = IsFinger(selected) ? .17f : .35f;
                }
            }
            showFingers = EditorGUILayout.ToggleLeft("손가락 관절점 표시", showFingers);

            EditorGUILayout.Space(12f);
            using (new EditorGUILayout.HorizontalScope())
            {
                var clip = (AnimationClip)EditorGUILayout.ObjectField(savedClip, typeof(AnimationClip), false);
                if (clip != savedClip)
                {
                    savedClip = clip;
                    clipError = null;
                }
                using (new EditorGUI.DisabledScope(savedClip == null))
                    if (GUILayout.Button("클립 불러오기", GUILayout.Width(95f))) LoadClip();
            }
            if (clipError != null) EditorGUILayout.HelpBox(clipError, MessageType.Warning);

            Animator sceneRig = GojoMotionStudio.FindRig();
            using (new EditorGUI.DisabledScope(sceneRig == null || EditorApplication.isPlayingOrWillChangePlaymode))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("씬 자세 가져오기")) ReplacePose(ReadPose(sceneRig));
                if (GUILayout.Button("씬에 반영")) ApplyToScene(sceneRig);
            }
        }

        private void LoadClip()
        {
            var pose = (JointPose[])standingPose.Clone();
            bool found = false;
            foreach (int index in jointValues)
            {
                string path = AnimationUtility.CalculateTransformPath(joints[index], rig.transform);
                Vector3 position = pose[index].position;
                Quaternion rotation = pose[index].rotation;
                pose[index].position = new Vector3(
                    Read("m_LocalPosition.x", position.x), Read("m_LocalPosition.y", position.y),
                    Read("m_LocalPosition.z", position.z));
                pose[index].rotation = new Quaternion(
                    Read("m_LocalRotation.x", rotation.x), Read("m_LocalRotation.y", rotation.y),
                    Read("m_LocalRotation.z", rotation.z), Read("m_LocalRotation.w", rotation.w)).normalized;

                float Read(string property, float fallback)
                {
                    var binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), property);
                    AnimationCurve curve = AnimationUtility.GetEditorCurve(savedClip, binding);
                    if (curve == null) return fallback;
                    found = true;
                    return curve.Evaluate(0f);
                }
            }

            clipError = found ? null : "고죠 모션 스튜디오에서 저장한 포즈 클립을 선택해 줘.";
            if (found) ReplacePose(pose);
        }

        private void ApplyPreviewPose()
        {
            WriteBase(workingPose);
            Quaternion rigRotation = rig.transform.rotation;
            foreach (int index in jointValues)
                frames[index] = Quaternion.Inverse(joints[index].parent.rotation) * rigRotation;
            foreach (int index in jointValues)
            {
                Quaternion frame = frames[index];
                joints[index].localRotation = frame * Quaternion.Euler(workingPose[index].angles)
                    * Quaternion.Inverse(frame) * workingPose[index].rotation;
            }
            joints[(int)HumanBodyBones.Hips].position += rig.transform.up * hipOffset;
            poseDirty = false;
        }

        private void WriteBase(JointPose[] pose)
        {
            foreach (int index in jointValues)
                joints[index].SetLocalPositionAndRotation(pose[index].position, pose[index].rotation);
        }

        private static JointPose[] ReadPose(Animator source)
        {
            var result = new JointPose[JointCount];
            for (int i = 0; i < result.Length; i++)
                if (source.GetBoneTransform((HumanBodyBones)i) is Transform bone)
                    result[i] = new JointPose { position = bone.localPosition, rotation = bone.localRotation };
            return result;
        }

        private void ReplacePose(JointPose[] pose)
        {
            Undo.RecordObject(this, "Load Gojo pose");
            workingPose = pose;
            hipOffset = 0f;
            Refresh();
        }

        private void ApplyToScene(Animator sceneRig)
        {
            ApplyPreviewPose();
            Undo.RegisterFullObjectHierarchyUndo(sceneRig.gameObject, "Apply Gojo pose");
            foreach (int index in jointValues)
            {
                Transform bone = sceneRig.GetBoneTransform((HumanBodyBones)index);
                if (bone == null) continue;
                bone.SetLocalPositionAndRotation(joints[index].localPosition, joints[index].localRotation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(bone);
            }
            EditorSceneManager.MarkSceneDirty(sceneRig.gameObject.scene);
            SceneView.RepaintAll();
        }

        private void Refresh()
        {
            poseDirty = true;
            Repaint();
        }

        private void ViewButton(string label, float azimuth, float elevation)
        {
            if (!GUILayout.Button(label, EditorStyles.toolbarButton)) return;
            yaw = azimuth;
            pitch = elevation;
            Repaint();
        }

        private static bool IsFinger(int index) => index >= (int)HumanBodyBones.LeftThumbProximal &&
            index <= (int)HumanBodyBones.RightLittleDistal;

        private static string JointName(int index)
        {
            if (IsFinger(index))
            {
                int finger = index - (int)HumanBodyBones.LeftThumbProximal;
                string side = finger < 15 ? "왼손" : "오른손";
                return $"{side} {Digits[(finger % 15) / 3]} {finger % 3 + 1}마디";
            }
            return (HumanBodyBones)index switch
            {
                HumanBodyBones.Hips => "골반", HumanBodyBones.Spine => "허리",
                HumanBodyBones.Chest => "가슴", HumanBodyBones.UpperChest => "윗가슴",
                HumanBodyBones.Neck => "목", HumanBodyBones.Head => "머리",
                HumanBodyBones.LeftShoulder => "왼 쇄골", HumanBodyBones.RightShoulder => "오른 쇄골",
                HumanBodyBones.LeftUpperArm => "왼팔", HumanBodyBones.RightUpperArm => "오른팔",
                HumanBodyBones.LeftLowerArm => "왼 팔꿈치", HumanBodyBones.RightLowerArm => "오른 팔꿈치",
                HumanBodyBones.LeftHand => "왼 손목", HumanBodyBones.RightHand => "오른 손목",
                HumanBodyBones.LeftUpperLeg => "왼 고관절", HumanBodyBones.RightUpperLeg => "오른 고관절",
                HumanBodyBones.LeftLowerLeg => "왼 무릎", HumanBodyBones.RightLowerLeg => "오른 무릎",
                HumanBodyBones.LeftFoot => "왼 발목", HumanBodyBones.RightFoot => "오른 발목",
                HumanBodyBones.LeftToes => "왼 발끝", HumanBodyBones.RightToes => "오른 발끝",
                _ => ObjectNames.NicifyVariableName(((HumanBodyBones)index).ToString())
            };
        }
    }
}
