using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Prototype
{
    // The closed shell owns its colliders. The open field has visual guides only.
    internal sealed class DomainField : MonoBehaviour
    {
        private const int Segments = 48;
        private const int DomeBands = 12;
        private Material material;
        private Material surfaceMaterial;
        private Mesh surfaceMesh;
        private Color color;
        private LineRenderer slash;
        private float slashUntil;

        internal static DomainField Create(Scene scene, Vector3 center, float radius, bool closed, Material material, GameObject shrinePrefab)
        {
            var root = new GameObject(closed ? "Unlimited Void barrier" : "Malevolent Shrine");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = center;
            var field = root.AddComponent<DomainField>();
            field.material = material;
            field.color = closed ? new Color(0.16f, 0.18f, 0.24f) : new Color(1f, 0.18f, 0.24f);
            field.AddRing(radius, 0.045f, 0.09f);
            if (closed) field.AddBarrierColliders(radius);
            else field.AddShrine(shrinePrefab);
            field.AddDome(radius, closed);
            return field;
        }

        private void AddBarrierColliders(float radius)
        {
            const float height = 7f;
            float span = 2f * radius * Mathf.Tan(Mathf.PI / Segments);
            for (int i = 0; i < Segments; i++)
            {
                float angle = (i + 0.5f) * 2f * Mathf.PI / Segments;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var wall = new GameObject("Barrier segment").AddComponent<BoxCollider>();
                wall.transform.SetParent(transform, false);
                wall.transform.localPosition = direction * (radius * Mathf.Cos(Mathf.PI / Segments)) + Vector3.up * (height / 2f);
                wall.transform.localRotation = Quaternion.LookRotation(direction);
                wall.size = new Vector3(span + 0.03f, height, 0.12f);
            }
        }

        private void AddDome(float radius, bool closed)
        {
            var dome = new GameObject("Domain surface", typeof(MeshFilter), typeof(MeshRenderer));
            dome.transform.SetParent(transform, false);

            surfaceMesh = new Mesh { name = "Domain hemisphere" };
            var vertices = new Vector3[Segments * DomeBands + 1];
            var triangles = new int[Segments * (DomeBands * 2 - 1) * 3];
            int index = 0;
            int top = vertices.Length - 1;
            vertices[top] = Vector3.up * radius;
            for (int band = 0; band < DomeBands; band++)
            {
                float elevation = band * (Mathf.PI / 2f) / DomeBands;
                float ringRadius = Mathf.Cos(elevation) * radius;
                float height = Mathf.Sin(elevation) * radius;
                for (int segment = 0; segment < Segments; segment++)
                {
                    float azimuth = segment * 2f * Mathf.PI / Segments;
                    int vertex = band * Segments + segment;
                    int next = band * Segments + (segment + 1) % Segments;
                    vertices[vertex] = new Vector3(Mathf.Cos(azimuth) * ringRadius, height, Mathf.Sin(azimuth) * ringRadius);

                    triangles[index++] = vertex;
                    triangles[index++] = band == DomeBands - 1 ? top : vertex + Segments;
                    triangles[index++] = next;
                    if (band == DomeBands - 1) continue;
                    triangles[index++] = next;
                    triangles[index++] = vertex + Segments;
                    triangles[index++] = next + Segments;
                }
            }

            surfaceMesh.vertices = vertices;
            surfaceMesh.triangles = triangles;
            surfaceMesh.RecalculateNormals();
            dome.GetComponent<MeshFilter>().sharedMesh = surfaceMesh;

            surfaceMaterial = new Material(material) { name = "Domain surface", renderQueue = (int)RenderQueue.Transparent - 10 };
            surfaceMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            surfaceMaterial.SetColor("_BaseColor", closed ? new Color(0.012f, 0.014f, 0.021f) : new Color(0.92f, 0.04f, 0.08f, 0.23f));
            // Cut away the camera-facing half of the black shell so the fighters stay visible.
            // The open membrane remains visible from inside in first person.
            surfaceMaterial.SetInt("_Cull", (int)(closed ? CullMode.Front : CullMode.Off));
            var renderer = dome.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = surfaceMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void AddShrine(GameObject shrinePrefab)
        {
            Instantiate(shrinePrefab, transform, false);
            slash = AddLine("Sure-hit slash", 2, 0.075f);
            slash.enabled = false;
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
            Vector3 point = target - transform.position;
            float side = Mathf.Repeat(Time.time, 1f) < 0.5f ? -1f : 1f;
            slash.SetPosition(0, point + new Vector3(-0.9f, 0.35f, side * -0.6f));
            slash.SetPosition(1, point + new Vector3(0.9f, 1.75f, side * 0.6f));
            slash.enabled = true;
            slashUntil = Time.time + 0.15f;
        }

        private void LateUpdate()
        {
            if (slash != null && slash.enabled && Time.time >= slashUntil) slash.enabled = false;
        }

        private void OnDestroy()
        {
            if (surfaceMaterial != null) Destroy(surfaceMaterial);
            if (surfaceMesh != null) Destroy(surfaceMesh);
        }
    }
}
