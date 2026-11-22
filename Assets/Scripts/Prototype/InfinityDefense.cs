using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CursedEnergy))]
    public sealed class InfinityDefense : MonoBehaviour
    {
        [SerializeField] private CursedEnergy energy;
        [SerializeField] private LineRenderer indicator;
        [SerializeField, Min(1)] private int activationCost = 10;
        [SerializeField, Min(0f)] private float cooldown = 5f;

        private Health health;
        private DuelDefenseVisual visual;
        private bool active;
        private float nextActivationAt;

        internal int ActivationCost => activationCost;
        internal float CooldownRemaining => Mathf.Max(0f, nextActivationAt - Time.time);
        public bool IsActive => active && CanAct();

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
                && !health.IsDefeated && !health.IsDamageStopped && (life == null || !life.IsStopped);
        }

        public bool TryToggle()
        {
            if (!IsActive) return TryActivate();
            Deactivate();
            return true;
        }

        public bool TryActivate()
        {
            if (!CanAct() || IsActive || Time.time < nextActivationAt || energy == null
                || DuelTechniqueRecovery.BlocksInnate(this)
                || !energy.TrySpend(activationCost))
            {
                return false;
            }

            active = true;
            nextActivationAt = Time.time + cooldown;
            ShowIndicator(true);
            return true;
        }

        public bool Blocks(AttackContext attack)
        {
            // Unknown/legacy damage has no verified attack provenance and remains unchanged.
            if (!IsActive || attack.IsDomainSureHit || attack.Kind == AttackKind.Unknown || attack.Attacker == null
                || attack.Attacker.root == transform.root)
            {
                return false;
            }

            if (attack.Kind == AttackKind.BasicPunch || attack.Kind == AttackKind.EmpoweredPunch
                || attack.Kind == AttackKind.BlackFlash)
            {
                var amplification = attack.Attacker.GetComponent<DomainAmplification>();
                if (amplification != null && amplification.CanBypassInfinity(transform))
                {
                    return false;
                }
            }
            if (attack.Kind is AttackKind.MahoragaStrike or AttackKind.MahoragaWorldSlash
                && attack.Attacker.TryGetComponent(out MahoragaCombat mahoraga) && mahoraga.BypassesInfinity)
            {
                return false;
            }

            if (attack.Attacker.TryGetComponent(out MahoragaSummon summoner)) summoner.ObserveInfinity();
            return true;
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (active && !IsActive) Deactivate();
        }

        private void OnDisable()
        {
            Deactivate();
        }

        internal void SetDuelCost() => activationCost = 2;

        internal void Deactivate()
        {
            active = false;
            ShowIndicator(false);
        }

        internal void ShowIndicator(bool visible)
        {
            if (indicator != null) indicator.enabled = false;
            if (visible && visual == null) visual = DuelDefenseVisual.CreateInfinity(transform);
            visual?.SetVisible(visible);
        }

        private void OnDestroy() => visual?.Dispose();
    }
}
