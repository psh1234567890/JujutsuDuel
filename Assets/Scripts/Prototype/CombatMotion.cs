using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    [DefaultExecutionOrder(100)]
    public sealed class CombatMotion : MonoBehaviour
    {
        private const float BlackFlashDistance = 1.5f; // Half the duel Aka orb's 3 m push.
        private const float BlackFlashDuration = 0.2f;
        private Health health;
        private Vector3 pendingPull;
        private Vector3 knockbackVelocity;
        private float knockbackRemaining;
        private bool lockMovementDuringKnockback;

        public bool IsKnockedBack => knockbackRemaining > 0f;
        internal bool BlocksMovement => IsKnockedBack && lockMovementDuringKnockback;

        private void Awake()
        {
            health = GetComponent<Health>();
            health.Damaged += OnDamaged;
        }

        private void OnDamaged(DamageResult result)
        {
            AttackContext attack = result.Attack;
            if (attack.Kind != AttackKind.BlackFlash) return;
            Vector3 direction = attack.Attacker != null
                ? Vector3.ProjectOnPlane(transform.position - attack.Attacker.position, Vector3.up)
                : attack.Direction;
            if (direction.sqrMagnitude < .001f) direction = attack.Direction;
            if (!TryKnockback(direction, BlackFlashDistance, BlackFlashDuration)) return;
            lockMovementDuringKnockback = true;
            GetComponent<PlayerMotor>()?.CancelDash();
            if (TryGetComponent(out PunchAttack punch) && punch.IsAttacking) punch.CancelAttack();
        }

        public bool TryKnockback(Vector3 direction, float distance, float duration)
        {
            direction.y = 0f;
            if (!CanMove() || direction.sqrMagnitude < 0.001f || !(distance > 0f)
                || !(duration > 0f) || float.IsInfinity(distance) || float.IsInfinity(duration))
            {
                return false;
            }

            // A new accepted hit replaces the remaining burst; it does not stack distances.
            knockbackVelocity = direction.normalized * (distance / duration);
            knockbackRemaining = duration;
            lockMovementDuringKnockback = false;
            return true;
        }

        internal void QueuePull(Vector3 displacement)
        {
            if (CanMove() && !health.CastingDomain)
            {
                displacement.y = 0f;
                pendingPull += displacement;
            }
        }

        private bool CanMove()
        {
            if (!isActiveAndEnabled || health == null || !health.isActiveAndEnabled || health.IsDefeated)
            {
                return false;
            }

            var controller = GetComponent<CharacterController>();
            if (controller != null)
            {
                return controller.enabled;
            }

            var body = GetComponent<Rigidbody>();
            return body != null && body.isKinematic && body.detectCollisions;
        }

        private void FixedUpdate()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!CanMove())
            {
                ResetMotion();
                return;
            }

            Vector3 displacement = health.CastingDomain ? Vector3.zero : pendingPull;
            pendingPull = Vector3.zero;
            if (IsKnockedBack)
            {
                float step = Mathf.Min(Time.fixedDeltaTime, knockbackRemaining);
                displacement += knockbackVelocity * step;
                knockbackRemaining = Mathf.Max(0f, knockbackRemaining - step);
            }

            // Ao fields queue first; apply attraction and knockback in one collision-aware move.
            if (Move(health, displacement))
            {
                knockbackRemaining = 0f;
            }
        }

        // Retains movement for existing pull targets that have not opted into timed knockback.
        internal static bool Move(Health target, Vector3 displacement)
        {
            displacement.y = 0f;
            float travel = displacement.magnitude;
            if (travel <= 0.00001f)
            {
                return false;
            }

            var controller = target.GetComponent<CharacterController>();
            if (controller != null)
            {
                return !controller.enabled
                    || (controller.Move(displacement) & CollisionFlags.Sides) != 0;
            }

            var body = target.GetComponent<Rigidbody>();
            if (body == null || !body.isKinematic || !body.detectCollisions)
            {
                return true;
            }

            bool blocked = false;
            if (body.SweepTest(displacement.normalized, out RaycastHit hit, travel + 0.01f,
                QueryTriggerInteraction.Ignore))
            {
                float allowed = Mathf.Max(0f, hit.distance - 0.01f);
                blocked = allowed < travel;
                travel = Mathf.Min(travel, allowed);
            }

            body.MovePosition(body.position + displacement.normalized * travel);
            return blocked;
        }

        private void ResetMotion()
        {
            pendingPull = Vector3.zero;
            knockbackVelocity = Vector3.zero;
            knockbackRemaining = 0f;
        }

        private void OnDisable()
        {
            ResetMotion();
        }

        private void OnDestroy()
        {
            if (health != null) health.Damaged -= OnDamaged;
        }
    }
}
