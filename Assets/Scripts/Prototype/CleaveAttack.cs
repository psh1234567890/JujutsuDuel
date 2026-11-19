using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CursedEnergy))]
    public sealed class CleaveAttack : MonoBehaviour
    {
        [SerializeField] private CursedEnergy energy;
        [SerializeField] private PunchAttack punchAttack;
        [SerializeField, Min(1)] private int damage = 80;
        [SerializeField, Min(1)] private int energyCost = 25;
        [SerializeField, Min(0.01f)] private float windup = 0.18f;
        [SerializeField, Min(0.01f)] private float recovery = 0.45f;
        [SerializeField, Min(0f)] private float cooldown = 1f;
        [SerializeField] private Vector3 hitCenter = new Vector3(0f, 1.1f, 0.25f);
        [SerializeField, Min(0.01f)] private float hitRadius = 0.6f;
        [SerializeField, Min(0.01f)] private float maximumReach = 0.5f;

        private Health health;
        private float startedAt;
        private float nextAttackAt;
        private bool resolved;
        private AttackContext attack;

        public bool IsAttacking { get; private set; }

        internal float ApproachDistance(Health target)
        {
            if (!target.TryGetComponent(out CharacterController body)) return maximumReach;
            Bounds bounds = body.bounds;
            Vector3 outside = bounds.center + Vector3.right * (bounds.extents.x + 1f);
            float radius = body.ClosestPoint(outside).x - bounds.center.x;
            return maximumReach + radius;
        }

        private void Awake()
        {
            health = GetComponent<Health>();
        }

        private bool CanAct()
        {
            var life = GetComponent<CombatantDefeat>();
            return isActiveAndEnabled && health != null && health.isActiveAndEnabled
                && !health.IsDefeated && !health.IsDamageStopped && !health.ActionsLocked && (life == null || !life.IsStopped);
        }

        public bool TryCleave()
        {
            if (DuelTechniqueRecovery.BlocksInnate(this)) return false;
            var amplification = GetComponent<DomainAmplification>();
            if (!CanAct() || IsAttacking || Time.time < nextAttackAt || energy == null
                || (punchAttack != null && punchAttack.IsAttacking)
                || (amplification != null && amplification.RestrictsTechniques) || !energy.TrySpend(energyCost))
            {
                return false;
            }

            startedAt = Time.time;
            nextAttackAt = startedAt + cooldown;
            resolved = false;
            attack = AttackContext.Create(transform, AttackKind.Cleave, damage, transform.forward);
            IsAttacking = true;
            SukunaTechniqueVoice.Play(transform, AttackKind.Cleave);
            return true;
        }

        private void LateUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!IsAttacking)
            {
                return;
            }

            if (!CanAct())
            {
                IsAttacking = false;
                return;
            }

            float elapsed = Time.time - startedAt;
            if (!resolved && elapsed >= windup)
            {
                resolved = true;
                ResolveHit();
            }

            if (elapsed >= windup + recovery)
            {
                IsAttacking = false;
            }
        }

        internal event System.Action<Bounds, Vector3> Contact;

        private void ResolveHit()
        {
            Vector3 origin = transform.position + Vector3.up * hitCenter.y;
            Health nearest = null;
            Collider nearestCollider = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (var candidate in Physics.OverlapSphere(transform.TransformPoint(hitCenter), hitRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var target = candidate.GetComponentInParent<Health>();
                if (target == null || !target.isActiveAndEnabled || target.IsDefeated || target.IsDamageStopped
                    || target.transform.root == transform.root || target.IsFriendlySummonOf(transform))
                {
                    continue;
                }

                Vector3 offset = candidate.ClosestPoint(origin) - origin;
                float distance = offset.magnitude;
                Vector3 horizontal = Vector3.ProjectOnPlane(offset, Vector3.up);
                if (distance <= 0.001f || distance > maximumReach || distance >= nearestDistance
                    || horizontal.sqrMagnitude <= 0.001f || Vector3.Dot(horizontal.normalized, transform.forward) < 0.5f)
                {
                    continue;
                }

                bool blocked = false;
                foreach (var obstruction in Physics.RaycastAll(origin, offset.normalized, distance + 0.02f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (!obstruction.transform.IsChildOf(transform)
                        && obstruction.collider.GetComponentInParent<Health>() != target)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked)
                {
                    nearest = target;
                    nearestCollider = candidate;
                    nearestDistance = distance;
                }
            }

            if (nearest != null)
            {
                DamageResult result = nearest.ApplyDamage(attack.WithDirection(transform.forward));
                if (result.Applied)
                {
                    CleaveHitVisual.Show(nearest, nearestCollider, transform);
                    Contact?.Invoke(nearestCollider.bounds, nearest.transform.forward);
                }
            }
        }

        private void OnDisable()
        {
            IsAttacking = false;
            resolved = true;
            // Keep cooldown after cancelling; accepted attempts do not refund energy.
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f);
            Gizmos.DrawWireSphere(transform.TransformPoint(hitCenter), hitRadius);
        }
    }
}
