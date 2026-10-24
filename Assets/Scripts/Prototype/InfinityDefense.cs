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
        [SerializeField, Min(0.01f)] private float duration = 2f;
        [SerializeField, Min(0f)] private float cooldown = 5f;

        private Health health;
        private bool active;
        private float expiresAt;
        private float nextActivationAt;

        // Read the deadline here as well, so damage never relies on Update ordering.
        public bool IsActive => active && CanAct() && Time.time < expiresAt;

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

        public bool TryActivate()
        {
            if (!CanAct() || IsActive || Time.time < nextActivationAt || energy == null
                || !energy.TrySpend(activationCost))
            {
                return false;
            }

            active = true;
            expiresAt = Time.time + duration;
            nextActivationAt = Time.time + cooldown;
            ShowIndicator(true);
            return true;
        }

        public bool Blocks(AttackContext attack)
        {
            // Unknown/legacy damage has no verified attack provenance and remains unchanged.
            if (!IsActive || attack.Kind == AttackKind.Unknown || attack.Attacker == null
                || attack.Attacker.root == transform.root)
            {
                return false;
            }

            if (attack.Kind == AttackKind.BasicPunch || attack.Kind == AttackKind.EmpoweredPunch)
            {
                var amplification = attack.Attacker.GetComponent<DomainAmplification>();
                if (amplification != null && amplification.CanBypassInfinity(transform))
                {
                    return false;
                }
            }

            return true;
        }

        private void Update()
        {
            if (active && !IsActive)
            {
                active = false;
                ShowIndicator(false);
            }
        }

        private void OnDisable()
        {
            active = false;
            ShowIndicator(false);
            // Disabling cancels the effect; it does not refund or reset the cooldown.
        }

        private void ShowIndicator(bool visible)
        {
            if (indicator != null)
            {
                indicator.enabled = visible;
            }
        }
    }
}
