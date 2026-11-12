using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    // Opt-in presentation for the hand-fused projectile, not RemoteMurasaki's area attack.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(220)]
    public sealed class MurasakiImpactPresentation : MonoBehaviour
    {
        public const int PoolCapacity = 3, RingVertices = 32, CoreVertices = 12;
        public MurasakiSpell source;
        public Material sharedFeedbackMaterial;
        public bool showImpacts;
        [Min(0.02f)] public float hitSeconds = 0.32f;
        [Min(0.02f)] public float dissolveSeconds = 0.18f;

        private sealed class Slot
        {
            public LineRenderer first, second, core;
            public bool active, hit;
            public float age;
            public Vector3 point;
            public Quaternion facing;
        }
        private readonly Slot[] slots = new Slot[PoolCapacity];
        private GameObject ownedRoot;
        private SpellOrb tracked;
        private Slot last;
        private int next;
        public int TotalHitsStarted { get; private set; }
        public int TotalDissolvesStarted { get; private set; }
        public SpellFlightResolution LastResolution { get; private set; }
        public SpellOrb TrackedOrb => tracked;
        public LineRenderer LastPrimaryRing => last != null ? last.first : null;
        public LineRenderer LastSecondaryRing => last != null ? last.second : null;
        public LineRenderer LastCore => last != null ? last.core : null;
        public float LastEffectAge => last != null ? last.age : 0f;
        public bool LastWasHit => last != null && last.hit;
        public int ActiveEffectCount
        {
            get { int count = 0; foreach (var slot in slots) if (slot != null && slot.active) count++; return count; }
        }
        public int GeneratedRendererCount
        {
            get
            {
                int count = 0;
                foreach (var slot in slots) if (slot != null)
                { if (slot.first != null) count++; if (slot.second != null) count++; if (slot.core != null) count++; }
                return count;
            }
        }
        private void OnEnable()
        {
            if (source != null) source.Fused += OnFused;
            Track(source != null && source.isActiveAndEnabled ? source.ActiveOrb : null);
        }
        private void OnFused(SpellOrb orb) => Track(orb);
        private void Track(SpellOrb orb)
        {
            if (ReferenceEquals(tracked, orb)) return;
            if (!ReferenceEquals(tracked, null))
            {
                tracked.HitApplied -= OnHit;
                tracked.FlightResolved -= OnResolved;
            }
            tracked = orb;
            if (tracked != null)
            {
                tracked.HitApplied += OnHit;
                tracked.FlightResolved += OnResolved;
            }
        }
        private void OnHit(SpellImpactResult hit) => ShowResolution(new SpellFlightResolution(
            hit.Damage.Attack, hit.Point, hit.Damage, SpellFlightEndReason.Collision));

        private void OnResolved(SpellFlightResolution result)
        {
            if (!result.Damage.Applied) ShowResolution(result);
        }

        private void ShowResolution(SpellFlightResolution result)
        {
            if (source == null || result.Attack.Kind != AttackKind.Murasaki
                || result.Attack.Attacker != source.transform) return;
            if (PresentResolution(result.Point, result.Attack.Direction, result.Damage.Applied))
                LastResolution = result;
        }

        internal bool PresentResolution(Vector3 point, Vector3 direction, bool hit)
        {
            if (!isActiveAndEnabled || !showImpacts || sharedFeedbackMaterial == null
                || PracticeSessionControls.IsSimulationPaused(this)) return false;
            if (ownedRoot == null)
            {
                ownedRoot = new GameObject("Murasaki resolutions - presentation only");
                ownedRoot.transform.SetParent(transform, false);
            }
            var slot = slots[next];
            if (slot == null)
            {
                slot = new Slot {
                    first = CreateLine("Murasaki primary ring " + next, RingVertices, true),
                    second = CreateLine("Murasaki crossed ring " + next, RingVertices, true),
                    core = CreateLine("Murasaki fading core " + next, CoreVertices, false)
                };
                slots[next] = slot;
            }
            next = (next + 1) % PoolCapacity;
            slot.hit = hit;
            slot.active = true; slot.age = 0f; slot.point = point;
            Vector3 normal = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (normal.sqrMagnitude < 0.0001f) normal = transform.forward;
            slot.facing = Quaternion.LookRotation(normal, Vector3.up);
            slot.first.enabled = slot.core.enabled = true;
            slot.second.enabled = slot.hit;
            last = slot;
            if (slot.hit) TotalHitsStarted++; else TotalDissolvesStarted++;
            return true;
        }
        private LineRenderer CreateLine(string name, int vertices, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(ownedRoot.transform, false);
            line.useWorldSpace = true; line.loop = loop; line.positionCount = vertices;
            line.sharedMaterial = sharedFeedbackMaterial;
            line.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            line.numCornerVertices = line.numCapVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off; line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            line.enabled = false;
            return line;
        }
        private static float Duration(float value, float fallback)
        { return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Max(0.02f, value); }
        private void LateUpdate()
        {
            Track(source != null && source.isActiveAndEnabled ? source.ActiveOrb : null);
            if (!showImpacts || sharedFeedbackMaterial == null) { ClearSlots(); return; }
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            foreach (var slot in slots)
            {
                if (slot == null || !slot.active) continue;
                slot.age += Time.deltaTime;
                float duration = slot.hit ? Duration(hitSeconds, 0.32f) : Duration(dissolveSeconds, 0.18f);
                if (slot.age >= duration)
                {
                    slot.active = false;
                    slot.first.enabled = slot.second.enabled = slot.core.enabled = false;
                    continue;
                }
                float t = Mathf.Clamp01(slot.age / duration), fade = (1f - t) * (1f - t);
                float radius = slot.hit ? Mathf.Lerp(0.14f, 1.05f, Mathf.SmoothStep(0f, 1f, t))
                    : Mathf.Lerp(0.40f, 0.025f, Mathf.SmoothStep(0f, 1f, t));
                Color tint = Color.Lerp(new Color(0.90f, 0.64f, 1f), new Color(0.62f, 0.12f, 1f), Mathf.Clamp01(t * 3f));
                tint.a = (slot.hit ? 0.95f : 0.42f) * fade;
                slot.first.startColor = slot.first.endColor = tint;
                Color crossed = tint; crossed.a *= 0.65f;
                slot.second.startColor = slot.second.endColor = crossed;
                slot.first.widthMultiplier = (slot.hit ? 0.075f : 0.035f) * (1f - t);
                slot.second.widthMultiplier = 0.045f * (1f - t);
                Quaternion cross = slot.facing * Quaternion.Euler(65f, 35f, 0f);
                for (int i = 0; i < RingVertices; i++)
                {
                    float angle = i * Mathf.PI * 2f / RingVertices;
                    Vector3 p = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
                    slot.first.SetPosition(i, slot.point + slot.facing * p);
                    if (slot.hit) slot.second.SetPosition(i, slot.point + cross * (p * 0.78f));
                }
                Color core = Color.Lerp(Color.white, tint, Mathf.Clamp01(t * 2.5f));
                core.a = (slot.hit ? 0.95f : 0.30f) * fade;
                slot.core.startColor = slot.core.endColor = core;
                slot.core.widthMultiplier = (slot.hit ? 0.085f : 0.025f) * (1f - t);
                float size = (slot.hit ? 0.34f : 0.16f) * (1f - t);
                for (int i = 0; i < CoreVertices; i++)
                {
                    Vector3 axis = i / 4 == 0 ? Vector3.right : i / 4 == 1 ? Vector3.up : Vector3.forward;
                    Vector3 p = i % 2 == 0 ? Vector3.zero : axis * (i % 4 == 1 ? size : -size);
                    slot.core.SetPosition(i, slot.point + slot.facing * p);
                }
            }
        }
        private void ClearSlots()
        {
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                slot.active = false;
                if (slot.first != null) slot.first.enabled = false;
                if (slot.second != null) slot.second.enabled = false;
                if (slot.core != null) slot.core.enabled = false;
            }
        }
        private void OnDisable()
        {
            if (source != null) source.Fused -= OnFused;
            Track(null); ClearSlots();
        }
        private void OnDestroy()
        { if (ownedRoot != null) { ownedRoot.SetActive(false); Destroy(ownedRoot); } }
    }
}
