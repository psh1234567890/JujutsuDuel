using JujutsuDuel.Prototype;
using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.NgoPrototype
{
    /// <summary>
    /// Presentation-only client orb. Copies only the original prefab's Visual child,
    /// NEVER the SpellOrb gameplay component or its collision/physics scripts.
    /// The server remains the sole authority for flight, impact and pull.
    /// </summary>
    internal sealed class DuelNgoOrbProxy
    {
        private const int CircleSegments = 48;

        private readonly GameObject root;
        private readonly Transform visual;
        private readonly Vector3 baseScale;
        private readonly TrailRenderer trail;
        private readonly LineRenderer launchRing;
        private readonly LineRenderer pullBoundary;
        private readonly float pullRadius;
        private readonly float releasedScale;
        private byte previousPhase;
        private float phaseStartedAt;

        internal DuelNgoOrbProxy(SpellOrb originalPrefab, string label, Color fallbackTint, bool showPullField)
        {
            root = new GameObject("NGO Visual - " + label);
            root.SetActive(false);

            Transform originalVisual = originalPrefab != null ? originalPrefab.transform.Find("Visual") : null;
            GameObject cloned;
            if (originalVisual != null)
            {
                cloned = Object.Instantiate(originalVisual.gameObject, root.transform, false);
                cloned.name = "Original " + label + " visual";
            }
            else
            {
                cloned = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                cloned.name = label + " fallback visual";
                cloned.transform.SetParent(root.transform, false);
                cloned.transform.localScale = Vector3.one * 0.45f;
                Collider collider = cloned.GetComponent<Collider>();
                if (collider != null) Object.Destroy(collider);
                Renderer fallbackRenderer = cloned.GetComponent<Renderer>();
                if (fallbackRenderer != null) fallbackRenderer.material.color = fallbackTint;
            }

            // Never let a copied visual participate in hit detection.
            foreach (Collider collider in cloned.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            visual = cloned.transform;
            baseScale = visual.localScale;
            releasedScale = originalPrefab != null ? originalPrefab.ReleasedVisualScale : 1f;

            Renderer renderer = cloned.GetComponentInChildren<Renderer>(true);
            Material material = renderer != null ? renderer.sharedMaterial : null;
            SpellVisualFeedback feedback = originalPrefab != null
                ? originalPrefab.GetComponent<SpellVisualFeedback>() : null;
            Material effectMaterial = feedback != null && feedback.PresentationMaterial != null
                ? feedback.PresentationMaterial : material;

            Color tint = fallbackTint;
            if (material != null)
            {
                if (material.HasProperty("_BaseColor")) tint = material.GetColor("_BaseColor");
                else if (material.HasProperty("_Color")) tint = material.GetColor("_Color");
            }
            tint.a = 1f;

            var trailObject = new GameObject("Flight trail");
            trailObject.transform.SetParent(root.transform, false);
            trail = trailObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = effectMaterial;
            trail.time = 0.14f;
            trail.minVertexDistance = 0.1f;
            trail.startWidth = 0.16f;
            trail.endWidth = 0f;
            trail.alignment = LineAlignment.View;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            var trailGradient = new Gradient();
            trailGradient.SetKeys(
                new[] { new GradientColorKey(tint, 0f), new GradientColorKey(tint, 1f) },
                new[] {
                    new GradientAlphaKey(0.65f, 0f),
                    new GradientAlphaKey(0.35f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                });
            trail.colorGradient = trailGradient;
            trail.enabled = false;
            trail.emitting = false;

            launchRing = MakeLine("Launch ring", 24, effectMaterial, tint, false);
            launchRing.transform.SetParent(root.transform, false);
            launchRing.useWorldSpace = false;
            launchRing.loop = true;
            for (int i = 0; i < 24; ++i)
            {
                float radians = i * Mathf.PI * 2f / 24;
                launchRing.SetPosition(i, new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f));
            }
            launchRing.widthMultiplier = 0.012f;

            pullRadius = showPullField && originalPrefab != null
                ? originalPrefab.ConfiguredPullRadius : 0f;
            if (pullRadius > 0f)
            {
                pullBoundary = MakeLine("Ao pull boundary", CircleSegments, effectMaterial,
                    new Color(0.12f, 0.62f, 1f, 0.42f), true);
                pullBoundary.loop = true;
                pullBoundary.widthMultiplier = 0.025f;
            }
        }

        private static LineRenderer MakeLine(string name, int segments, Material material, Color tint,
            bool worldSpace)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = worldSpace;
            line.positionCount = segments;
            line.startColor = line.endColor = tint;
            line.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            line.numCapVertices = 0;
            line.numCornerVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        internal void Render(byte phase, Vector3 networkPosition, Transform heldAnchor = null, float heldScale = 1f)
        {
            if (root == null) return;
            if (phase == (byte)SpellState.Empty)
            {
                if (root.transform.parent != null) root.transform.SetParent(null, true);
                root.SetActive(false);
                if (pullBoundary != null) pullBoundary.enabled = false;
                previousPhase = phase;
                return;
            }

            if (!root.activeSelf)
            {
                root.transform.position = networkPosition;
                root.SetActive(true);
            }
            if (phase != previousPhase)
            {
                phaseStartedAt = Time.time;
                trail.Clear();
                previousPhase = phase;
            }

            bool attached = phase == (byte)SpellState.Holding && heldAnchor != null;
            if (attached)
            {
                if (root.transform.parent != heldAnchor) root.transform.SetParent(heldAnchor, false);
                root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            else
            {
                if (root.transform.parent != null) root.transform.SetParent(null, true);
                // Smooth network snapshots from the last displayed position after release.
                float smoothing = 1f - Mathf.Exp(-18f * Time.deltaTime);
                root.transform.position = Vector3.Distance(root.transform.position, networkPosition) > 5f
                    ? networkPosition : Vector3.Lerp(root.transform.position, networkPosition, smoothing);
            }

            float elapsed = Time.time - phaseStartedAt;
            bool flying = phase == (byte)SpellState.Flying;
            trail.enabled = flying;
            trail.emitting = flying;

            bool ringVisible = flying && elapsed < 0.12f;
            launchRing.enabled = ringVisible;
            if (ringVisible)
            {
                float progress = Mathf.Clamp01(elapsed / 0.12f);
                launchRing.transform.localScale = Vector3.one * Mathf.Lerp(.25f, .50f, progress);
                launchRing.widthMultiplier = 0.012f * (1f - progress);
            }

            float pulse = 1f + Mathf.Sin(elapsed * (flying ? 32f : 18f)) * 0.035f;
            visual.localScale = baseScale * pulse * (phase == (byte)SpellState.Holding ? heldScale : releasedScale);

            if (pullBoundary == null) return;
            bool field = phase == (byte)SpellState.Persistent;
            pullBoundary.enabled = field;
            if (!field) return;

            Color color = new Color(0.12f, 0.62f, 1f,
                0.42f * Mathf.SmoothStep(0f, 1f, elapsed / 0.12f));
            pullBoundary.startColor = pullBoundary.endColor = color;
            Vector3 center = root.transform.position;
            center.y = 0.035f;
            for (int i = 0; i < CircleSegments; ++i)
            {
                float radians = i * Mathf.PI * 2f / CircleSegments;
                pullBoundary.SetPosition(i,
                    center + new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * pullRadius);
            }
        }

        internal void Dispose()
        {
            if (root != null) Object.Destroy(root);
            if (pullBoundary != null) Object.Destroy(pullBoundary.gameObject);
        }
    }
}