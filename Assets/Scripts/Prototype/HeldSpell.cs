using System.Collections.Generic;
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
        [SerializeField] private CursedEnergy energy;
        [SerializeField] private PunchAttack punchAttack;
        [SerializeField] private Transform handAnchor;
        [SerializeField] private SpellOrb orbPrefab;
        [SerializeField, Min(1)] private int creationCost = 25;
        [SerializeField] private MurasakiSpell fusionSpell;

        private SpellOrb orb;
        private readonly List<SpellOrb> aoFlights = new List<SpellOrb>();

        internal IReadOnlyList<SpellOrb> AoFlights => aoFlights;
        internal SpellOrb LatestLaunchedAo
        {
            get
            {
                for (int i = aoFlights.Count - 1; i >= 0; i--)
                    if (IsAvailable(aoFlights[i])) return aoFlights[i];
                return null;
            }
        }
        internal const float AkaFireDelay = .5f;
        private const float MinimumRange = 4f;
        private const float RangeStep = 2f;
        private float selectedRange = 20f;
        private double releasesAt;
        private Vector3 queuedAim;
        private bool queuedSpatialAim;

        internal int CreationCost => creationCost;
        public float SelectedRange => selectedRange;
        internal AttackKind Kind => orbPrefab != null ? orbPrefab.Kind : AttackKind.Unknown;
        internal GojoSpellChant Chant { get; set; }
        internal bool ReleasePending => releasesAt > 0d;
        internal bool ReadyToRelease => State == SpellState.Holding && !ReleasePending
            && (Chant == null || Chant.CanRelease(Kind));
        internal AkaAimStatus AkaStatus => Kind != AttackKind.Aka || State != SpellState.Holding
            || DuelTechniqueRecovery.BlocksInnate(this) ? AkaAimStatus.None
            : ReleasePending ? AkaAimStatus.Aiming : ReadyToRelease ? AkaAimStatus.Ready : AkaAimStatus.Chanting;

        internal void SetDuelCost()
        {
            if (orbPrefab == null) return;
            if (orbPrefab.Kind == AttackKind.Ao) creationCost = 5;
            else if (orbPrefab.Kind == AttackKind.Aka) creationCost = 10;
        }

        // A range change is allowed only while the chosen orb is held.
        public bool TryAdjustRange(int steps)
        {
            if (State != SpellState.Holding || ReleasePending || steps == 0 || orb == null)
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
        internal event System.Action<Vector3, bool> ReleaseQueued;
        public event System.Action<SpellOrb> Launched;

        private static bool IsAvailable(SpellOrb candidate) => candidate != null && candidate.IsAvailable;
        internal bool CanPrepare => State == SpellState.Empty || Kind == AttackKind.Ao && State != SpellState.Holding;
        public SpellOrb ActiveOrb => IsAvailable(orb) ? orb : LatestLaunchedAo;
        public SpellState State
        {
            get
            {
                SpellOrb active = ActiveOrb;
                return active == null ? SpellState.Empty : active.FlightState;
            }
        }

        public bool TryToggle(Vector3 aimPoint, bool spatialAim = false)
        {
            if (!isActiveAndEnabled || DuelTechniqueRecovery.BlocksInnate(this) || (punchAttack != null && punchAttack.IsAttacking)
                || (fusionSpell != null && fusionSpell.State != SpellState.Empty))
            {
                return false;
            }

            if (State == SpellState.Holding)
            {
                if (!ReadyToRelease) return false;
                if (Chant != null && Kind == AttackKind.Aka)
                {
                    queuedAim = aimPoint;
                    queuedSpatialAim = spatialAim;
                    releasesAt = Time.timeAsDouble + AkaFireDelay;
                    ReleaseQueued?.Invoke(queuedAim, queuedSpatialAim);
                }
                else Release(aimPoint, spatialAim);
                return true;
            }

            if (!CanPrepare || energy == null || handAnchor == null
                || orbPrefab == null || energy.CurrentEnergy < creationCost)
            {
                return false;
            }
            if (Chant != null && !Chant.CanBegin(Kind)) return Chant.TryQueueIngredient(this);
            if (!energy.TrySpend(creationCost)) return false;

            orb = Instantiate(orbPrefab, handAnchor, false);
            orb.transform.localPosition = Vector3.zero;
            orb.transform.localRotation = Quaternion.identity;
            orb.Initialize(transform);
            Chant?.Begin(Kind);
            Created?.Invoke(orb);
            return true;
        }

        private void Update()
        {
            aoFlights.RemoveAll(candidate => !IsAvailable(candidate));
            if (!ReleasePending || Time.timeAsDouble < releasesAt || PracticeSessionControls.IsSimulationPaused(this)) return;
            if (State != SpellState.Holding)
            {
                releasesAt = 0d;
                return;
            }
            if (DuelTechniqueRecovery.BlocksInnate(this) || !Chant.CanRelease(Kind))
            {
                ConsumeHeld();
                return;
            }
            releasesAt = 0d;
            Release(queuedAim, queuedSpatialAim);
        }

        private void Release(Vector3 aimPoint, bool spatialAim)
        {
            Vector3 direction = SpellOrb.DirectionTo(orb.transform.position, aimPoint, spatialAim, transform.forward);
            orb.Launch(direction, spatialAim, selectedRange);
            if (Kind == AttackKind.Ao && orb.IsLaunched && IsAvailable(orb)) aoFlights.Add(orb);
            Launched?.Invoke(orb);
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
            CancelPreparation();
        }

        private void CancelPreparation()
        {
            bool queued = ReleasePending;
            releasesAt = 0d;
            Chant?.Cancel(Kind, queued);
        }

        private void OnDisable()
        {
            CancelPreparation();
            if (orb != null && !aoFlights.Contains(orb)) Destroy(orb.gameObject);
            orb = null;
            foreach (SpellOrb flight in aoFlights)
            {
                if (flight == null) continue;
                flight.gameObject.SetActive(false);
                Destroy(flight.gameObject);
            }
            aoFlights.Clear();
        }
    }
}
