using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    // Presentation only: never changes the orb root, collision, damage or lifetime.
    // Installed explicitly on Ao/Aka/Murasaki prefabs; never on invisible Dismantle.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpellOrb))]
    [DefaultExecutionOrder(190)]
    public sealed class SpellVisualFeedback : MonoBehaviour
    {
        public const int MaximumTrailVertices = 32;
        private const int RingVertices = 24;

        [SerializeField] private Material feedbackMaterial;
        [SerializeField, Range(0.12f, 0.18f)] private float trailSeconds = 0.14f;
        [SerializeField, Min(0.01f)] private float trailWidth = 0.16f;
        [SerializeField, Range(0f, 0.06f)] private float pulseAmount = 0.035f;
        [SerializeField, Range(0.08f, 0.2f)] private float launchRingSeconds = 0.12f;

        private SpellOrb orb;
        private Transform visual;
        private Vector3 unpulsedScale;
        private TrailRenderer flightTrail;
        private LineRenderer launchRing;
        private bool launched, ownsScale;
        private float launchedAt, visualRadius;
        private Color feedbackColor;

        public bool IsFlightTrailActive => flightTrail != null && flightTrail.enabled && flightTrail.emitting;
        public bool IsLaunchRingActive => launchRing != null && launchRing.enabled;
        public int FlightTrailVertexCount => flightTrail != null ? flightTrail.positionCount : 0;
        public float TrailDuration => trailSeconds;
        public bool UsesDedicatedFeedbackMaterial => feedbackMaterial != null && flightTrail != null
            && flightTrail.sharedMaterial == feedbackMaterial && launchRing != null && launchRing.sharedMaterial == feedbackMaterial;
        public Material PresentationMaterial => flightTrail != null ? flightTrail.sharedMaterial : feedbackMaterial;

        private void Awake()
        {
            orb = GetComponent<SpellOrb>();
            visual = transform.Find("Visual");
            var source = visual != null ? visual.GetComponent<Renderer>() : null;
            if (source == null || source.sharedMaterial == null)
            {
                enabled = false;
                return;
            }

            // The sphere keeps its original shared material. Only trail/ring use the
            // dedicated transparent material, with their hue supplied by vertex colors.
            Material effectMaterial = feedbackMaterial != null ? feedbackMaterial : source.sharedMaterial;
            feedbackColor = source.sharedMaterial.HasProperty("_BaseColor") ? source.sharedMaterial.GetColor("_BaseColor")
                : source.sharedMaterial.HasProperty("_Color") ? source.sharedMaterial.GetColor("_Color") : Color.white;
            feedbackColor.a = 1f;

            var trailObject = new GameObject("Spell flight trail - presentation only");
            trailObject.transform.SetParent(transform, false);
            flightTrail = trailObject.AddComponent<TrailRenderer>();
            flightTrail.sharedMaterial = effectMaterial;
            var trailGradient = new Gradient();
            trailGradient.SetKeys(new[]
            {
                new GradientColorKey(feedbackColor, 0f), new GradientColorKey(feedbackColor, 1f)
            }, new[]
            {
                new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0.35f, 0.4f), new GradientAlphaKey(0f, 1f)
            });
            flightTrail.colorGradient = trailGradient;
            flightTrail.time = Mathf.Clamp(trailSeconds, 0.12f, 0.18f);
            flightTrail.minVertexDistance = 0.10f;
            flightTrail.startWidth = trailWidth;
            flightTrail.endWidth = 0f;
            flightTrail.numCornerVertices = 0;
            flightTrail.numCapVertices = 0;
            flightTrail.alignment = LineAlignment.View;
            flightTrail.textureMode = LineTextureMode.Stretch;
            flightTrail.autodestruct = false;
            ConfigureRenderer(flightTrail);
            flightTrail.emitting = false;
            flightTrail.enabled = false;
            flightTrail.Clear();

            var ringObject = new GameObject("Spell launch ring - presentation only");
            ringObject.transform.SetParent(transform, false);
            launchRing = ringObject.AddComponent<LineRenderer>();
            launchRing.sharedMaterial = effectMaterial;
            Color ringColor = feedbackColor; ringColor.a = 0.65f;
            launchRing.startColor = launchRing.endColor = ringColor;
            launchRing.useWorldSpace = false;
            launchRing.loop = true;
            launchRing.positionCount = RingVertices;
            launchRing.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            launchRing.widthMultiplier = 0.012f;
            launchRing.numCornerVertices = 0;
            launchRing.numCapVertices = 0;
            var points = new Vector3[RingVertices];
            for (int i = 0; i < RingVertices; i++)
            {
                float angle = i * Mathf.PI * 2f / RingVertices;
                points[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            }
            launchRing.SetPositions(points);
            ConfigureRenderer(launchRing);
            launchRing.enabled = false;
        }

        private static void ConfigureRenderer(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private void OnEnable()
        {
            launched = false;
            ownsScale = false;
            ResetTrail();
            if (launchRing != null) launchRing.enabled = false;
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (orb == null || visual == null || flightTrail == null) return;
            if (!orb.IsAvailable || !orb.IsLaunched)
            {
                ResetTrail();
                if (launchRing != null) launchRing.enabled = false;
                RestoreVisualScale();
                launched = false;
                return;
            }

            if (!launched)
            {
                // GojoSpellHands (order 180) restored full launch size before we read it.
                unpulsedScale = visual.localScale;
                visualRadius = Mathf.Max(unpulsedScale.x, unpulsedScale.y, unpulsedScale.z) * .5f * orb.ReleasedVisualScale;
                ownsScale = true;
                launched = true;
                launchedAt = Time.time;
                flightTrail.Clear();
            }

            bool flying = !orb.IsPersistent;
            flightTrail.enabled = flying;
            flightTrail.emitting = flying;
            if (!flying) flightTrail.Clear();
            else if (flightTrail.positionCount > MaximumTrailVertices)
            {
                // Defensive bound for abnormal speed/frame pacing, never a growing history.
                flightTrail.Clear();
                flightTrail.AddPosition(transform.position);
            }

            float elapsed = Time.time - launchedAt;
            float pulse = 1f + Mathf.Sin(elapsed * (flying ? 32f : 18f)) * pulseAmount;
            visual.localScale = unpulsedScale * pulse * orb.ReleasedVisualScale;
            bool showRing = flying && elapsed < launchRingSeconds;
            launchRing.enabled = showRing;
            if (showRing)
            {
                float progress = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, launchRingSeconds));
                float radius = visualRadius * Mathf.Lerp(0.8f, 1.8f, progress);
                launchRing.transform.localScale = Vector3.one * radius;
                // Width is kept in world units rather than being scaled with the radius.
                launchRing.widthMultiplier = 0.012f * (1f - progress);
                Color tint = feedbackColor; tint.a = 0.65f * (1f - progress);
                launchRing.startColor = launchRing.endColor = tint;
            }
        }

        private void ResetTrail()
        {
            if (flightTrail == null) return;
            if (!flightTrail.emitting && !flightTrail.enabled && flightTrail.positionCount == 0) return;
            flightTrail.emitting = false;
            flightTrail.enabled = false;
            flightTrail.Clear();
        }

        private void RestoreVisualScale()
        {
            if (ownsScale && visual != null) visual.localScale = unpulsedScale;
            ownsScale = false;
        }

        private void OnDisable()
        {
            ResetTrail();
            if (launchRing != null) launchRing.enabled = false;
            RestoreVisualScale();
            launched = false;
        }

        private void OnDestroy()
        {
            // Also clean up if only this presentation component is removed at runtime.
            if (flightTrail != null) Destroy(flightTrail.gameObject);
            if (launchRing != null) Destroy(launchRing.gameObject);
        }
    }
}
