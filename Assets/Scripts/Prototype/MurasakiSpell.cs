using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class MurasakiSpell : MonoBehaviour
    {
        [SerializeField] private HeldSpell aoSpell;
        [SerializeField] private HeldSpell akaSpell;
        [SerializeField] private PunchAttack punchAttack;
        [SerializeField] private Transform handAnchor;
        [SerializeField] private SpellOrb orbPrefab;

        private SpellOrb orb;

        // Accepted actions only; observers do not own fusion, costs or flight timing.
        public event System.Action<SpellOrb> Fused;
        public event System.Action<SpellOrb> Launched;

        public SpellOrb ActiveOrb => orb;
        public SpellState State => orb == null ? SpellState.Empty
            : orb.IsLaunched ? SpellState.Flying : SpellState.Holding;

        public bool TryToggle(Vector3 aimPoint, bool spatialAim = false)
        {
            if (!isActiveAndEnabled || (punchAttack != null && punchAttack.IsAttacking))
            {
                return false;
            }

            if (State == SpellState.Holding)
            {
                Vector3 direction = aimPoint - orb.transform.position;
                if (!spatialAim) direction.y = 0f;

                if (direction.sqrMagnitude < 0.01f)
                {
                    direction = transform.forward;
                }

                orb.Launch(direction, spatialAim);
                Launched?.Invoke(orb);
                return true;
            }

            if (State != SpellState.Empty || aoSpell == null || akaSpell == null
                || aoSpell == akaSpell || handAnchor == null || orbPrefab == null
                || aoSpell.State != SpellState.Holding || akaSpell.State != SpellState.Holding)
            {
                return false;
            }

            // Prototype: the two paid ingredients are the entire fusion cost.
            // Create the result first, then retire both ingredients in this same call.
            orb = Instantiate(orbPrefab, handAnchor, false);
            orb.transform.localPosition = Vector3.zero;
            orb.transform.localRotation = Quaternion.identity;
            orb.Initialize(transform);
            aoSpell.ConsumeHeld();
            akaSpell.ConsumeHeld();
            Fused?.Invoke(orb);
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
