using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum SpellState
    {
        Empty,
        Holding,
        Flying,
        Persistent
    }

    // One component per hand; Ao and Aka keep independent instances and costs.
    public sealed class HeldSpell : MonoBehaviour
    {
        internal const float AkaPreparationSeconds = 0.6f;

        [SerializeField] private CursedEnergy energy;
        [SerializeField] private PunchAttack punchAttack;
        [SerializeField] private Transform handAnchor;
        [SerializeField] private SpellOrb orbPrefab;
        [SerializeField, Min(1)] private int creationCost = 25;
        [SerializeField] private MurasakiSpell fusionSpell;

        private SpellOrb orb;
        private Health health;
        private CombatMotion motion;
        private float readyAt;
        private const float MinimumRange = 4f;
        private const float RangeStep = 2f;
        private float selectedRange = 12f;

        public float SelectedRange => selectedRange;
        internal float PreparationSeconds { get; private set; }
        internal bool ReadyToRelease => State == SpellState.Holding && Time.time >= readyAt;

        internal void SetDuelCost()
        {
            if (orbPrefab == null) return;
            if (orbPrefab.Kind == AttackKind.Ao) creationCost = 5;
            else if (orbPrefab.Kind == AttackKind.Aka) creationCost = 10;
        }

        internal void SetPreparation(float seconds)
        {
            PreparationSeconds = seconds;
            health = GetComponent<Health>();
            motion = GetComponent<CombatMotion>();
        }

        private bool PreparationInterrupted => (health != null && (health.ActionsLocked || health.IsDefeated))
            || (motion != null && motion.IsKnockedBack);

        private void Update()
        {
            if (PreparationSeconds > 0f && State == SpellState.Holding && !ReadyToRelease && PreparationInterrupted)
            {
                ConsumeHeld();
                PreparationCancelled?.Invoke();
            }
        }

        // A range change is allowed only while the chosen orb is held.
        public bool TryAdjustRange(int steps)
        {
            if (State != SpellState.Holding || steps == 0 || orb == null)
            {
                return false;
            }

            float maximum = Mathf.Max(MinimumRange, orb.MaximumDistance);
            float next = Mathf.Clamp(selectedRange + steps * RangeStep, MinimumRange, maximum);
            if (Mathf.Approximately(next, selectedRange))
            {
                return false;
            }

            selectedRange = next;
            return true;
        }

        // Accepted-action notifications only. Observers never own costs, spawning
        // or hit timing.
        public event System.Action<SpellOrb> Created;
        public event System.Action<SpellOrb> Launched;
        internal event System.Action PreparationCancelled;

        public SpellOrb ActiveOrb => orb != null && orb.IsAvailable ? orb : null;
        public SpellState State => ActiveOrb == null ? SpellState.Empty
            : orb.IsPersistent ? SpellState.Persistent
            : orb.IsLaunched ? SpellState.Flying : SpellState.Holding;

        public bool TryToggle(Vector3 aimPoint, bool spatialAim = false)
        {
            if (!isActiveAndEnabled || DuelTechniqueRecovery.BlocksInnate(this) || (punchAttack != null && punchAttack.IsAttacking)
                || (PreparationSeconds > 0f && PreparationInterrupted)
                || (fusionSpell != null && fusionSpell.State != SpellState.Empty))
            {
                return false;
            }

            if (State == SpellState.Holding)
            {
                if (!ReadyToRelease) return false;
                Vector3 direction = SpellOrb.DirectionTo(orb.transform.position, aimPoint, spatialAim, transform.forward);

                // Launch the held instance, without creating another orb or charging again.
                orb.Launch(direction, spatialAim, selectedRange);
                Launched?.Invoke(orb);
                return true;
            }

            if (State != SpellState.Empty || energy == null || handAnchor == null
                || orbPrefab == null || !energy.TrySpend(creationCost))
            {
                return false;
            }

            orb = Instantiate(orbPrefab, handAnchor, false);
            orb.transform.localPosition = Vector3.zero;
            orb.transform.localRotation = Quaternion.identity;
            orb.Initialize(transform);
            readyAt = Time.time + PreparationSeconds;
            Created?.Invoke(orb);
            return true;
        }

        internal void ConsumeHeld()
        {
            if (State != SpellState.Holding)
            {
                return;
            }

            // Destroy is deferred; hide/disable immediately so a consumed orb cannot linger.
            orb.gameObject.SetActive(false);
            Destroy(orb.gameObject);
            orb = null;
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
