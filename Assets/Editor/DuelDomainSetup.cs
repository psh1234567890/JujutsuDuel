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
        private const string ShrineFolder = "Assets/Art/Environment/MalevolentShrine/";

        [MenuItem("Tools/JujutsuDuel/Domain Expansion/Connect local duel scenes")]
        public static void Connect()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
                || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Finish Play, importing, and unsaved edits before connecting domains.");

            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/SpellTrailFeedback.mat");
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BlackFlashKoreanSetup.FontPath);
            if (material == null || font == null) throw new InvalidOperationException("Domain material or Korean font missing.");
            const string glyphs = "G H 무량공처 복마어주자 주력 결계 범위 참격 초 사용 완료 간이영역 상대 유지 다시 펼칠 준비 중 미터 무하한 · % / () 0123456789";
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
                var shrine = PrepareShrine();
                ConnectScene(LocalDuelMenu.GojoScene, "무량공처", material, new Color(0.72f, 0.85f, 1f), shrine);
                ConnectScene(LocalDuelMenu.SukunaScene, "복마어주자", material, new Color(1f, 0.70f, 0.71f), shrine);
            }
            finally
            {
                EditorSceneManager.RestoreSceneManagerSetup(previous);
            }
        }

        private static void ConnectScene(string path, string title, Material material, Color color, GameObject shrine)
        {
            bool gojoPlayer = path == LocalDuelMenu.GojoScene;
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
            config.FindProperty("shrinePrefab").objectReferenceValue = shrine;
            config.FindProperty("voidRadius").floatValue = DuelDomain.DefaultVoidRadius;
            config.FindProperty("shrineRadius").floatValue = DuelDomain.DefaultShrineRadius;
            if (!gojoPlayer)
            {
                var environment = scene.GetRootGameObjects().Single(root => root.name == "Environment").transform;
                var targets = config.FindProperty("scenery");
                targets.arraySize = 2;
                targets.GetArrayElementAtIndex(0).objectReferenceValue = ConnectProp(environment, "Shrine Target A", new Vector3(3.6f, 0.65f, 0f));
                targets.GetArrayElementAtIndex(1).objectReferenceValue = ConnectProp(environment, "Shrine Target B", new Vector3(-3.6f, 0.65f, 0f));
            }
            config.ApplyModifiedPropertiesWithoutUndo();

            var actor = gojoPlayer ? navigation.player : navigation.opponent;
            var simple = actor.GetComponent<SimpleDomain>() ?? actor.gameObject.AddComponent<SimpleDomain>();
            var simpleStatus = labels.FirstOrDefault(text => text.name == "Simple Domain Status")
                ?? Object.Instantiate(template, template.transform.parent);
            simpleStatus.name = "Simple Domain Status";
            simpleStatus.rectTransform.anchorMin = simpleStatus.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            simpleStatus.rectTransform.anchoredPosition = new Vector2(0f, 140f);
            simpleStatus.rectTransform.sizeDelta = new Vector2(440f, 26f);
            simpleStatus.fontSize = simpleStatus.fontSizeMax = 16f;
            simpleStatus.fontSizeMin = 12f;
            simpleStatus.color = new Color(0.65f, 0.96f, 1f);
            simpleStatus.raycastTarget = false;
            simpleStatus.text = gojoPlayer ? "H  간이영역  ·  주력 50" : "";
            var simpleConfig = new SerializedObject(simple);
            simpleConfig.FindProperty("fieldMaterial").objectReferenceValue = material;
            simpleConfig.FindProperty("status").objectReferenceValue = simpleStatus;
            simpleConfig.FindProperty("hostileDomain").objectReferenceValue = domain;
            simpleConfig.FindProperty("automaticDefense").boolValue = !gojoPlayer;
            simpleConfig.ApplyModifiedPropertiesWithoutUndo();
            if (gojoPlayer)
            {
                var help = navigation.controls.PausePanel.GetComponentsInChildren<TMP_Text>(true);
                help.Single(text => text.name == "Key 7").text = "C / H";
                help.Single(text => text.name == "Action 7").text = "무하한 (주력 10) / 간이영역 (주력 50)";
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save domain connections: " + path);
        }

        private static GameObject PrepareShrine()
        {
            const string prefabPath = ShrineFolder + "MalevolentShrine.prefab";
            const string modelPath = ShrineFolder + "MalevolentShrine.fbx";
            const string normalPath = ShrineFolder + "Shrine_Normal.png";
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            if (importer == null || normalImporter == null)
                throw new InvalidOperationException("Shrine source model or normal map is missing.");
            if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation || importer.addCollider)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                importer.addCollider = false;
                importer.SaveAndReimport();
            }
            if (normalImporter.textureType != TextureImporterType.NormalMap)
            {
                normalImporter.textureType = TextureImporterType.NormalMap;
                normalImporter.SaveAndReimport();
            }

            const string materialPath = ShrineFolder + "Shrine_Lit.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(ShrineFolder + "Shrine_Albedo.png");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                var emission = AssetDatabase.LoadAssetAtPath<Texture2D>(ShrineFolder + "Shrine_Emission.png");
                if (albedo == null || normal == null || emission == null)
                    throw new InvalidOperationException("Shrine material textures are missing.");
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Shrine Lit" };
                material.SetTexture("_BaseMap", albedo);
                material.SetTexture("_BumpMap", normal);
                material.SetTexture("_EmissionMap", emission);
                material.SetColor("_EmissionColor", Color.white);
                material.SetFloat("_Smoothness", 0.3f);
                material.EnableKeyword("_NORMALMAP");
                material.EnableKeyword("_EMISSION");
                AssetDatabase.CreateAsset(material, materialPath);
            }

            var root = new GameObject("Malevolent Shrine Model");
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (source == null) throw new InvalidOperationException("Shrine model could not be imported.");
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                // The arena camera looks from negative Z; the source entrance faces positive Z.
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * model.transform.localRotation;
                var renderers = model.GetComponentsInChildren<MeshRenderer>();
                if (renderers.Length == 0) throw new InvalidOperationException("Shrine has no mesh renderer.");
                Bounds bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                {
                    renderer.sharedMaterial = material;
                    bounds.Encapsulate(renderer.bounds);
                }
                if (bounds.size.y <= 0.001f) throw new InvalidOperationException("Shrine mesh has no measurable height.");
                float scale = 7.5f / bounds.size.y;
                var footing = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                model.transform.localPosition = (model.transform.localPosition - footing) * scale;
                model.transform.localScale *= scale;
                return PrefabUtility.SaveAsPrefabAsset(root, prefabPath)
                    ?? throw new InvalidOperationException("Shrine prefab could not be saved.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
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
