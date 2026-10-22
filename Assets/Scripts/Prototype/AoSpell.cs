using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum AoState
    {
        Empty,
        Holding,
        Flying
    }

    [DisallowMultipleComponent]
    public sealed class AoSpell : MonoBehaviour
    {
        [SerializeField] private CursedEnergy energy;
        [SerializeField] private PunchAttack punchAttack;
        [SerializeField] private Transform handAnchor;
        [SerializeField] private AoOrb orbPrefab;
        [SerializeField, Min(1)] private int creationCost = 25;

        private AoOrb orb;

        public AoOrb ActiveOrb => orb;
        public AoState State => orb == null ? AoState.Empty
            : orb.IsLaunched ? AoState.Flying : AoState.Holding;

        public bool TryToggle(Vector3 aimPoint)
        {
            if (!isActiveAndEnabled || (punchAttack != null && punchAttack.IsAttacking))
            {
                return false;
            }

            if (State == AoState.Holding)
            {
                Vector3 direction = aimPoint - orb.transform.position;
                direction.y = 0f;

                if (direction.sqrMagnitude < 0.01f)
                {
                    direction = transform.forward;
                }

                // Launch the held instance, without creating another orb or charging again.
                orb.Launch(direction);
                return true;
            }

            if (State == AoState.Flying || energy == null || handAnchor == null
                || orbPrefab == null || !energy.TrySpend(creationCost))
            {
                return false;
            }

            orb = Instantiate(orbPrefab, handAnchor, false);
            orb.transform.localPosition = Vector3.zero;
            orb.transform.localRotation = Quaternion.identity;
            orb.Initialize(transform);
            return true;
        }

        private void OnDisable()
        {
            if (orb != null)
            {
                Destroy(orb.gameObject);
                orb = null;
            }
        }
    }
}
