using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class SpellOrb : MonoBehaviour
    {
        [SerializeField, Min(1)] private int damage = 40;
        [SerializeField, Min(0.01f)] private float speed = 12f;
        [SerializeField, Min(0.01f)] private float maximumDistance = 20f;
        [SerializeField, Min(0.01f)] private float radius = 0.24f;

        private Transform owner;
        private Vector3 direction;
        private float distanceRemaining;
        private bool finished;

        public bool IsLaunched { get; private set; }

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
            distanceRemaining = maximumDistance;
            IsLaunched = true;
            transform.SetParent(null, true);
            transform.rotation = Quaternion.LookRotation(direction);

            // A hand extending through a wall must not launch on its far side.
            Vector3 bodyOrigin = new Vector3(owner.position.x, transform.position.y, owner.position.z);
            Vector3 handOffset = transform.position - bodyOrigin;

            if (TryOverlap(bodyOrigin, out Collider bodyBlocker)
                || TrySweep(bodyOrigin, handOffset.normalized, handOffset.magnitude, out bodyBlocker))
            {
                Impact(bodyBlocker);
                return;
            }

            if (TryOverlap(transform.position, out Collider initialHit))
            {
                Impact(initialHit);
            }
        }

        private void Update()
        {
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

            if (TrySweep(transform.position, direction, distance, out Collider hit))
            {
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
                if (candidate.GetComponentInParent<DummyHitReaction>() == null)
                {
                    result = candidate;
                    return true;
                }

                result = candidate;
            }

            return result != null;
        }

        private bool TrySweep(Vector3 origin, Vector3 castDirection, float distance, out Collider result)
        {
            result = null;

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
                }
            }

            return result != null;
        }

        private void Impact(Collider collider)
        {
            if (finished)
            {
                return;
            }

            finished = true;
            var target = collider.GetComponentInParent<DummyHitReaction>();

            if (target != null)
            {
                target.ReceiveHit(damage, direction);
            }

            Destroy(gameObject);
        }
    }
}
