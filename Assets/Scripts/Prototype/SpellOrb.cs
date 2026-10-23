using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class SpellOrb : MonoBehaviour
    {
        [SerializeField, Min(1)] private int damage = 40;
        [SerializeField] private AttackKind attackKind;
        [SerializeField, Min(0.01f)] private float speed = 12f;
        [SerializeField, Min(0.01f)] private float maximumDistance = 20f;
        [SerializeField, Min(0.01f)] private float radius = 0.24f;
        [Tooltip("Time left at a flight impact. Zero preserves immediate removal for other spells.")]
        [SerializeField, Min(0f)] private float persistenceDuration;
        [Tooltip("Horizontal pull range while persistent. Zero disables attraction.")]
        [SerializeField, Min(0f)] private float pullRadius;
        [Tooltip("Maximum horizontal pull speed in metres per second.")]
        [SerializeField, Min(0f)] private float pullSpeed;
        [Tooltip("Horizontal push distance on accepted damage. Zero disables knockback.")]
        [SerializeField, Min(0f)] private float knockbackDistance;
        [SerializeField, Min(0f)] private float knockbackDuration;

        private readonly HashSet<Health> pulledTargets = new HashSet<Health>();
        private Transform owner;
        private Vector3 direction;
        private float distanceRemaining;
        private bool finished;
        private float persistentUntil;
        private AttackContext attack;

        public bool IsLaunched { get; private set; }
        public bool IsPersistent { get; private set; }

        public void Initialize(Transform ownerTransform)
        {
            owner = ownerTransform;
        }

        public void Launch(Vector3 launchDirection)
        {
            if (IsLaunched || finished || owner == null)
            {
                return;
            }

            launchDirection.y = 0f;

            if (launchDirection.sqrMagnitude < 0.001f)
            {
                return;
            }

            direction = launchDirection.normalized;
            attack = AttackContext.Create(owner, attackKind, damage, direction);
            distanceRemaining = maximumDistance;
            IsLaunched = true;
            transform.SetParent(null, true);
            transform.rotation = Quaternion.LookRotation(direction);

            // A hand extending through a wall must not launch on its far side.
            Vector3 bodyOrigin = new Vector3(owner.position.x, transform.position.y, owner.position.z);
            Vector3 handOffset = transform.position - bodyOrigin;

            if (TryOverlap(bodyOrigin, out Collider bodyBlocker)
                || TrySweep(bodyOrigin, handOffset.normalized, handOffset.magnitude,
                    out bodyBlocker, out _))
            {
                // A blocked launch is not a valid field placement beyond the blocker.
                Impact(bodyBlocker, false);
                return;
            }

            if (TryOverlap(transform.position, out Collider initialHit))
            {
                Impact(initialHit);
            }
        }

        private void Update()
        {
            // The flight and its one impact are finished, but an Ao field still has a lifetime.
            if (IsPersistent)
            {
                if (Time.time >= persistentUntil)
                {
                    IsPersistent = false;
                    Destroy(gameObject);
                }

                return;
            }

            if (!IsLaunched || finished || Time.deltaTime <= 0f)
            {
                return;
            }

            if (TryOverlap(transform.position, out Collider overlapping))
            {
                Impact(overlapping);
                return;
            }

            float distance = Mathf.Min(speed * Time.deltaTime, distanceRemaining);

            if (TrySweep(transform.position, direction, distance, out Collider hit, out float hitDistance))
            {
                // Stop the sphere's center at contact, not at the beginning of this frame.
                transform.position += direction * hitDistance;
                Impact(hit);
                return;
            }

            transform.position += direction * distance;
            distanceRemaining -= distance;

            if (distanceRemaining <= 0f)
            {
                finished = true;
                Destroy(gameObject);
            }
        }

        private void FixedUpdate()
        {
            if (!IsPersistent || Time.time >= persistentUntil || pullRadius <= 0f || pullSpeed <= 0f
                || owner == null || !owner.gameObject.activeInHierarchy)
            {
                return;
            }

            pulledTargets.Clear();
            float step = pullSpeed * Mathf.Min(Time.fixedDeltaTime, persistentUntil - Time.time);

            foreach (Collider candidate in Physics.OverlapSphere(transform.position, pullRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var target = candidate.GetComponentInParent<Health>();

                if (target == null || !target.isActiveAndEnabled || target.IsDefeated
                    || BelongsToOwner(candidate) || !pulledTargets.Add(target))
                {
                    continue;
                }

                var controller = target.GetComponent<CharacterController>();
                Vector3 center = controller != null && controller.enabled
                    ? controller.bounds.center : target.transform.position + Vector3.up;
                Vector3 offset = transform.position - center;
                offset.y = 0f;
                float distance = offset.magnitude;

                if (distance <= 0.001f || distance > pullRadius || !HasPullSight(target, center))
                {
                    continue;
                }

                Vector3 displacement = offset / distance * Mathf.Min(step, distance);

                var motion = target.GetComponent<CombatMotion>();
                if (motion != null)
                {
                    motion.QueuePull(displacement);
                }
                else
                {
                    CombatMotion.Move(target, displacement);
                }
            }
        }

        private bool HasPullSight(Health target, Vector3 targetCenter)
        {
            Vector3 offset = transform.position - targetCenter;
            foreach (RaycastHit hit in Physics.RaycastAll(targetCenter, offset.normalized,
                offset.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!BelongsToOwner(hit.collider) && !hit.transform.IsChildOf(target.transform)
                    && hit.collider.GetComponentInParent<Health>() == null)
                {
                    return false;
                }
            }

            return true;
        }

        private bool BelongsToOwner(Collider candidate)
        {
            return owner != null && candidate.transform.IsChildOf(owner);
        }

        private bool TryOverlap(Vector3 position, out Collider result)
        {
            result = null;

            foreach (Collider candidate in Physics.OverlapSphere(position, radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (BelongsToOwner(candidate))
                {
                    continue;
                }

                // If a wall and a target overlap, the wall blocks damage.
                if (candidate.GetComponentInParent<Health>() == null)
                {
                    result = candidate;
                    return true;
                }

                result = candidate;
            }

            return result != null;
        }

        private bool TrySweep(Vector3 origin, Vector3 castDirection, float distance,
            out Collider result, out float hitDistance)
        {
            result = null;
            hitDistance = 0f;

            if (distance <= 0f)
            {
                return false;
            }

            float closest = float.PositiveInfinity;

            foreach (RaycastHit hit in Physics.SphereCastAll(origin, radius, castDirection, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!BelongsToOwner(hit.collider) && hit.distance < closest)
                {
                    closest = hit.distance;
                    result = hit.collider;
                    hitDistance = hit.distance;
                }
            }

            return result != null;
        }

        private void Impact(Collider collider, bool allowPersistence = true)
        {
            if (finished)
            {
                return;
            }

            finished = true;

            if (allowPersistence && persistenceDuration > 0f)
            {
                IsPersistent = true;
                persistentUntil = Time.time + persistenceDuration;
            }

            var target = collider.GetComponentInParent<Health>();

            if (target != null)
            {
                DamageResult result = target.ApplyDamage(attack);
                if (result.Applied && target != null && !target.IsDefeated
                    && knockbackDistance > 0f && knockbackDuration > 0f)
                {
                    Vector3 pushDirection = owner == null ? direction
                        : Vector3.ProjectOnPlane(target.transform.position - owner.position, Vector3.up);
                    if (pushDirection.sqrMagnitude < 0.001f)
                    {
                        pushDirection = direction;
                    }

                    var motion = target.GetComponent<CombatMotion>();
                    if (motion != null)
                    {
                        motion.TryKnockback(pushDirection, knockbackDistance, knockbackDuration);
                    }
                }
            }

            if (!IsPersistent)
            {
                Destroy(gameObject);
            }
        }
    }
}
