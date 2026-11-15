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
        internal GojoSpellChant Chant { get; set; }

        // Accepted actions only; observers do not own fusion, costs or flight timing.
        public event System.Action<SpellOrb> Fused;
        public event System.Action<SpellOrb> Launched;

        public SpellOrb ActiveOrb => orb;
        public SpellState State => orb == null ? SpellState.Empty
            : orb.IsLaunched ? SpellState.Flying : SpellState.Holding;

        public bool TryToggle(Vector3 aimPoint, bool spatialAim = false)
        {
            if (!isActiveAndEnabled || DuelTechniqueRecovery.BlocksInnate(this) || (punchAttack != null && punchAttack.IsAttacking))
            {
                return false;
            }

            if (State == SpellState.Holding)
            {
                if (Chant != null && !Chant.CanRelease(AttackKind.Murasaki)) return false;
                Vector3 direction = SpellOrb.DirectionTo(orb.transform.position, aimPoint, spatialAim, transform.forward);

                orb.Launch(direction, spatialAim);
                Launched?.Invoke(orb);
                return true;
            }

            if (State != SpellState.Empty || aoSpell == null || akaSpell == null
                || aoSpell == akaSpell || handAnchor == null || orbPrefab == null
                || Chant != null && !Chant.CanBegin(AttackKind.Murasaki)
                || !aoSpell.ReadyToRelease || !akaSpell.ReadyToRelease)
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
            Chant?.Begin(AttackKind.Murasaki);
            Fused?.Invoke(orb);
            return true;
        }

        internal void CancelHeld()
        {
            if (State != SpellState.Holding) return;
            orb.gameObject.SetActive(false);
            Destroy(orb.gameObject);
            orb = null;
            Chant?.Cancel(AttackKind.Murasaki);
        }

        private void OnDisable()
        {
            Chant?.Cancel(AttackKind.Murasaki);
            if (orb != null)
            {
                Destroy(orb.gameObject);
                orb = null;
            }
        }
    }
}
