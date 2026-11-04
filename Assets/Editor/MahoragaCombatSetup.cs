#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JujutsuDuel.Diagnostics;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    public static class MahoragaCombatSetup
    {
        public const string Evidence = "Logs/MahoragaAttackTrim";
        private const string Review = "Assets/Scenes/MahoragaMotionReview.unity";
        private const string Folder = "Assets/Art/Characters/MahoragaCombat";
        private const float BodyHeight = 3.2f;

        [MenuItem("Tools/JujutsuDuel/Mahoraga/Connect summon to local duel")]
        public static void Connect()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
                || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Finish Play, compilation and unsaved edits before setup.");
            Directory.CreateDirectory(Evidence);
            string before = Evidence + "/before-LocalDuelSukuna.unity";
            if (!File.Exists(before)) File.Copy(LocalDuelMenu.SukunaScene, before);
            var battlePrefab = CreatePrefab(out Scene scene);
            var nav = Object.FindAnyObjectByType<LocalDuelNavigation>();
            var summon = nav.player.GetComponent<MahoragaSummon>() ?? nav.player.gameObject.AddComponent<MahoragaSummon>();
            var labels = nav.controls.PausePanel.GetComponentsInChildren<TMP_Text>(true);
            labels.Single(t => t.name == "Key 4").text = "Shift / Ctrl + 클릭";
            labels.Single(t => t.name == "Action 4").text = "강화 오른손 펀치 / 훅 (주력 20)";
            labels.Single(t => t.name == "Key 6").text = "F";
            labels.Single(t => t.name == "Action 6").text = "마허라 소환 (주력 200, 라운드당 1회)";
            labels.Single(t => t.name == "Action 7").text = "영역전연 켜기·끄기 / 술식·적응 정지";
            var status = CreateStatus(nav);
            Set(summon, "prefab", battlePrefab);
            Set(summon, "opponent", nav.opponent);
            Set(summon, "status", status);
            Set(nav.controls, "mahoraga", summon);
            var font = status.font;
            const string glyphs = "Shift / Ctrl + 클릭강화 오른손 펀치훅주력200마허라 소환 종료 라운드당 1회 적응 대기 물리 타격 흑섬 아오 아카 무라사키 참격 무하한 분석 중 단계 일시 정지0123456789";
            if (!font.HasCharacters(glyphs, out uint[] _, false, false) && !font.TryAddCharacters(glyphs, out string missing))
                throw new InvalidOperationException("Missing glyphs for summon UI: " + missing);
            EditorUtility.SetDirty(font);
            foreach (var atlas in font.atlasTextures) if (atlas != null) EditorUtility.SetDirty(atlas);
            AssetDatabase.SaveAssetIfDirty(font);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the Sukuna local duel.");
            UpdateSelection();
            Debug.Log("MAHORAGA_COMBAT_CONNECTED");
        }

        private static void UpdateSelection()
        {
            string backup = Evidence + "/before-LocalDuelSelect.unity";
            if (!File.Exists(backup)) File.Copy(LocalDuelMenu.SelectionScene, backup);
            var scene = EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
            var menu = Object.FindAnyObjectByType<LocalDuelMenu>();
            var label = menu.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "Sukuna Kit");
            label.text = "Q  해     E  팔\nC  영역전연     F  마허라 소환";
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the character select scene.");
        }

        private static MahoragaCombat CreatePrefab(out Scene battle)
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            EditorSceneManager.OpenScene(Review, OpenSceneMode.Single);
            var review = Object.FindAnyObjectByType<MahoragaMotionReview>();
            if (review == null || review.clips.Length != 6) throw new InvalidOperationException("Missing six-motion review.");
            string controllerPath = Folder + "/MahoragaCombat.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(review.animator.runtimeAnimatorController), controllerPath))
                    throw new IOException("Could not copy the review controller.");
                controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            }
            var machine = controller.layers[0].stateMachine;
            var walk = machine.states.FirstOrDefault(s => s.state.name == "CombatWalk").state ?? machine.AddState("CombatWalk");
            walk.motion = GojoAnimationSetup.Clip("Assets/Art/Characters/MahoragaConnectedTailTrial/Mahoraga_ConnectedTail_v1.fbx");
            if (walk.motion == null) throw new InvalidOperationException("Missing Mahoraga walk.");
            var slash = TrimAttack(machine, "01_RightSlash", review.clips[0], "Mahoraga_CombatSlash", 36);
            var slam = TrimAttack(machine, "02_TwoHandSlam", review.clips[1], "Mahoraga_CombatSlam", 51);
            var swing = TrimAttack(machine, "03_LeftSwing", review.clips[2], "Mahoraga_CombatSwing", 63);
            EditorUtility.SetDirty(walk);
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);

            var root = new GameObject("Mahoraga");
            var visual = Object.Instantiate(review.gameObject, root.transform);
            visual.name = "Mahoraga Visual";
            var clone = visual.GetComponent<MahoragaMotionReview>();
            var animator = clone.animator;
            var clips = clone.clips;
            Object.DestroyImmediate(clone);
            foreach (var prior in visual.GetComponents<MahoragaHeadTailReview>()) Object.DestroyImmediate(prior);
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            var wheel = visual.GetComponentInChildren<MahoragaWheelLevelFollow>();
            if (wheel == null) throw new InvalidOperationException("Missing the existing gold wheel.");
            float sourceHeight = MeasureBodyHeight(visual, clips[3]);
            float scale = BodyHeight / sourceHeight;
            visual.transform.localScale *= scale;
            wheel.placementScale = scale;
            var capsule = root.AddComponent<CharacterController>();
            capsule.height = BodyHeight;
            capsule.radius = Mathf.Min(0.66f * scale, 1.05f);
            capsule.center = Vector3.up * (capsule.height * 0.5f);
            root.AddComponent<Health>();
            root.AddComponent<CombatMotion>();
            var combat = root.AddComponent<MahoragaCombat>();
            Set(combat, "animator", animator);
            Set(combat, "wheel", wheel);
            Set(combat, "slamWarning", CreateWarning(root.transform));
            Set(combat, "rightSlash", slash);
            Set(combat, "slam", slam);
            Set(combat, "leftSwing", swing);
            Set(combat, "headHit", clips[4]);
            Set(combat, "bodyHit", clips[5]);
            File.WriteAllText(Evidence + "/tuning.json", Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                originalIdleBodyHeight = sourceHeight,
                updatedIdleBodyHeight = MeasureBodyHeight(visual, clips[3]),
                visualScale = scale,
                capsule.height, capsule.radius,
                attacks = new[] { slash, slam, swing }.Select((clip, i) => new
                {
                    clip.name, originalLength = clips[i].length, combatLength = clip.length
                })
            }, Newtonsoft.Json.Formatting.Indented));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Mahoraga.prefab");
            Object.DestroyImmediate(root);
            // Opening the review scene only for copying leaves its file intact.
            battle = EditorSceneManager.OpenScene(LocalDuelMenu.SukunaScene, OpenSceneMode.Additive);
            EditorSceneManager.CloseScene(SceneManager.GetSceneByPath(Review), true);
            SceneManager.SetActiveScene(battle);
            if (prefab == null) throw new IOException("Could not save Mahoraga prefab.");
            return prefab.GetComponent<MahoragaCombat>();
        }

        private static float MeasureBodyHeight(GameObject visual, AnimationClip idle)
        {
            var sample = Object.Instantiate(visual, visual.transform.parent);
            try
            {
                idle.SampleAnimation(sample, 0f);
                var shape = sample.GetComponent<MahoragaTailShapeController>();
                var mesh = shape.baselineMesh;
                var bones = shape.body.bones;
                var skin = mesh.bindposes;
                for (int i = 0; i < skin.Length; i++)
                    skin[i] = bones[i].localToWorldMatrix * skin[i];
                var vertices = mesh.vertices;
                var weights = mesh.boneWeights;
                float low = float.PositiveInfinity;
                float high = float.NegativeInfinity;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var vertex = vertices[i];
                    var w = weights[i];
                    float y = skin[w.boneIndex0].MultiplyPoint3x4(vertex).y * w.weight0
                        + skin[w.boneIndex1].MultiplyPoint3x4(vertex).y * w.weight1
                        + skin[w.boneIndex2].MultiplyPoint3x4(vertex).y * w.weight2
                        + skin[w.boneIndex3].MultiplyPoint3x4(vertex).y * w.weight3;
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                }
                float height = high - low;
                if (!(height > 0.1f) || float.IsInfinity(height))
                    throw new InvalidOperationException("Could not measure the Mahoraga body.");
                return height;
            }
            finally
            {
                Object.DestroyImmediate(sample);
            }
        }

        private static AnimationClip TrimAttack(AnimatorStateMachine machine, string stateName, AnimationClip original,
            string assetName, int lastFrame)
        {
            float endTime = lastFrame / original.frameRate;
            string path = Folder + "/" + assetName + ".anim";
            var trimmed = new AnimationClip { name = assetName, frameRate = original.frameRate };
            foreach (var binding in AnimationUtility.GetCurveBindings(original))
            {
                var curve = AnimationUtility.GetEditorCurve(original, binding);
                var end = curve.keys.FirstOrDefault(key => Mathf.Abs(key.time - endTime) < 0.0001f);
                if (end.time == 0f) end = new Keyframe(endTime, curve.Evaluate(endTime));
                end.time = endTime;
                var keys = curve.keys.Where(key => key.time < endTime - 0.0001f).Append(end).ToArray();
                AnimationUtility.SetEditorCurve(trimmed, binding, new AnimationCurve(keys));
            }
            trimmed.EnsureQuaternionContinuity();
            if (Mathf.Abs(trimmed.length - endTime) > 0.001f)
                throw new InvalidOperationException($"The combat clip {assetName} was not trimmed to frame {lastFrame}.");
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(trimmed, path);
                existing = trimmed;
            }
            else
            {
                EditorUtility.CopySerialized(trimmed, existing);
                Object.DestroyImmediate(trimmed);
                AssetDatabase.SaveAssetIfDirty(existing);
            }
            var state = machine.states.Single(s => s.state.name == stateName).state;
            state.motion = existing;
            EditorUtility.SetDirty(state);
            return existing;
        }

        private static LineRenderer CreateWarning(Transform parent)
        {
            var marker = new GameObject("Slam warning");
            marker.transform.SetParent(parent, false);
            var line = marker.AddComponent<LineRenderer>();
            line.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/BlackFlashRed.mat");
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = 0.06f;
            line.positionCount = 64;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * 2f * Mathf.PI / line.positionCount;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * 2.6f, 0.05f, Mathf.Sin(angle) * 2.6f));
            }
            line.enabled = false;
            return line;
        }

        private static TMP_Text CreateStatus(LocalDuelNavigation nav)
        {
            var hud = nav.GetComponentInChildren<BlackFlashHud>();
            var canvas = hud.status.canvas.transform;
            var existing = canvas.Find("Mahoraga HUD/Status");
            if (existing != null) return existing.GetComponent<TMP_Text>();
            var panel = new GameObject("Mahoraga HUD", typeof(RectTransform), typeof(Image));
            var rect = panel.GetComponent<RectTransform>();
            rect.SetParent(canvas, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-24f, -140f);
            rect.sizeDelta = new Vector2(330f, 56f);
            var image = panel.GetComponent<Image>();
            image.color = new Color(0.015f, 0.025f, 0.04f, 0.93f);
            image.raycastTarget = false;
            var status = Object.Instantiate(hud.status, rect);
            status.name = "Status";
            status.rectTransform.anchorMin = Vector2.zero;
            status.rectTransform.anchorMax = Vector2.one;
            status.rectTransform.offsetMin = new Vector2(12f, 5f);
            status.rectTransform.offsetMax = new Vector2(-12f, -5f);
            status.alignment = TextAlignmentOptions.MidlineLeft;
            status.fontSize = 14f;
            status.text = "F  마허라 소환    주력 200";
            return status;
        }

        private static void Set(Object component, string property, Object value)
        {
            var serialized = new SerializedObject(component);
            serialized.FindProperty(property).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
