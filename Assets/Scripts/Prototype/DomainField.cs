using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Prototype
{
    // The closed shell owns its colliders. The open field has visual guides only.
    internal sealed class DomainField : MonoBehaviour
    {
        private const int Segments = 48;
        private Material material;
        private Color color;
        private LineRenderer slash;
        private float slashUntil;

        internal static DomainField Create(Scene scene, Vector3 center, float radius, bool closed, Material material)
        {
            var root = new GameObject(closed ? "Unlimited Void barrier" : "Malevolent Shrine");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = center;
            var field = root.AddComponent<DomainField>();
            field.material = material;
            field.color = closed ? new Color(0.48f, 0.68f, 1f) : new Color(1f, 0.18f, 0.24f);
            field.AddRing(radius, 0.045f, 0.09f);
            if (closed) field.AddShell(radius);
            else field.AddShrine();
            return field;
        }

        private void AddShell(float radius)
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

            for (int i = 0; i < 4; i++)
            {
                float bearing = i * Mathf.PI / 4f;
                var arch = AddLine("Barrier arch", 25, 0.035f);
                Vector3 axis = new Vector3(Mathf.Cos(bearing), 0f, Mathf.Sin(bearing));
                for (int point = 0; point < arch.positionCount; point++)
                {
                    float angle = point * Mathf.PI / (arch.positionCount - 1);
                    arch.SetPosition(point, radius * Mathf.Cos(angle) * axis + radius * Mathf.Sin(angle) * Vector3.up);
                }
            }
        }

        private void AddShrine()
        {
            var roof = AddLine("Shrine roof", 5, 0.12f);
            roof.SetPositions(new[]
            {
                new Vector3(-1.8f, 2.2f, 0f), new Vector3(-1.1f, 2.45f, 0f),
                new Vector3(0f, 3.05f, 0f), new Vector3(1.1f, 2.45f, 0f), new Vector3(1.8f, 2.2f, 0f)
            });
            var entrance = AddLine("Shrine gate", 4, 0.10f);
            entrance.SetPositions(new[]
            {
                new Vector3(-1.0f, 0.03f, 0f), new Vector3(-1.0f, 2.28f, 0f),
                new Vector3(1.0f, 2.28f, 0f), new Vector3(1.0f, 0.03f, 0f)
            });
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
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
    }
}
