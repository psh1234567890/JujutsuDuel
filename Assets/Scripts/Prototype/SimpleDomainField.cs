using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    internal sealed class SimpleDomainField : MonoBehaviour
    {
        private const int Segments = 96;
        private Material material;
        private Mesh rimMesh;
        private LineRenderer boundary, innerRing, halo;
        private readonly Vector3[] vertices = new Vector3[Segments * 2];
        private float radius, bornAt, collapseAt;
        private float integrity = 1f;
        private bool pressured, collapsing;

        internal static SimpleDomainField Create(Transform owner, float radius, Material source)
        {
            var root = new GameObject("Simple Domain field");
            root.transform.SetParent(owner, false);
            root.transform.localPosition = Vector3.up * 0.045f;
            var field = root.AddComponent<SimpleDomainField>();
            field.radius = radius;
            field.bornAt = Time.time;
            field.material = new Material(source) { name = "Simple Domain light", renderQueue = (int)RenderQueue.Transparent + 5 };
            field.material.SetTexture("_BaseMap", Texture2D.whiteTexture);
            field.material.SetInt("_Cull", (int)CullMode.Off);
            field.boundary = field.Ring("White boundary", 0.065f, new Color(0.65f, 1.5f, 1.7f));
            field.innerRing = field.Ring("Inner ripple", 0.025f, new Color(0.3f, 0.9f, 1.1f, 0.5f));
            field.halo = field.Ring("Boundary glow", 0.22f, new Color(0.2f, 0.85f, 1f, 0.14f));
            field.CreateRim();
            field.Animate();
            return field;
        }

        private LineRenderer Ring(string name, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.loop = true;
            line.positionCount = Segments;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void CreateRim()
        {
            var rim = new GameObject("Rising boundary light", typeof(MeshFilter), typeof(MeshRenderer));
            rim.transform.SetParent(transform, false);
            rimMesh = new Mesh { name = "Simple Domain rim" };
            rimMesh.MarkDynamic();
            var triangles = new int[Segments * 6];
            var colors = new Color[vertices.Length];
            for (int i = 0; i < Segments; i++)
            {
                int bottom = i * 2, next = (i + 1) % Segments * 2;
                int triangle = i * 6;
                triangles[triangle] = bottom; triangles[triangle + 1] = bottom + 1; triangles[triangle + 2] = next;
                triangles[triangle + 3] = next; triangles[triangle + 4] = bottom + 1; triangles[triangle + 5] = next + 1;
                colors[bottom] = new Color(0.5f, 1.1f, 1.2f, 0.65f);
                colors[bottom + 1] = new Color(0.3f, 0.9f, 1f, 0f);
            }
            rimMesh.vertices = vertices;
            rimMesh.triangles = triangles;
            rimMesh.colors = colors;
            rim.GetComponent<MeshFilter>().sharedMesh = rimMesh;
            var renderer = rim.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void ShowIntegrity(float value, bool underPressure)
        {
            integrity = value;
            pressured = underPressure;
        }

        internal void Collapse()
        {
            if (collapsing) return;
            collapsing = true;
            collapseAt = Time.time;
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (collapsing && Time.time - collapseAt >= 0.22f) { Destroy(gameObject); return; }
            Animate();
        }

        private void Animate()
        {
            float age = Time.time - bornAt;
            float opening = Mathf.SmoothStep(0f, 1f, age / 0.16f);
            float fade = collapsing ? 1f - Mathf.Clamp01((Time.time - collapseAt) / 0.22f) : 1f;
            float size = radius * opening * (collapsing ? 1f + (1f - fade) * 0.14f : 1f);
            material.SetColor("_BaseColor", new Color(1f, 1f, 1f, fade));
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * 2f * Mathf.PI / Segments;
                float flicker = pressured ? (1f - integrity) * Mathf.Sin(i * 2.9f + age * 28f) * 0.08f : 0f;
                Vector3 edge = new Vector3(Mathf.Cos(angle) * size, flicker, Mathf.Sin(angle) * size);
                boundary.SetPosition(i, edge);
                halo.SetPosition(i, edge);
                innerRing.SetPosition(i, edge * (0.83f + Mathf.Sin(age * 3f) * 0.035f));
                vertices[i * 2] = edge;
                float wave = Mathf.Pow((Mathf.Sin(angle * 9f - age * 4f) + 1f) * 0.5f, 4f);
                vertices[i * 2 + 1] = edge + Vector3.up * (0.12f + wave * 0.38f);
            }
            rimMesh.vertices = vertices;
            rimMesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            if (rimMesh != null) Destroy(rimMesh);
        }
    }
}
