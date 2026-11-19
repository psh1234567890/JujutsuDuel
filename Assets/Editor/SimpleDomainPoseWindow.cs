using System;
using System.IO;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace JujutsuDuel.EditorTools
{
    internal sealed class SimpleDomainPoseWindow : EditorWindow
    {
        private const string GojoFolder = "Assets/Art/Characters/GojoV10/";
        private const string SavePath = GojoFolder + "Resources/" + SimpleDomainPoseSettings.ResourceName + ".json";
        private static readonly string[] Joints =
        {
            "몸 전체", "허리·상체", "머리", "왼팔", "왼 팔꿈치", "오른팔", "오른 팔꿈치",
            "왼 고관절", "왼 무릎", "왼 발목", "오른 고관절", "오른 무릎", "오른 발목"
        };

        [SerializeField] private SimpleDomainPoseSettings settings;
        [SerializeField] private int joint;
        [SerializeField] private float yaw, pitch = 10f, zoom = 1f;

        private PreviewRenderUtility preview;
        private PlayableGraph graph;
        private Transform model;
        private SimpleDomainPose pose;
        private Transform[] bones;
        private Vector3[] positions;
        private Quaternion[] rotations;
        private bool poseChanged = true;
        private Vector2 scroll, jsonScroll;
        private bool showJson;
        private string json, message, previewError;
        private MessageType messageType = MessageType.Info;

        [MenuItem("Tools/JujutsuDuel/Gojo/Simple Domain Pose Editor", priority = 20)]
        internal static void Open()
        {
            var window = GetWindow<SimpleDomainPoseWindow>();
            window.titleContent = new GUIContent("간이영역 포즈 편집");
            window.minSize = new Vector2(680, 425);
        }

        private void OnEnable()
        {
            settings ??= SimpleDomainPoseSettings.LoadSaved();
            poseChanged = true;
        }

        private void OnDisable()
        {
            if (graph.IsValid()) graph.Destroy();
            preview?.Cleanup();
            preview = null;
            pose = null;
        }

        private void OnGUI()
        {
            if (preview == null && previewError == null)
                InitializePreview();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                ViewButton("정면", 0f, 6f);
                ViewButton("측면", 90f, 6f);
                ViewButton("위에서", 0f, 85f);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("처음 값", EditorStyles.toolbarButton)) SetPose(new SimpleDomainPoseSettings());
                if (GUILayout.Button("저장값 불러오기", EditorStyles.toolbarButton)) SetPose(SimpleDomainPoseSettings.LoadSaved());
                if (GUILayout.Button("H 포즈로 저장", EditorStyles.toolbarButton)) Save();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                float previewWidth = Mathf.Max(280f, position.width - 326f);
                Rect viewport = GUILayoutUtility.GetRect(previewWidth, Mathf.Max(250f, position.height - 22f),
                    GUILayout.Width(previewWidth), GUILayout.ExpandHeight(true));
                if (preview != null) DrawPreview(viewport);
                else EditorGUI.HelpBox(viewport, previewError, MessageType.Error);

                using (var area = new EditorGUILayout.ScrollViewScope(scroll, GUILayout.MinWidth(300f)))
                {
                    scroll = area.scrollPosition;
                    DrawControls();
                }
            }
        }

        private void InitializePreview()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(GojoFolder + "GojoV10.fbx");
            var clip = Array.Find(AssetDatabase.LoadAllAssetsAtPath(GojoFolder + "Motions/GojoV10_MixamoIdle.fbx"),
                item => item is AnimationClip animation && animation.name == "GojoV10_MixamoIdle") as AnimationClip;
            if (asset == null || clip == null)
            {
                previewError = "고죠 모델 또는 기본 대기 모션을 찾을 수 없어.";
                return;
            }

            preview = new PreviewRenderUtility();
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(.108f, .127f, .156f);
            preview.camera.orthographic = true;
            preview.ambientColor = new Color(.55f, .59f, .67f);
            preview.lights[0].intensity = 1.35f;
            preview.lights[0].transform.rotation = Quaternion.Euler(28f, -35f, 0f);
            preview.lights[1].intensity = .85f;
            preview.lights[1].transform.rotation = Quaternion.Euler(24f, 155f, 0f);

            var actor = new GameObject("Simple Domain preview");
            preview.AddSingleGO(actor);
            model = Instantiate(asset, actor.transform, false).transform;
            var animator = model.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                previewError = "고죠 Humanoid Avatar를 읽을 수 없어.";
                OnDisable();
                return;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(GojoFolder + "GojoV10_Lit.mat");
            if (material != null)
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var materials = skin.sharedMaterials;
                    if (materials.Length == 0) continue;
                    materials[0] = material;
                    skin.sharedMaterials = materials;
                    skin.updateWhenOffscreen = true;
                }

            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Simple Domain preview idle");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var playback = AnimationClipPlayable.Create(graph, clip);
            playback.SetApplyFootIK(false);
            playback.SetApplyPlayableIK(false);
            AnimationPlayableOutput.Create(graph, "Pose preview", animator).SetSourcePlayable(playback);
            graph.Play();
            graph.Evaluate(0);
            SimpleDomainPose.ApplyPreviewIdle(animator, clip);

            bones = model.GetComponentsInChildren<Transform>(true);
            positions = new Vector3[bones.Length];
            rotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                positions[i] = bones[i].localPosition;
                rotations[i] = bones[i].localRotation;
            }

            pose = new SimpleDomainPose(actor.transform, animator, settings);
            poseChanged = true;
        }

        private void UpdatePreviewPose()
        {
            for (int i = 0; i < bones.Length; i++)
                bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
            pose.Apply(1f);
            poseChanged = false;
        }

        private void DrawPreview(Rect area)
        {
            Event current = Event.current;
            if (area.Contains(current.mousePosition))
            {
                if (current.type == EventType.MouseDrag && current.button == 0)
                {
                    yaw += current.delta.x * .6f;
                    pitch = Mathf.Clamp(pitch - current.delta.y * .6f, -30f, 85f);
                    current.Use();
                    Repaint();
                }
                else if (current.type == EventType.ScrollWheel)
                {
                    zoom = Mathf.Clamp(zoom * Mathf.Exp(current.delta.y * .06f), .52f, 1.65f);
                    current.Use();
                    Repaint();
                }
            }
            if (current.type != EventType.Repaint) return;

            if (poseChanged) UpdatePreviewPose();
            Vector3 center = new Vector3(0f, .86f, .12f);
            Quaternion orbit = Quaternion.Euler(-pitch, yaw, 0f);
            preview.camera.transform.position = center + orbit * Vector3.forward * 5f;
            preview.camera.transform.LookAt(center);
            preview.camera.orthographicSize = 1.04f * zoom;
            preview.BeginPreview(area, GUIStyle.none);
            preview.Render(true);
            GUI.DrawTexture(area, preview.EndPreview(), ScaleMode.StretchToFill, false);

            var note = new Rect(area.x + 12f, area.yMax - 27f, area.width - 24f, 18f);
            GUI.Label(note, "드래그로 회전 · 휠로 확대/축소", EditorStyles.whiteMiniLabel);
        }

        private void DrawControls()
        {
            EditorGUILayout.LabelField("관절 조절", EditorStyles.boldLabel);
            joint = EditorGUILayout.Popup(joint, Joints);
            using var change = new EditorGUI.ChangeCheckScope();
            switch (joint)
            {
                case 0: Angle("몸 방향", ref settings.root.yaw, -180, 180); break;
                case 1:
                    Angle("앞으로 숙임", ref settings.spine.lean, -30, 80);
                    Angle("옆으로 기울임", ref settings.spine.side, -40, 40);
                    Angle("비틀기", ref settings.spine.twist, -70, 70);
                    break;
                case 2:
                    Angle("숙임 / 젖힘", ref settings.head.pitch, -50, 60);
                    Angle("옆으로 기울임", ref settings.head.side, -40, 40);
                    Angle("좌우 돌림", ref settings.head.yaw, -80, 80);
                    break;
                case 3: DrawLimb(ref settings.armL, false); break;
                case 4: Angle("굽힘", ref settings.elbowL.bend, 0, 150); break;
                case 5: DrawLimb(ref settings.armR, false); break;
                case 6: Angle("굽힘", ref settings.elbowR.bend, 0, 150); break;
                case 7: DrawLimb(ref settings.hipL, true); break;
                case 8: Angle("굽힘", ref settings.kneeL.bend, 0, 150); break;
                case 9: DrawAnkle(ref settings.ankleL); break;
                case 10: DrawLimb(ref settings.hipR, true); break;
                case 11: Angle("굽힘", ref settings.kneeR.bend, 0, 150); break;
                case 12: DrawAnkle(ref settings.ankleR); break;
            }

            EditorGUILayout.Space(6f);
            settings.levelFeet = EditorGUILayout.ToggleLeft("발 방향을 다리 회전과 분리", settings.levelFeet);
            settings.claspHands = EditorGUILayout.ToggleLeft("양손 맞잡기", settings.claspHands);
            Distance("골반 높이 보정 (cm)", ref settings.hipsHeightOffset, -20f, 20f);
            using (new EditorGUI.DisabledScope(!settings.claspHands))
            {
                Distance("손 높이 보정 (cm)", ref settings.handHeightOffset, -15f, 15f);
                Distance("손 앞뒤 보정 (cm)", ref settings.handForwardOffset, -15f, 15f);
                Distance("손목 간격 (cm)", ref settings.wristGap, 8f, 30f);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("왼쪽 → 오른쪽")) { settings.CopySide(true); poseChanged = true; }
                if (GUILayout.Button("오른쪽 → 왼쪽")) { settings.CopySide(false); poseChanged = true; }
            }
            if (change.changed || poseChanged)
            {
                poseChanged = true;
                Repaint();
            }

            EditorGUILayout.Space(6f);
            DrawJson();
            if (!string.IsNullOrEmpty(message))
                EditorGUILayout.HelpBox(message, messageType);
        }

        private void DrawJson()
        {
            showJson = EditorGUILayout.Foldout(showJson, "JSON 붙여넣기 / 복사", true);
            if (!showJson) return;
            using (var area = new EditorGUILayout.ScrollViewScope(jsonScroll, GUILayout.Height(94f)))
            {
                jsonScroll = area.scrollPosition;
                json = EditorGUILayout.TextArea(json ?? string.Empty, GUILayout.ExpandHeight(true));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("JSON 적용"))
                {
                    if (SimpleDomainPoseSettings.TryRead(json, out var imported))
                    {
                        SetPose(imported);
                        Status("JSON 자세를 불러왔어.");
                    }
                    else Status("관절 값이 담긴 JSON인지 확인해 줘.", MessageType.Warning);
                }

                if (GUILayout.Button("현재 값 복사"))
                {
                    json = JsonUtility.ToJson(settings, true);
                    EditorGUIUtility.systemCopyBuffer = json;
                    Status("현재 관절 값을 복사했어.");
                }
            }
        }

        private void SetPose(SimpleDomainPoseSettings value)
        {
            settings = value;
            if (preview != null)
            {
                for (int i = 0; i < bones.Length; i++)
                    bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
                pose = new SimpleDomainPose(model.parent, model.GetComponentInChildren<Animator>(), settings);
            }
            poseChanged = true;
            Repaint();
        }

        private void Save()
        {
            try
            {
                string path = Path.GetFullPath(SavePath);
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(settings, true));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                AssetDatabase.ImportAsset(SavePath, ImportAssetOptions.ForceSynchronousImport);
                Status("저장했어. 새 경기 또는 다음 빌드에서 H를 누르면 적용돼.");
            }
            catch (IOException error) { Status(error.Message, MessageType.Error); }
            catch (UnauthorizedAccessException error) { Status(error.Message, MessageType.Error); }
        }

        private void Status(string text, MessageType type = MessageType.Info)
        {
            message = text;
            messageType = type;
        }

        private void ViewButton(string label, float newYaw, float newPitch)
        {
            if (!GUILayout.Button(label, EditorStyles.toolbarButton)) return;
            yaw = newYaw;
            pitch = newPitch;
            Repaint();
        }

        private static void Angle(string label, ref float value, float min, float max) =>
            value = EditorGUILayout.Slider(label + " (°)", value, min, max);

        private static void Distance(string label, ref float value, float min, float max) =>
            value = EditorGUILayout.Slider(label, value * 100f, min, max) / 100f;

        private static void DrawLimb(ref SimpleDomainPoseSettings.LimbAngles angles, bool hip)
        {
            Angle("앞으로 들기", ref angles.flex, hip ? -40 : -60, hip ? 140 : 180);
            Angle("옆으로 벌리기", ref angles.abd, hip ? -40 : -60, hip ? 90 : 170);
            Angle("비틀기", ref angles.twist, hip ? -70 : -100, hip ? 70 : 100);
        }

        private static void DrawAnkle(ref SimpleDomainPoseSettings.AnkleAngles angles)
        {
            Angle("발끝 올리기", ref angles.pitch, -40, 50);
            Angle("발끝 바깥 돌림", ref angles.yaw, -70, 70);
        }
    }
}
