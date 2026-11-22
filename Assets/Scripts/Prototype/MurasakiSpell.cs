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
        private double releaseAt;
        private Vector3 launchAim;
        private bool launchSpatially;
        internal const float AimSeconds = .34f;
        internal bool ReleasePending => releaseAt > 0d;
        internal bool ReadyToRelease => State == SpellState.Holding && !ReleasePending
            && (Chant == null || Chant.CanRelease(AttackKind.Murasaki));
        internal GojoSpellChant Chant { get; set; }

        // Accepted actions only; observers do not own fusion, costs or flight timing.
        public event System.Action<SpellOrb> Fused;
        public event System.Action<SpellOrb> Launched;
        internal event System.Action<Vector3, bool> ReleaseQueued;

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
                if (ReleasePending || Chant != null && !Chant.CanRelease(AttackKind.Murasaki)) return false;
                launchAim = aimPoint;
                launchSpatially = spatialAim;
                if (Chant == null) Release();
                else
                {
                    releaseAt = Time.timeAsDouble + AimSeconds;
                    ReleaseQueued?.Invoke(aimPoint, spatialAim);
                }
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

        private void Update()
        {
            if (!ReleasePending || PracticeSessionControls.IsSimulationPaused(this)) return;
            if (State != SpellState.Holding || DuelTechniqueRecovery.BlocksInnate(this) ||
                !Chant.CanRelease(AttackKind.Murasaki))
            {
                CancelHeld();
                return;
            }
            if (Time.timeAsDouble >= releaseAt) Release();
        }

        private void Release()
        {
            releaseAt = 0d;
            Vector3 direction = SpellOrb.DirectionTo(orb.transform.position, launchAim, launchSpatially, transform.forward);
            orb.Launch(direction, launchSpatially);
            Launched?.Invoke(orb);
        }

        internal void CancelHeld()
        {
            bool queued = ReleasePending;
            releaseAt = 0d;
            if (State == SpellState.Holding)
            {
                orb.gameObject.SetActive(false);
                Destroy(orb.gameObject);
                orb = null;
            }
            Chant?.Cancel(AttackKind.Murasaki, queued);
        }

        private void OnDisable()
        {
            CancelHeld();
            if (orb != null)
            {
                Destroy(orb.gameObject);
                orb = null;
            }
        }
    }
}
