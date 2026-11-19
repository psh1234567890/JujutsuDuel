using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    internal sealed class RemotePurpleBurst : MonoBehaviour
    {
        internal const float Lifetime = 3.4f;
        private const int CloudCount = 28;
        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private static readonly int Age = Shader.PropertyToID("_Age");
        private static readonly int Seed = Shader.PropertyToID("_Seed");
        private static readonly int Shape = Shader.PropertyToID("_Shape");
        private static readonly Color Violet = new Color(.53f, .10f, 1.25f);
        private static readonly Color Pink = new Color(1.18f, .24f, 1.55f);

        private readonly struct Cloud
        {
            internal readonly MeshRenderer Renderer;
            internal readonly Vector3 Offset;
            internal readonly float Size;
            internal readonly float Delay;

            internal Cloud(MeshRenderer renderer, Vector3 offset, float size, float delay)
            {
                Renderer = renderer;
                Offset = offset;
                Size = size;
                Delay = delay;
            }
        }

        private readonly Cloud[] clouds = new Cloud[CloudCount];
        private Material material;
        private Mesh quad;
        private MaterialPropertyBlock properties;
        private MeshRenderer core, frontWave, afterWave;
        private float startedAt;

        internal static bool Spawn(Transform origin)
        {
            var shader = Resources.Load<Shader>("RemotePurpleBurst");
            if (shader == null || !shader.isSupported) return false;
            var visual = new GameObject("Remote Purple burst").AddComponent<RemotePurpleBurst>();
            visual.transform.SetParent(origin, false);
            visual.Build(shader);
            return true;
        }

        private void Build(Shader shader)
        {
            material = new Material(shader) { name = "Remote Purple burst" };
            properties = new MaterialPropertyBlock();
            quad = new Mesh { name = "Remote Purple billboard" };
            quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
                new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
            quad.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.RecalculateBounds();
            core = CreateSurface("Flash");
            frontWave = CreateSurface("Shockwave");
            afterWave = CreateSurface("Trailing shockwave");

            for (int i = 0; i < clouds.Length; i++)
            {
                float angle = i * 2.39996f;
                Vector3 side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float variation = Mathf.Repeat(i * .617f, 1f);
                Vector3 offset;
                float size, delay;
                if (i < 10)
                {
                    offset = side * Mathf.Lerp(11f, 28f, variation) + Vector3.up * Mathf.Lerp(1.8f, 5f, variation);
                    size = Mathf.Lerp(11f, 20f, variation);
                    delay = .06f;
                }
                else if (i < 18)
                {
                    offset = side * (1f + variation * 3f) + Vector3.up * (4f + (i - 10) * 2.3f);
                    size = Mathf.Lerp(10f, 16f, variation);
                    delay = .10f + (i - 10) * .055f;
                }
                else
                {
                    offset = side * Mathf.Lerp(3f, 16f, variation) + Vector3.up * Mathf.Lerp(19f, 26f, variation);
                    size = Mathf.Lerp(16f, 25f, variation);
                    delay = .32f + variation * .16f;
                }
                clouds[i] = new Cloud(CreateSurface("Purple cloud"), offset, size, delay);
            }
            startedAt = Time.time;
        }

        private MeshRenderer CreateSurface(string name)
        {
            var layer = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            layer.transform.SetParent(transform, false);
            layer.GetComponent<MeshFilter>().sharedMesh = quad;
            var renderer = layer.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            return renderer;
        }

        private void LateUpdate()
        {
            if (material == null || Camera.main is not Camera camera) return;
            float elapsed = Time.time - startedAt;
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, Lifetime, elapsed));
            float flash = 1f - Mathf.Clamp01(elapsed / .68f);
            core.transform.localPosition = Vector3.up * (2f + elapsed * 3f);
            core.transform.rotation = camera.transform.rotation;
            core.transform.localScale = Vector3.one * (12f + Mathf.Clamp01(elapsed * 2.4f) * 31f);
            SetLayer(core, Pink, flash * flash * .95f, elapsed, 11f, 2f);

            DrawWave(frontWave, elapsed, Pink, 1.12f);
            DrawWave(afterWave, elapsed - .19f, Violet, .67f);
            for (int i = 0; i < clouds.Length; i++)
            {
                Cloud cloud = clouds[i];
                float progress = Mathf.Clamp01((elapsed - cloud.Delay) * 1.4f);
                float growth = Mathf.SmoothStep(0f, 1f, progress);
                float rise = i < 10 ? elapsed * .75f : Mathf.Min(elapsed, 2.8f) * 4.4f;
                cloud.Renderer.transform.localPosition = cloud.Offset * (.27f + .73f * growth) + Vector3.up * rise;
                cloud.Renderer.transform.rotation = camera.transform.rotation * Quaternion.Euler(0f, 0f, i * 37f);
                cloud.Renderer.transform.localScale = Vector3.one * (cloud.Size * (.5f + .65f * growth));
                SetLayer(cloud.Renderer, i % 3 == 0 ? Pink : Violet, fade * Mathf.Clamp01(progress * 2f) * .64f,
                    elapsed, i * 4.67f, 0f);
            }
        }

        private void DrawWave(MeshRenderer wave, float elapsed, Color color, float intensity)
        {
            float progress = Mathf.Clamp01(elapsed / 1.5f);
            float radius = Mathf.Lerp(3f, CityBreach.BlastRadius, 1f - Mathf.Pow(1f - progress, 2.2f));
            wave.transform.localPosition = Vector3.up * (.16f + progress * 1.1f);
            wave.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            wave.transform.localScale = Vector3.one * (2f * radius / .91f);
            float alpha = elapsed >= 0f ? Mathf.Clamp01((1f - progress) * intensity) : 0f;
            SetLayer(wave, color, alpha, elapsed, intensity * 4f, 1f);
        }

        private void SetLayer(MeshRenderer layer, Color color, float alpha, float elapsed, float seed, float shape)
        {
            layer.enabled = alpha > .005f;
            if (!layer.enabled) return;
            color.a = alpha;
            properties.SetColor(Tint, color);
            properties.SetFloat(Age, elapsed);
            properties.SetFloat(Seed, seed);
            properties.SetFloat(Shape, shape);
            layer.SetPropertyBlock(properties);
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            if (quad != null) Destroy(quad);
        }
    }
}
