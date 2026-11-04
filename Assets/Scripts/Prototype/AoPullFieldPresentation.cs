using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    // Maximum horizontal reach, NOT a guarantee of pull through walls or on every target.
    // Scene opt-in only. Never owns damage, physics, field lifetime or fusion contact range.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class AoPullFieldPresentation : MonoBehaviour
    {
        public const int BoundaryVertices = 64;
        public const int FlowCount = 3;
        public const int FlowVertices = 18;

        public HeldSpell source;
        public Material sharedFeedbackMaterial;
        public bool showField;
        [Tooltip("Flat arena floor plane, separate from the orb's height.")]
        public float floorY = 0.035f;

        private GameObject ownedRoot;
        private LineRenderer boundary;
        private readonly LineRenderer[] flows = new LineRenderer[FlowCount];
        private SpellOrb tracked;
        private Health health;
        private CombatantDefeat life;
        private float age;

        public bool IsVisible { get; private set; }
        public float DisplayedRadius { get; private set; }
        public Vector3 DisplayedCenter { get; private set; }
        public float DisplayAge => age;
        public SpellOrb ObservedOrb => tracked;
        public LineRenderer Boundary => boundary;
        public int GeneratedRendererCount
        {
            get
            {
                int count = boundary != null ? 1 : 0;
                for (int i = 0; i < flows.Length; i++) if (flows[i] != null) count++;
                return count;
            }
        }

        private void Awake()
        {
            health = GetComponent<Health>();
            life = GetComponent<CombatantDefeat>();
        }

        private void LateUpdate()
        {
            SpellOrb candidate = source != null ? source.ActiveOrb : null;
            bool stopped = (life != null && life.IsStopped) || (health != null && (health.IsDefeated || health.IsDamageStopped));
            if (!showField || stopped || source == null || !source.isActiveAndEnabled || candidate == null
                || !candidate.IsAvailable || !candidate.IsPersistent || candidate.Owner != source.transform
                || candidate.PersistentSecondsRemaining <= 0f || sharedFeedbackMaterial == null
                || !ValidPositive(candidate.ConfiguredPullRadius) || !ValidPositive(candidate.ConfiguredPullSpeed))
            {
                Hide();
                return;
            }
            // State invalidation still hides above, but valid paused geometry is left untouched.
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (tracked != candidate) { tracked = candidate; age = 0f; }
            age += Time.deltaTime;
            EnsureRenderers();
            DisplayedRadius = candidate.ConfiguredPullRadius;
            DisplayedCenter = new Vector3(candidate.transform.position.x, floorY, candidate.transform.position.z);
            float alpha = Mathf.SmoothStep(0f, 1f, age / 0.12f) * Mathf.Clamp01(candidate.PersistentSecondsRemaining / 0.25f);
            Color tint = new Color(0.12f, 0.62f, 1f, 0.42f * alpha);
            boundary.startColor = boundary.endColor = tint;
            boundary.enabled = true;
            for (int i = 0; i < BoundaryVertices; i++)
            {
                float angle = i * Mathf.PI * 2f / BoundaryVertices;
                boundary.SetPosition(i, DisplayedCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * DisplayedRadius);
            }
            for (int i = 0; i < FlowCount; i++)
            {
                var flow = flows[i];
                flow.enabled = true;
                Color headTint = tint; headTint.a = alpha * 0.72f;
                Color tailTint = tint; tailTint.a = 0f;
                flow.startColor = headTint; flow.endColor = tailTint;
                float head = Mathf.Repeat(0.93f - age * 0.60f + i / (float)FlowCount, 1f);
                for (int j = 0; j < FlowVertices; j++)
                {
                    float t = j / (float)(FlowVertices - 1);
                    float radial = Mathf.Lerp(head, Mathf.Min(1f, head + 0.28f), t);
                    float angle = i * Mathf.PI * 2f / FlowCount + (1f - radial) * Mathf.PI * 0.5f;
                    flow.SetPosition(j, DisplayedCenter + Vector3.up * 0.006f
                        + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (DisplayedRadius * radial));
                }
            }
            IsVisible = true;
        }

        private static bool ValidPositive(float value) => value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);

        private void EnsureRenderers()
        {
            if (ownedRoot == null)
            {
                ownedRoot = new GameObject("Ao pull field - presentation only");
                ownedRoot.transform.SetParent(transform, false);
            }
            if (boundary == null) boundary = CreateLine("Maximum pull reach", BoundaryVertices, true, 0.025f);
            for (int i = 0; i < FlowCount; i++)
                if (flows[i] == null) flows[i] = CreateLine("Inward flow " + i, FlowVertices, false, 0.022f);
        }

        private LineRenderer CreateLine(string name, int vertices, bool loop, float width)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(ownedRoot.transform, false);
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = vertices;
            line.sharedMaterial = sharedFeedbackMaterial;
            line.widthMultiplier = width;
            line.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            line.numCapVertices = line.numCornerVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            line.enabled = false;
            return line;
        }

        private void Hide()
        {
            if (boundary != null) boundary.enabled = false;
            for (int i = 0; i < flows.Length; i++) if (flows[i] != null) flows[i].enabled = false;
            tracked = null;
            age = 0f;
            IsVisible = false;
            DisplayedRadius = 0f;
            DisplayedCenter = Vector3.zero;
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (ownedRoot != null)
            {
                ownedRoot.SetActive(false);
                Destroy(ownedRoot);
            }
        }
    }
}
