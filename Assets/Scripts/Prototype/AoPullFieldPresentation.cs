using System.Collections.Generic;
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

        private sealed class FieldView
        {
            internal LineRenderer Boundary;
            internal readonly LineRenderer[] Flows = new LineRenderer[FlowCount];
            internal SpellOrb Orb;
            internal float Age;

            internal void Hide()
            {
                Boundary.enabled = false;
                foreach (LineRenderer flow in Flows) flow.enabled = false;
                Orb = null;
                Age = 0f;
            }
        }

        private GameObject ownedRoot;
        private readonly List<FieldView> fields = new List<FieldView>();
        private readonly List<SpellOrb> visibleOrbs = new List<SpellOrb>();
        private FieldView lastField;
        private Health health;
        private CombatantDefeat life;

        public bool IsVisible => lastField != null;
        public float DisplayedRadius => ObservedOrb != null ? ObservedOrb.ConfiguredPullRadius : 0f;
        public Vector3 DisplayedCenter => ObservedOrb != null ? CenterOf(ObservedOrb) : Vector3.zero;
        public float DisplayAge => lastField?.Age ?? 0f;
        public SpellOrb ObservedOrb => lastField?.Orb;
        public LineRenderer Boundary => lastField?.Boundary ?? (fields.Count > 0 ? fields[0].Boundary : null);
        public int GeneratedRendererCount => fields.Count * (FlowCount + 1);

        private void Awake()
        {
            health = GetComponent<Health>();
            life = GetComponent<CombatantDefeat>();
        }

        private void LateUpdate()
        {
            bool stopped = (life != null && life.IsStopped) || (health != null && (health.IsDefeated || health.IsDamageStopped));
            if (!showField || stopped || source == null || !source.isActiveAndEnabled || sharedFeedbackMaterial == null)
            {
                Hide();
                return;
            }

            visibleOrbs.Clear();
            foreach (SpellOrb flight in source.AoFlights)
            {
                if (flight != null && flight.IsAvailable && flight.IsPersistent && flight.Owner == source.transform
                    && flight.PersistentSecondsRemaining > 0f && ValidPositive(flight.ConfiguredPullRadius)
                    && ValidPositive(flight.ConfiguredPullSpeed))
                    visibleOrbs.Add(flight);
            }

            lastField = null;
            foreach (FieldView view in fields)
                if (view.Orb != null && !visibleOrbs.Contains(view.Orb)) view.Hide();
                else if (view.Orb == null && view.Boundary.enabled) view.Hide();

            if (PracticeSessionControls.IsSimulationPaused(this))
            {
                if (visibleOrbs.Count > 0)
                    lastField = FindView(visibleOrbs[visibleOrbs.Count - 1]);
                return;
            }

            foreach (SpellOrb orb in visibleOrbs)
            {
                FieldView view = FindView(orb) ?? RentView(orb);
                DrawField(view);
                lastField = view;
            }
        }

        private Vector3 CenterOf(SpellOrb orb)
        {
            Vector3 position = orb.transform.position;
            return new Vector3(position.x, floorY, position.z);
        }

        private void DrawField(FieldView view)
        {
            SpellOrb orb = view.Orb;
            view.Age += Time.deltaTime;
            float radius = orb.ConfiguredPullRadius;
            Vector3 center = CenterOf(orb);
            float alpha = Mathf.SmoothStep(0f, 1f, view.Age / 0.12f) * Mathf.Clamp01(orb.PersistentSecondsRemaining / 0.25f);
            Color tint = new Color(0.12f, 0.62f, 1f, 0.42f * alpha);
            view.Boundary.startColor = view.Boundary.endColor = tint;
            view.Boundary.enabled = true;
            for (int i = 0; i < BoundaryVertices; i++)
            {
                float angle = i * 2f * Mathf.PI / BoundaryVertices;
                view.Boundary.SetPosition(i, center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
            }
            for (int i = 0; i < FlowCount; i++)
            {
                var flow = view.Flows[i];
                flow.enabled = true;
                Color headTint = tint; headTint.a = alpha * 0.72f;
                Color tailTint = tint; tailTint.a = 0f;
                flow.startColor = headTint;
                flow.endColor = tailTint;
                float head = Mathf.Repeat(0.93f - view.Age * 0.60f + i / (float)FlowCount, 1f);
                for (int j = 0; j < FlowVertices; j++)
                {
                    float t = j / (float)(FlowVertices - 1);
                    float radial = Mathf.Lerp(head, Mathf.Min(1f, head + 0.28f), t);
                    float angle = i * 2f * Mathf.PI / FlowCount + (1f - radial) * Mathf.PI * 0.5f;
                    flow.SetPosition(j, center + Vector3.up * 0.006f
                        + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (radius * radial));
                }
            }
        }

        private static bool ValidPositive(float value) => value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);

        private FieldView FindView(SpellOrb orb)
        {
            foreach (FieldView view in fields)
                if (view.Orb == orb) return view;
            return null;
        }

        private FieldView RentView(SpellOrb orb)
        {
            foreach (FieldView cached in fields)
            {
                if (cached.Orb != null) continue;
                cached.Orb = orb;
                return cached;
            }

            if (ownedRoot == null)
            {
                ownedRoot = new GameObject("Ao pull field - presentation only");
                ownedRoot.transform.SetParent(transform, false);
            }
            var view = new FieldView
            {
                Orb = orb,
                Boundary = CreateLine("Maximum pull reach", BoundaryVertices, true, 0.025f)
            };
            for (int i = 0; i < FlowCount; i++) view.Flows[i] = CreateLine("Inward flow " + i, FlowVertices, false, 0.022f);
            fields.Add(view);
            return view;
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
            foreach (FieldView view in fields) view.Hide();
            visibleOrbs.Clear();
            lastField = null;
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
