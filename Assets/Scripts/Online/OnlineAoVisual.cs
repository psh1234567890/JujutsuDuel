using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Online
{
    // Presentation only: server snapshots own Ao movement, hits and field lifetime.
    internal sealed class OnlineAoVisual : MonoBehaviour
    {
        const int Segments = 64;
        const float FieldRadius = 3f;
        readonly LineRenderer[] inward = new LineRenderer[3];
        GameObject sphere;
        LineRenderer boundary;
        Material material;
        byte phase;
        Vector3 serverPosition;
        float remaining;
        float fieldAge;

        internal byte Phase => phase;
        internal float Remaining => remaining;

        internal void SetSnapshot(byte nextPhase, Vector3 position, float secondsRemaining)
        {
            if (nextPhase > 3)
                nextPhase = 0;
            if (nextPhase != phase)
            {
                fieldAge = 0f;
                if (sphere != null) sphere.transform.position = position;
            }
            phase = nextPhase;
            serverPosition = position;
            remaining = Mathf.Max(0f, secondsRemaining);
            if (phase != 0)
                EnsureVisuals();
            UpdateVisibility();
        }

        internal void Clear()
        {
            phase = 0;
            remaining = 0f;
            fieldAge = 0f;
            UpdateVisibility();
        }

        void LateUpdate()
        {
            if (phase == 0)
                return;
            if (phase == 3)
                fieldAge += Time.deltaTime;
            if (sphere != null)
            {
                // Smooth only the server-observed flight path, never advance collision or damage.
                sphere.transform.position = phase == 2
                    ? Vector3.Lerp(sphere.transform.position, serverPosition,
                                   Mathf.Clamp01(Time.deltaTime * 20f))
                    : serverPosition;
            }
            if (boundary == null)
                return;
            bool isField = phase == 3 && remaining > 0f;
            boundary.enabled = isField;
            for (int i = 0; i < inward.Length; i++)
                inward[i].enabled = isField;
            if (!isField)
                return;
            Vector3 center = new Vector3(serverPosition.x, .035f, serverPosition.z);
            float alpha = Mathf.SmoothStep(0f, 1f, fieldAge / .12f) * Mathf.Clamp01(remaining / .25f);
            var tint = new Color(.12f, .62f, 1f, .42f * alpha);
            boundary.startColor = boundary.endColor = tint;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * 2f * Mathf.PI / Segments;
                boundary.SetPosition(i, center + FieldRadius * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
            }
            for (int i = 0; i < inward.Length; i++)
            {
                var line = inward[i];
                Color head = tint, tail = tint;
                head.a = .72f * alpha;
                tail.a = 0f;
                line.startColor = head;
                line.endColor = tail;
                float start = Mathf.Repeat(.93f - fieldAge * .6f + i / 3f, 1f);
                for (int j = 0; j < 18; j++)
                {
                    float t = j / 17f;
                    float radial = Mathf.Lerp(start, Mathf.Min(1f, start + .28f), t);
                    float angle = i * 2f * Mathf.PI / 3f + (1f - radial) * Mathf.PI * .5f;
                    line.SetPosition(j, center + Vector3.up * .006f + FieldRadius * radial *
                        new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
                }
            }
        }

        void EnsureVisuals()
        {
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) return;
                material = new Material(shader) { name = "Online Ao sphere and field" };
                material.color = new Color(.12f, .55f, 1f, .86f);
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", material.color);
                if (material.HasProperty("_Cull"))
                    material.SetInt("_Cull", (int)CullMode.Off);
            }
            if (sphere == null)
            {
                sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = "Online Ao orb (snapshot)";
                sphere.transform.SetParent(transform, false);
                sphere.transform.localScale = Vector3.one * .48f;
                var collider = sphere.GetComponent<Collider>();
                if (collider != null) Destroy(collider);
                sphere.GetComponent<Renderer>().sharedMaterial = material;
            }
            if (boundary == null)
            {
                boundary = MakeLine("Ao pull radius", Segments, true, .025f);
                for (int i = 0; i < inward.Length; i++)
                    inward[i] = MakeLine("Ao inward flow " + i, 18, false, .022f);
            }
        }

        LineRenderer MakeLine(string label, int vertices, bool loop, float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = vertices;
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        void UpdateVisibility()
        {
            if (sphere != null)
                sphere.SetActive(phase != 0);
            if (boundary != null)
                boundary.enabled = phase == 3 && remaining > 0f;
            foreach (var line in inward)
                if (line != null) line.enabled = phase == 3 && remaining > 0f;
        }

        void OnDestroy()
        {
            if (material != null)
                Destroy(material);
        }
    }
}
