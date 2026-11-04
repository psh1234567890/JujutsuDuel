#if UNITY_EDITOR
using System;
using System.Linq;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    public static class DuelDomainSetup
    {
        public const string Evidence = "Logs/DuelDomain";

        [MenuItem("Tools/JujutsuDuel/Domain Expansion/Connect local duel scenes")]
        public static void Connect()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
                || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Finish Play, importing, and unsaved edits before connecting domains.");

            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/SpellTrailFeedback.mat");
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BlackFlashKoreanSetup.FontPath);
            if (material == null || font == null) throw new InvalidOperationException("Domain material or Korean font missing.");
            const string glyphs = "G  무량공처 복마어주자 주력 결계 범위 참격 초 사용 완료 · 0123456789";
            if (!font.HasCharacters(glyphs, out uint[] _, false, false))
            {
                if (!font.TryAddCharacters(glyphs, out string missing))
                    throw new InvalidOperationException("Missing domain glyphs: " + missing);
                foreach (var atlas in font.atlasTextures)
                    if (!AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, font);
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssetIfDirty(font);
            }

            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                ConnectScene(LocalDuelMenu.GojoScene, "무량공처", material, new Color(0.72f, 0.85f, 1f), open: false);
                ConnectScene(LocalDuelMenu.SukunaScene, "복마어주자", material, new Color(1f, 0.70f, 0.71f), open: true);
            }
            finally
            {
                EditorSceneManager.RestoreSceneManagerSetup(previous);
            }
        }

        private static void ConnectScene(string path, string title, Material material, Color color, bool open)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var navigation = Object.FindAnyObjectByType<LocalDuelNavigation>();
            var domain = navigation.GetComponent<DuelDomain>() ?? navigation.gameObject.AddComponent<DuelDomain>();
            var labels = navigation.GetComponentsInChildren<TMP_Text>(true);
            var template = labels.Single(text => text.name == "Match Name");
            var status = labels.FirstOrDefault(text => text.name == "Domain Status")
                ?? Object.Instantiate(template, template.transform.parent);
            status.name = "Domain Status";
            status.rectTransform.anchoredPosition = new Vector2(0f, -54f);
            status.rectTransform.sizeDelta = new Vector2(330f, 24f);
            status.fontSize = status.fontSizeMax = 16f;
            status.fontSizeMin = 12f;
            status.color = color;
            status.raycastTarget = false;
            status.text = $"G  {title}  ·  주력 300";
            var config = new SerializedObject(domain);
            config.FindProperty("status").objectReferenceValue = status;
            config.FindProperty("lineMaterial").objectReferenceValue = material;
            if (open)
            {
                var environment = scene.GetRootGameObjects().Single(root => root.name == "Environment").transform;
                var targets = config.FindProperty("scenery");
                targets.arraySize = 2;
                targets.GetArrayElementAtIndex(0).objectReferenceValue = ConnectProp(environment, "Shrine Target A", new Vector3(3.6f, 0.65f, 0f));
                targets.GetArrayElementAtIndex(1).objectReferenceValue = ConnectProp(environment, "Shrine Target B", new Vector3(-3.6f, 0.65f, 0f));
            }
            config.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save domain connections: " + path);
        }

        private static Health ConnectProp(Transform environment, string name, Vector3 position)
        {
            var existing = environment.Find(name);
            if (existing != null) return existing.GetComponent<Health>();
            var prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prop.name = name;
            prop.transform.SetParent(environment, false);
            prop.transform.localPosition = position;
            prop.transform.localScale = new Vector3(0.65f, 1.3f, 0.65f);
            Object.DestroyImmediate(prop.GetComponent<Collider>());
            prop.GetComponent<MeshRenderer>().sharedMaterial = environment.Find("East Wall").GetComponent<MeshRenderer>().sharedMaterial;
            var health = prop.AddComponent<Health>();
            var config = new SerializedObject(health);
            config.FindProperty("maximumHealth").intValue = 12;
            config.ApplyModifiedPropertiesWithoutUndo();
            return health;
        }
    }
}
#endif
