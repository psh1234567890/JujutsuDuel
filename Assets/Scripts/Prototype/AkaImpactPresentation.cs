using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    // Current-scene opt-in. No static event, damage application, forces or hit prediction.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(210)]
    public sealed class AkaImpactPresentation : MonoBehaviour
    {
        public const int PoolCapacity = 3;
        public const int RingVertices = 32;
        public const int StreakVertices = 3;
        public HeldSpell source;
        public Material sharedFeedbackMaterial;
        public bool showImpacts;
        [Min(0.02f)] public float effectSeconds = 0.24f;

        private sealed class Slot
        {
            public LineRenderer ring, streak;
            public bool active;
            public float age;
            public Vector3 point, targetOrigin, pushDirection;
            public Quaternion ringRotation;
            public Health target;
            public bool knockbackAccepted;
        }
        private readonly Slot[] slots = new Slot[PoolCapacity];
        private GameObject ownedRoot;
        private SpellOrb tracked;
        private Slot last;
        private int next;

        public int TotalEffectsStarted { get; private set; }
        public SpellImpactResult LastImpact { get; private set; }
        public SpellOrb TrackedOrb => tracked;
        public LineRenderer LastShockRing => last != null ? last.ring : null;
        public LineRenderer LastDirectionStreak => last != null ? last.streak : null;
        public float LastEffectAge => last != null ? last.age : 0f;
        public int ActiveEffectCount
        {
            get { int count = 0; foreach (var slot in slots) if (slot != null && slot.active) count++; return count; }
        }
        public int GeneratedRendererCount
        {
            get
            {
                int count = 0;
                foreach (var slot in slots) if (slot != null) { if (slot.ring != null) count++; if (slot.streak != null) count++; }
                return count;
            }
        }

        private void OnEnable()
        {
            if (source != null) source.Created += OnCreated;
            Track(source != null && source.isActiveAndEnabled ? source.ActiveOrb : null);
        }

        private void OnCreated(SpellOrb orb) => Track(orb);

        private void Track(SpellOrb orb)
        {
            if (ReferenceEquals(tracked, orb)) return;
            // C# event access is safe after the native orb was destroyed. Do not
            // use Unity's fake-null equality to skip detaching its delegate.
            if (!ReferenceEquals(tracked, null)) tracked.HitApplied -= OnHit;
            tracked = orb;
            if (tracked != null) tracked.HitApplied += OnHit;
        }

        private void OnHit(SpellImpactResult hit)
        {
            if (source == null || hit.Damage.Attack.Kind != AttackKind.Aka || !hit.Damage.Applied
                || hit.Damage.Attack.Attacker != source.transform || hit.Damage.Target == null) return;
            if (PresentImpact(hit.Point, hit.Damage.Attack.Direction, hit.PushDirection,
                hit.Damage.Target, hit.KnockbackAccepted)) LastImpact = hit;
        }

        internal bool PresentImpact(Vector3 point, Vector3 direction, Vector3 pushDirection,
            Health target, bool knockbackAccepted)
        {
            if (!isActiveAndEnabled || !showImpacts || sharedFeedbackMaterial == null
                || PracticeSessionControls.IsSimulationPaused(this)) return false;
            if (ownedRoot == null)
            {
                ownedRoot = new GameObject("Aka impacts - presentation only");
                ownedRoot.transform.SetParent(transform, false);
            }
            var slot = slots[next];
            if (slot == null)
            {
                slot = new Slot
                {
                    ring = CreateLine("Aka shock ring " + next, RingVertices, true),
                    streak = CreateLine("Aka displacement streak " + next, StreakVertices, false)
                };
                slots[next] = slot;
            }
            next = (next + 1) % PoolCapacity;
            slot.active = true;
            slot.age = 0f;
            slot.point = point;
            slot.target = target;
            slot.targetOrigin = target != null ? target.transform.position : point;
            slot.pushDirection = pushDirection;
            slot.knockbackAccepted = knockbackAccepted;
            Vector3 normal = pushDirection.sqrMagnitude > 0.0001f ? pushDirection : direction;
            normal = Vector3.ProjectOnPlane(normal, Vector3.up);
            if (normal.sqrMagnitude < 0.0001f) normal = transform.forward;
            slot.ringRotation = Quaternion.LookRotation(normal, Vector3.up);
            slot.ring.enabled = true;
            slot.streak.enabled = false;
            last = slot;
            TotalEffectsStarted++;
            return true;
        }

        private LineRenderer CreateLine(string name, int vertices, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(ownedRoot.transform, false);
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = vertices;
            line.sharedMaterial = sharedFeedbackMaterial;
            line.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            line.numCornerVertices = line.numCapVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            line.enabled = false;
            return line;
        }

        private void LateUpdate()
        {
            Track(source != null && source.isActiveAndEnabled ? source.ActiveOrb : null);
            if (!showImpacts || sharedFeedbackMaterial == null) { ClearSlots(); return; }
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            float duration = float.IsNaN(effectSeconds) || float.IsInfinity(effectSeconds) ? 0.24f : Mathf.Max(0.02f, effectSeconds);
            foreach (var slot in slots)
            {
                if (slot == null || !slot.active) continue;
                slot.age += Time.deltaTime;
                if (slot.age >= duration)
                {
                    slot.active = false;
                    slot.ring.enabled = slot.streak.enabled = false;
                    continue;
                }
                float t = Mathf.Clamp01(slot.age / duration), fade = (1f - t) * (1f - t);
                float radius = Mathf.Lerp(0.08f, 0.65f, Mathf.SmoothStep(0f, 1f, t));
                Color tint = Color.Lerp(new Color(1f, 0.72f, 0.42f), new Color(1f, 0.08f, 0.045f), Mathf.Clamp01(t * 3f));
                tint.a = 0.95f * fade;
                slot.ring.startColor = slot.ring.endColor = tint;
                slot.ring.widthMultiplier = Mathf.Lerp(0.06f, 0.008f, t);
                for (int i = 0; i < RingVertices; i++)
                {
                    float angle = i * Mathf.PI * 2f / RingVertices;
                    slot.ring.SetPosition(i, slot.point + slot.ringRotation * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
                }
                // Never draw a predicted full knockback distance. The short streak
                // follows only measured target displacement after an accepted push.
                Vector3 delta = slot.target != null ? Vector3.ProjectOnPlane(slot.target.transform.position - slot.targetOrigin, Vector3.up) : Vector3.zero;
                float travel = delta.magnitude;
                bool streak = slot.knockbackAccepted && slot.target != null && !slot.target.IsDefeated
                    && travel > 0.01f && Vector3.Dot(delta, slot.pushDirection) > 0.005f;
                slot.streak.enabled = streak;
                if (!streak) continue;
                Vector3 head = slot.point + delta;
                Vector3 tail = head - delta.normalized * Mathf.Min(0.70f, travel);
                slot.streak.SetPosition(0, tail);
                slot.streak.SetPosition(1, Vector3.Lerp(tail, head, 0.65f));
                slot.streak.SetPosition(2, head);
                Color tailTint = tint; tailTint.a = 0f;
                slot.streak.startColor = tailTint; slot.streak.endColor = tint;
                slot.streak.widthMultiplier = 0.055f * (1f - t);
            }
        }

        private void ClearSlots()
        {
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                slot.active = false;
                if (slot.ring != null) slot.ring.enabled = false;
                if (slot.streak != null) slot.streak.enabled = false;
            }
        }

        private void OnDisable()
        {
            if (source != null) source.Created -= OnCreated;
            Track(null);
            ClearSlots();
        }

        private void OnDestroy()
        {
            if (ownedRoot != null) { ownedRoot.SetActive(false); Destroy(ownedRoot); }
        }
    }
}
