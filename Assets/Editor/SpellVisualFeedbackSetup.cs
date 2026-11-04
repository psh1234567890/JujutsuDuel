#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class SpellVisualFeedbackSetup
    {
        private const string MaterialPath = "Assets/Materials/Prototype/SpellTrailFeedback.mat";
        private const string TexturePath = "Assets/Materials/Prototype/SpellTrailSoftAlpha.asset";
        private static readonly string[] PrefabPaths =
        {
            "Assets/Prefabs/Prototype/AoOrb.prefab",
            "Assets/Prefabs/Prototype/AkaOrb.prefab",
            "Assets/Prefabs/Prototype/MurasakiOrb.prefab"
        };

        [Serializable] private sealed class Entry
        {
            public string path;
            public bool added, materialUpdated, gameplayAndSpherePreserved;
        }

        [Serializable] private sealed class Report
        {
            public int setupVersion;
            public string note, backupDirectory, materialPath, texturePath;
            public bool materialCreated, textureCreated;
            public List<Entry> prefabs;
        }

        [MenuItem("Tools/JujutsuDuel/Gameplay/Add existing spell flight feedback")]
        public static void Configure()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish importing/compiling first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Dirty scene preserved; save deliberately before configuring prefabs.");
            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Open Prefab Stage preserved; return to the main stage before configuring prefabs.");

            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) throw new InvalidOperationException("Existing URP Particles/Unlit shader is required; no package installed.");
            var existingMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existingMaterial == null && AssetDatabase.LoadMainAssetAtPath(MaterialPath) != null)
                throw new InvalidOperationException("Another asset already occupies the feedback material path.");
            if (existingMaterial != null)
            {
                if (EditorUtility.IsDirty(existingMaterial)) throw new InvalidOperationException("Unsaved feedback material edits preserved.");
                if (existingMaterial.shader != shader || existingMaterial.GetFloat("_Surface") < 0.5f
                    || existingMaterial.GetFloat("_ZWrite") > 0.5f || existingMaterial.renderQueue < 3000)
                    throw new InvalidOperationException("Existing feedback material is not the expected transparent material; not overwritten.");
            }

            bool needsPrefabWrite = existingMaterial == null;
            // Validate the complete explicit allowlist before writing any prefab.
            foreach (string path in PrefabPaths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || prefab.GetComponent<SpellOrb>() == null
                    || prefab.transform.Find("Visual") == null)
                    throw new InvalidOperationException("Expected existing visible spell prefab: " + path);
                var visualRenderer = prefab.transform.Find("Visual").GetComponent<Renderer>();
                if (visualRenderer == null || visualRenderer.sharedMaterial == null)
                    throw new InvalidOperationException("Expected an existing spell material: " + path);
                if (EditorUtility.IsDirty(prefab))
                    throw new InvalidOperationException("Unsaved prefab edits preserved: " + path);
                var feedback = prefab.GetComponent<SpellVisualFeedback>();
                if (feedback == null || new SerializedObject(feedback).FindProperty("feedbackMaterial").objectReferenceValue != existingMaterial)
                    needsPrefabWrite = true;
            }

            var records = new List<Entry>();
            string backupDirectory = string.Empty;
            if (needsPrefabWrite)
            {
                backupDirectory = "Backups/SpellFeedback-Transparent-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                    + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                Directory.CreateDirectory(backupDirectory);
                // Snapshot all three once, before the first material-reference upgrade.
                foreach (string path in PrefabPaths)
                    File.Copy(path, Path.Combine(backupDirectory, Path.GetFileName(path)), false);
            }
            var material = EnsureFeedbackMaterial(shader, existingMaterial, out bool materialCreated, out bool textureCreated);
            foreach (string path in PrefabPaths)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var feedback = root.GetComponent<SpellVisualFeedback>();
                    bool added = feedback == null;
                    string gameplayBefore = EditorJsonUtility.ToJson(root.GetComponent<SpellOrb>());
                    var visual = root.transform.Find("Visual");
                    var sphere = visual.GetComponent<Renderer>();
                    Material originalSphereMaterial = sphere.sharedMaterial;
                    Vector3 originalSphereScale = visual.localScale;
                    if (added)
                    {
                        feedback = root.AddComponent<SpellVisualFeedback>();
                        float diameter = Mathf.Max(visual.localScale.x, visual.localScale.y, visual.localScale.z);
                        var defaults = new SerializedObject(feedback);
                        defaults.FindProperty("trailSeconds").floatValue = 0.14f;
                        defaults.FindProperty("trailWidth").floatValue = Mathf.Max(0.10f, diameter * 0.34f);
                        defaults.FindProperty("pulseAmount").floatValue = 0.035f;
                        defaults.FindProperty("launchRingSeconds").floatValue = 0.12f;
                        defaults.ApplyModifiedPropertiesWithoutUndo();
                    }
                    var settings = new SerializedObject(feedback);
                    bool materialUpdated = settings.FindProperty("feedbackMaterial").objectReferenceValue != material;
                    if (materialUpdated)
                    {
                        // Existing width/time/pulse tuning is deliberately left alone.
                        settings.FindProperty("feedbackMaterial").objectReferenceValue = material;
                        settings.ApplyModifiedPropertiesWithoutUndo();
                    }
                    bool preserved = gameplayBefore == EditorJsonUtility.ToJson(root.GetComponent<SpellOrb>())
                        && sphere.sharedMaterial == originalSphereMaterial && visual.localScale == originalSphereScale;
                    if (!preserved) throw new InvalidOperationException("Gameplay or base sphere unexpectedly changed; prefab not saved: " + path);
                    if (added || materialUpdated)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                        if (!saved) throw new IOException("Could not save spell feedback prefab: " + path);
                    }
                    records.Add(new Entry { path = path, added = added, materialUpdated = materialUpdated, gameplayAndSpherePreserved = preserved });
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }

            Directory.CreateDirectory("Logs/Gameplay-20261027");
            File.WriteAllText("Logs/Gameplay-20261027/spell-feedback-setup.json", JsonUtility.ToJson(new Report
            {
                setupVersion = 2,
                note = "Only Ao/Aka/Murasaki feedback references upgraded. Base spheres retain original shared materials and sizes. Trail/ring share one dedicated transparent material and procedural soft-alpha texture. No gameplay fields or Dismantle assets changed; existing timing/width/pulse tuning preserved.",
                backupDirectory = backupDirectory,
                materialPath = MaterialPath, texturePath = AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")),
                materialCreated = materialCreated, textureCreated = textureCreated,
                prefabs = records
            }, true));
            Debug.Log("SPELL_FLIGHT_FEEDBACK_CONFIGURED: AoOrb, AkaOrb, MurasakiOrb only.");
        }

        private static Material EnsureFeedbackMaterial(Shader shader, Material existing, out bool materialCreated, out bool textureCreated)
        {
            materialCreated = false; textureCreated = false;
            if (existing != null) return existing;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (texture == null && AssetDatabase.LoadMainAssetAtPath(TexturePath) != null)
                throw new InvalidOperationException("Another asset already occupies the soft-alpha texture path.");
            if (texture != null && EditorUtility.IsDirty(texture))
                throw new InvalidOperationException("Unsaved soft-alpha texture edits preserved.");
            if (texture == null)
            {
                const int width = 8, height = 32;
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                {
                    name = "SpellTrailSoftAlpha", wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear, anisoLevel = 0
                };
                var pixels = new Color[width * height];
                for (int y = 0; y < height; y++)
                {
                    float across = y / (float)(height - 1);
                    float alpha = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(across * 2f - 1f));
                    for (int x = 0; x < width; x++) pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
                texture.SetPixels(pixels);
                texture.Apply(false, true);
                AssetDatabase.CreateAsset(texture, TexturePath);
                textureCreated = true;
            }
            var material = new Material(shader) { name = "SpellTrailFeedback" };
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_ColorMode", 0f);
            material.SetFloat("_AlphaClip", 0f);
            material.SetFloat("_AlphaToMask", 0f);
            material.SetFloat("_BlendOp", (float)BlendOp.Add);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_SoftParticlesEnabled", 0f);
            material.SetFloat("_CameraFadingEnabled", 0f);
            material.SetFloat("_DistortionEnabled", 0f);
            material.SetFloat("_FlipbookBlending", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            foreach (string keyword in new[] { "_ALPHAPREMULTIPLY_ON", "_ALPHAMODULATE_ON", "_ALPHATEST_ON", "_COLOROVERLAY_ON",
                "_COLORCOLOR_ON", "_COLORADDSUBDIFF_ON", "_SOFTPARTICLES_ON", "_FADING_ON", "_DISTORTION_ON", "_FLIPBOOKBLENDING_ON" })
                material.DisableKeyword(keyword);
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("DepthNormals", false);
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("MotionVectors", false);
            AssetDatabase.CreateAsset(material, MaterialPath);
            materialCreated = true;
            return material;
        }
    }
}
#endif
