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
        [SerializeField, Min(0.01f)] private float maximumReach = 0.5f;

        private Health health;
        private float casterRadius;
        private float startedAt;
        private float nextAttackAt;
        private bool resolved;
        private AttackContext attack;

        public bool IsAttacking { get; private set; }
        internal int EnergyCost => energyCost;
        internal float CooldownRemaining => Mathf.Max(0f, nextAttackAt - Time.time);

        internal float ApproachDistance(Health target)
        {
            return maximumReach + casterRadius
                + (target.TryGetComponent(out CharacterController body) ? WorldRadius(body) : 0f);
        }

        private static float WorldRadius(CharacterController body)
        {
            Vector3 scale = body.transform.lossyScale;
            return body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        }

        private static Vector3 ContactPoint(Collider candidate, Vector3 origin)
        {
            if (candidate is not CharacterController body) return candidate.ClosestPoint(origin);
            Bounds bounds = body.bounds;
            float radius = WorldRadius(body);
            float halfAxis = Mathf.Max(0f, bounds.extents.y - radius);
            Vector3 axis = bounds.center;
            axis.y += Mathf.Clamp(origin.y - axis.y, -halfAxis, halfAxis);
            return axis + Vector3.ClampMagnitude(origin - axis, radius);
        }

        private void Awake()
        {
            casterRadius = TryGetComponent(out CharacterController body) ? WorldRadius(body) : 0f;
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
            foreach (var candidate in Physics.OverlapSphere(origin, maximumReach + casterRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var target = candidate.GetComponentInParent<Health>();
                if (target == null || !target.isActiveAndEnabled || target.IsDefeated || target.IsDamageStopped
                    || target.transform.root == transform.root || target.IsFriendlySummonOf(transform))
                {
                    continue;
                }

                Vector3 offset = ContactPoint(candidate, origin) - origin;
                float distance = offset.magnitude;
                Vector3 horizontal = Vector3.ProjectOnPlane(candidate.bounds.center - origin, Vector3.up);
                if (distance > maximumReach + casterRadius || distance >= nearestDistance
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
            float radius = TryGetComponent(out CharacterController body) ? WorldRadius(body) : 0f;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * hitCenter.y, maximumReach + radius);
        }
    }
}
