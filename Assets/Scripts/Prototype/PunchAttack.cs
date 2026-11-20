using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class PunchAttack : MonoBehaviour
    {
        [SerializeField] private Transform fist;
        [SerializeField, Min(0.01f)] private float windup = 0.12f;
        [SerializeField, Min(0.01f)] private float recovery = 0.30f;
        [SerializeField] private Vector3 hitCenter = new Vector3(0f, 1.1f, 0.95f);
        [SerializeField, Min(0.01f)] private float hitRadius = 0.55f;
        [SerializeField, Min(1)] private int damage = 20;
        [SerializeField] private CursedEnergy energy;
        [SerializeField, Min(1)] private int empoweredCost = 20;
        [SerializeField, Min(1)] private int empoweredDamage = 35;
        [SerializeField] private HeldSpell aoSpell;
        [SerializeField] private HeldSpell akaSpell;
        [SerializeField] private MurasakiSpell murasakiSpell;
        [SerializeField] private CleaveAttack cleaveAttack;

        private readonly HashSet<Health> struckTargets = new HashSet<Health>();
        private Vector3 fistRestPosition;
        private float startedAt;
        private bool hitResolved;
        private float activeWindup, activeRecovery;
        private bool activeKick;
        private const float KickFootRadius = .30f;
        private AttackContext attack;
        private BlackFlashPunch blackFlash;
        private Renderer fistRenderer;
        private MaterialPropertyBlock originalFistProperties;
        private MaterialPropertyBlock empoweredFistProperties;

        public bool IsAttacking { get; private set; }
        public bool IsEmpowered { get; private set; }
        // A combo may continue only after natural completion, never cancellation.
        public bool LastAttackCompleted { get; private set; }
        // Read-only presentation timing. Hit resolution remains owned by this component.
        public float WindupDuration => IsAttacking ? activeWindup : windup;
        public float RecoveryDuration => IsAttacking ? activeRecovery : recovery;
        public float AttackElapsed => IsAttacking ? Mathf.Max(0f, Time.time - startedAt) : 0f;
        public bool HasResolvedImpact => hitResolved;
        internal float ImpactGrace { get; set; }
        internal event System.Action<AttackKind> ImpactApplied;

        private void Awake()
        {
            blackFlash = GetComponent<BlackFlashPunch>();
            if (fist != null)
            {
                fistRestPosition = fist.localPosition;
                fistRenderer = fist.GetComponent<Renderer>();

                if (fistRenderer != null)
                {
                    originalFistProperties = new MaterialPropertyBlock();
                    empoweredFistProperties = new MaterialPropertyBlock();
                    fistRenderer.GetPropertyBlock(originalFistProperties);
                    fistRenderer.GetPropertyBlock(empoweredFistProperties);
                    empoweredFistProperties.SetColor("_BaseColor", new Color(1f, 0.65f, 0.12f));
                }
            }
        }

        // Input and future controllers request a punch; this component owns its timing.
        public bool TryPunch(bool empowered = false)
        {
            return TryPunchTimed(empowered, windup, recovery);
        }

        // Optional per-start timing; does not change serialized legacy defaults,
        // damage, cost, blocking rules, range, wall checks or attack identity.
        public bool TryPunchTimed(bool empowered, float preparation, float returnTime)
            => TryStrike(empowered, preparation, returnTime, empowered ? empoweredDamage : damage, false);

        internal bool TryDuelStrike(float preparation, float returnTime, int strikeDamage, bool kick)
            => TryStrike(false, preparation, returnTime, strikeDamage, kick);

        private bool TryStrike(bool empowered, float preparation, float returnTime, int strikeDamage, bool kick)
        {
            if (float.IsNaN(preparation) || float.IsInfinity(preparation) || preparation < 0.01f
                || float.IsNaN(returnTime) || float.IsInfinity(returnTime) || returnTime < 0.01f) return false;
            if (!isActiveAndEnabled || IsAttacking || (cleaveAttack != null && cleaveAttack.IsAttacking)
                || (TryGetComponent(out Health actor) && actor.ActionsLocked)
                || (aoSpell != null && aoSpell.State == SpellState.Holding)
                || (akaSpell != null && akaSpell.State == SpellState.Holding)
                || (murasakiSpell != null && murasakiSpell.State == SpellState.Holding))
            {
                return false;
            }

            // Prototype rule: spend once on an accepted start, including misses.
            if (empowered && (energy == null || !energy.TrySpend(empoweredCost)))
            {
                return false;
            }

            IsEmpowered = empowered;
            LastAttackCompleted = false;
            activeWindup = preparation;
            activeRecovery = returnTime;
            activeKick = kick;
            attack = AttackContext.Create(transform,
                empowered ? AttackKind.EmpoweredPunch : AttackKind.BasicPunch,
                strikeDamage, transform.forward);
            IsAttacking = true;
            startedAt = Time.time;
            hitResolved = false;
            if (blackFlash != null) blackFlash.BeginPunch(attack.AttackId);

            if (fistRenderer != null)
            {
                fistRenderer.SetPropertyBlock(empowered
                    ? empoweredFistProperties : originalFistProperties);
            }

            return true;
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!IsAttacking)
            {
                return;
            }

            float elapsed = Time.time - startedAt;

            if (!hitResolved && elapsed >= activeWindup + ImpactGrace)
            {
                hitResolved = true;
                ResolveHit();
            }

            float extension = elapsed <= activeWindup
                ? elapsed / activeWindup
                : 1f - (elapsed - activeWindup) / activeRecovery;

            if (fist != null)
            {
                Vector3 extendedPosition = new Vector3(0.18f, hitCenter.y, hitCenter.z + 0.15f);
                fist.localPosition = Vector3.Lerp(fistRestPosition, extendedPosition,
                    Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(extension)));
            }

            if (hitResolved && elapsed >= activeWindup + activeRecovery)
            {
                IsAttacking = false;
                IsEmpowered = false;
                LastAttackCompleted = true;
                if (blackFlash != null) blackFlash.CancelPunch();
                RestoreFist();
            }
        }

        private void ResolveHit()
        {
            // Aiming can change during windup; the hit uses the current facing as before.
            attack = attack.WithDirection(transform.forward);
            if (blackFlash != null) attack = blackFlash.EnhanceImpact(attack);
            Vector3 origin = transform.position + Vector3.up * hitCenter.y;
            var colliders = FindHitColliders();
            struckTargets.Clear();
            bool applied = false;

            foreach (Collider candidate in colliders)
            {
                Health target = candidate.GetComponentInParent<Health>();

                if (target == null || !target.isActiveAndEnabled
                    || target.transform.root == transform.root || target.IsFriendlySummonOf(transform) || struckTargets.Contains(target))
                {
                    continue;
                }

                Vector3 toTarget = candidate.ClosestPoint(origin) - origin;

                if (Vector3.Dot(toTarget, transform.forward) <= 0f)
                {
                    continue;
                }

                // A wall or another solid object between the body and target blocks the punch.
                if (Physics.Raycast(origin, toTarget.normalized, out RaycastHit obstruction,
                    toTarget.magnitude + 0.02f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)
                    && obstruction.collider.GetComponentInParent<Health>() != target)
                {
                    continue;
                }

                struckTargets.Add(target);
                DamageResult result = target.ApplyDamage(attack);
                applied |= result.Applied;
                if (blackFlash != null) blackFlash.ConfirmImpact(result);
            }
            if (applied) ImpactApplied?.Invoke(attack.Kind);
        }

        private IEnumerable<Collider> FindHitColliders()
        {
            Vector3 center = transform.TransformPoint(hitCenter + (activeKick ? Vector3.forward * .30f : Vector3.zero));
            var frontal = Physics.OverlapSphere(center, hitRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (!activeKick) return frontal;

            foreach (var motion in GetComponentsInChildren<GojoTwoHitMotion>())
            {
                if (!motion.TrySampleKickContact(out Vector3 heel, out Vector3 toe)) continue;
                var contacts = new List<Collider>(frontal);
                contacts.AddRange(Physics.OverlapCapsule(heel, toe, KickFootRadius,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
                return contacts;
            }
            return frontal;
        }

        private void OnDisable()
        {
            CancelAttack();
        }

        public void CancelAttack()
        {
            if (blackFlash != null) blackFlash.CancelPunch();
            IsAttacking = false;
            IsEmpowered = false;
            LastAttackCompleted = false;
            RestoreFist();
        }

        private void RestoreFist()
        {

            if (fist != null)
            {
                fist.localPosition = fistRestPosition;
            }

            if (fistRenderer != null && originalFistProperties != null)
            {
                fistRenderer.SetPropertyBlock(originalFistProperties);
            }
        }

        private void OnDrawGizmosSelected()
        {
            // Editor-only range guide; the game view never renders a hitbox.
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            Gizmos.DrawWireSphere(transform.TransformPoint(hitCenter), hitRadius);
        }
    }
}
