using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CursedEnergy))]
    [DefaultExecutionOrder(-50)]
    public sealed class DomainAmplification : MonoBehaviour
    {
        [SerializeField] private CursedEnergy energy;
        [SerializeField] private LineRenderer indicator;
        [SerializeField, Min(1)] private int costPerTick = 2;
        [SerializeField, Min(0.01f)] private float tickInterval = 0.2f;
        [SerializeField, Min(0.01f)] private float contactRange = 1.8f;

        private Health health;
        private DuelDefenseVisual visual;
        private bool active;
        private double paidUntil;

        // An unpaid interval never grants bypass, even before this frame's Update.
        public bool IsActive => active && CanAct() && Time.timeAsDouble < paidUntil;
        internal int ActivationCost => Mathf.Max(1, costPerTick);
        public bool RestrictsTechniques => active && CanAct();

        private void Awake()
        {
            health = GetComponent<Health>();
            if (energy == null)
            {
                energy = GetComponent<CursedEnergy>();
            }

            ShowIndicator(false);
        }

        private bool CanAct()
        {
            var life = GetComponent<CombatantDefeat>();
            return isActiveAndEnabled && health != null && health.isActiveAndEnabled
                && !health.IsDefeated && !health.IsDamageStopped && energy != null && energy.isActiveAndEnabled
                && (life == null || !life.IsStopped);
        }

        public bool TryToggle()
        {
            if (!CanAct())
            {
                Deactivate();
                return false;
            }

            if (active)
            {
                Deactivate();
                return true;
            }

            var cleave = GetComponent<CleaveAttack>();
            var dismantle = GetComponent<DismantleAttack>();
            if ((cleave != null && cleave.IsAttacking) || (dismantle != null && dismantle.HasActiveShots)
                || !energy.TrySpend(Mathf.Max(1, costPerTick)))
            {
                return false;
            }

            active = true;
            paidUntil = Time.timeAsDouble + Mathf.Max(0.01f, tickInterval);
            ShowIndicator(true);
            return true;
        }

        public bool CanBypassInfinity(Transform target)
        {
            return target != null && IsActive
                && (target.position - transform.position).sqrMagnitude <= contactRange * contactRange;
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!active)
            {
                return;
            }

            if (!CanAct())
            {
                Deactivate();
                return;
            }

            double now = Time.timeAsDouble;
            if (now < paidUntil)
            {
                return;
            }

            float interval = Mathf.Max(0.01f, tickInterval);
            int cost = Mathf.Max(1, costPerTick);
            int dueTicks = 1 + (int)System.Math.Floor((now - paidUntil) / interval);
            int payableTicks = Mathf.Min(dueTicks, energy.CurrentEnergy / cost);
            if (payableTicks > 0 && energy.TrySpend(payableTicks * cost))
            {
                paidUntil += payableTicks * (double)interval;
            }
            else
            {
                Deactivate();
                return;
            }

            if (payableTicks < dueTicks)
            {
                Deactivate();
            }
        }

        private void OnDisable()
        {
            Deactivate();
        }

        internal void Deactivate()
        {
            active = false;
            ShowIndicator(false);
            // No refund; a new activation must prepay its first maintenance interval again.
        }

        internal void ShowIndicator(bool visible)
        {
            if (indicator != null) indicator.enabled = false;
            if (visible && visual == null) visual = DuelDefenseVisual.CreateAmplification(transform);
            visual?.SetVisible(visible);
        }

        private void OnDestroy() => visual?.Dispose();
    }
}
