using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Prototype
{
    // The closed shell owns its colliders. The open field has visual guides only.
    internal sealed class DomainField : MonoBehaviour
    {
        internal const int MaxVisibleSlashes = 16;
        private const int Segments = 64;
        private const int LatitudeBands = 32;
        private Material material;
        private Material surfaceMaterial;
        private Mesh surfaceMesh;
        private Mesh innerCollisionMesh;
        private Color color;
        private struct Slash
        {
            public LineRenderer Line;
            public float Until;
        }

        private Slash[] slashes;
        private int nextSlash;

        internal static DomainField Create(Scene scene, Vector3 center, float radius, bool closed,
            Material material, GameObject shrinePrefab, bool physical = true, bool preview = false)
        {
            var root = new GameObject(closed ? "Unlimited Void barrier" : "Malevolent Shrine");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = center;
            var field = root.AddComponent<DomainField>();
            field.material = material;
            field.color = closed ? new Color(0.16f, 0.18f, 0.24f) : new Color(1f, 0.18f, 0.24f);
            field.AddRing(radius, 0.045f, radius * 0.012f);
            if (!closed)
            {
                float height = radius * .24f;
                field.AddRing(Mathf.Sqrt(radius * radius - height * height), height, radius * .004f);
                if (!preview) field.AddShrine(shrinePrefab, physical);
            }
            field.AddSphere(radius, closed, physical);
            return field;
        }

        internal void SetGrowth(float progress) => transform.localScale = Vector3.one * Mathf.Max(0.01f, progress);

        private void AddBarrierColliders(GameObject surface, int[] triangles)
        {
            surface.AddComponent<MeshCollider>().sharedMesh = surfaceMesh;

            // Mesh collision is one-sided, so the inner surface faces the enclosed fighters.
            innerCollisionMesh = Instantiate(surfaceMesh);
            innerCollisionMesh.name = "Domain sphere interior";
            for (int i = 0; i < triangles.Length; i += 3)
            {
                (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
            }
            innerCollisionMesh.triangles = triangles;
            var interior = new GameObject("Barrier interior").AddComponent<MeshCollider>();
            interior.transform.SetParent(transform, false);
            interior.sharedMesh = innerCollisionMesh;
        }

        private void AddSphere(float radius, bool closed, bool physical)
        {
            var surface = new GameObject("Domain surface", typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(transform, false);

            surfaceMesh = new Mesh { name = "Domain sphere" };
            var vertices = new Vector3[Segments * (LatitudeBands - 1) + 2];
            var triangles = new int[Segments * (LatitudeBands - 1) * 6];
            int index = 0;
            int top = vertices.Length - 1;
            int bottom = top - 1;
            vertices[top] = Vector3.up * radius;
            vertices[bottom] = Vector3.down * radius;
            for (int band = 1; band < LatitudeBands; band++)
            {
                float elevation = Mathf.PI * (band / (float)LatitudeBands - 0.5f);
                float ringRadius = Mathf.Cos(elevation) * radius;
                float height = Mathf.Sin(elevation) * radius;
                int ring = (band - 1) * Segments;
                for (int segment = 0; segment < Segments; segment++)
                {
                    float azimuth = segment * 2f * Mathf.PI / Segments;
                    int vertex = ring + segment;
                    int next = ring + (segment + 1) % Segments;
                    vertices[vertex] = new Vector3(Mathf.Cos(azimuth) * ringRadius, height, Mathf.Sin(azimuth) * ringRadius);

                    if (band == 1)
                    {
                        triangles[index++] = bottom;
                        triangles[index++] = vertex;
                        triangles[index++] = next;
                    }
                    triangles[index++] = vertex;
                    triangles[index++] = band == LatitudeBands - 1 ? top : vertex + Segments;
                    triangles[index++] = next;
                    if (band == LatitudeBands - 1) continue;
                    triangles[index++] = next;
                    triangles[index++] = vertex + Segments;
                    triangles[index++] = next + Segments;
                }
            }

            surfaceMesh.vertices = vertices;
            surfaceMesh.triangles = triangles;
            surfaceMesh.RecalculateNormals();
            surface.GetComponent<MeshFilter>().sharedMesh = surfaceMesh;
            if (closed && physical) AddBarrierColliders(surface, triangles);

            surfaceMaterial = new Material(material) { name = "Domain surface", renderQueue = (int)RenderQueue.Transparent - 10 };
            surfaceMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            surfaceMaterial.SetColor("_BaseColor", closed ? new Color(0.012f, 0.014f, 0.021f) : new Color(0.92f, 0.04f, 0.08f, 0.23f));
            // Cut away the camera-facing half of the black shell so the fighters stay visible.
            // The open membrane remains visible from inside in first person.
            surfaceMaterial.SetInt("_Cull", (int)(closed ? CullMode.Front : CullMode.Off));
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = surfaceMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void AddShrine(GameObject shrinePrefab, bool physical)
        {
            var shrine = Instantiate(shrinePrefab, transform, false);
            if (!physical)
                foreach (var collider in shrine.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            slashes = new Slash[MaxVisibleSlashes];
        }

        private void AddRing(float radius, float height, float width)
        {
            var ring = AddLine("Domain edge", Segments, width);
            ring.loop = true;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * 2f * Mathf.PI / Segments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));
            }
        }

        private LineRenderer AddLine(string label, int points, float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.startColor = line.endColor = color;
            line.widthMultiplier = width;
            line.positionCount = points;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        internal void FlashSlash(Vector3 target)
        {
            if (slashes == null) return;
            for (int i = 0; i < 3; i++) DrawSlash(target, i);
        }

        private void DrawSlash(Vector3 target, int index)
        {
            ref Slash effect = ref slashes[nextSlash];
            nextSlash = (nextSlash + 1) % slashes.Length;
            if (effect.Line == null) effect.Line = AddLine("Sure-hit slash", 2, 0.075f);
            Vector3 point = target - transform.position;
            float angle = (Time.time * 14f + index * 2.1f);
            Vector3 side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.15f;
            effect.Line.SetPosition(0, point - side + Vector3.up * (0.25f + index * 0.35f));
            effect.Line.SetPosition(1, point + side + Vector3.up * (1.75f - index * 0.35f));
            effect.Line.enabled = true;
            effect.Until = Time.time + 0.15f;
        }

        private void LateUpdate()
        {
            if (slashes == null) return;
            foreach (Slash effect in slashes)
                if (effect.Line != null && effect.Line.enabled && Time.time >= effect.Until)
                    effect.Line.enabled = false;
        }

        private void OnDestroy()
        {
            if (surfaceMaterial != null) Destroy(surfaceMaterial);
            if (surfaceMesh != null) Destroy(surfaceMesh);
            if (innerCollisionMesh != null) Destroy(innerCollisionMesh);
        }
    }
}
