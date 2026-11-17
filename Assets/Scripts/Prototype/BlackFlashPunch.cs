using System;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PunchAttack), typeof(Health), typeof(CursedEnergy))]
    public sealed class BlackFlashPunch : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float timingWindow = 0.07f;
        [SerializeField, Min(1)] private int focusCost = 10;
        [SerializeField, Min(1f)] private float damageMultiplier = 2.5f;
        private PunchAttack punch;
        private Health health;
        private CursedEnergy energy;
        private long activeAttackId, confirmedAttackId;
        private bool timingBonusEnabled, nextTimingBonus, currentTimingBonus;

        public bool Attempted { get; private set; }
        public bool TimingMatched { get; private set; }
        public float LastTimingError { get; private set; }
        public int LandedCount { get; private set; }
        public int LastDamage { get; private set; }
        public float WindowSeconds => timingWindow * (currentTimingBonus ? 1.3f : 1f);
        public int FocusCost => focusCost;
        public float DamageMultiplier => damageMultiplier;
        internal bool CanPromptFocus => isActiveAndEnabled && punch != null && punch.IsAttacking
            && !punch.HasResolvedImpact && !Attempted && energy != null && energy.CurrentEnergy >= focusCost;
        internal bool FocusWindow => CanPromptFocus && Mathf.Abs(punch.WindupDuration - punch.AttackElapsed) <= WindowSeconds;
        public event Action<DamageResult> Landed;

        private void Awake()
        {
            punch = GetComponent<PunchAttack>();
            health = GetComponent<Health>();
            energy = GetComponent<CursedEnergy>();
        }

        internal void BeginPunch(long attackId)
        {
            activeAttackId = attackId;
            Attempted = TimingMatched = false;
            LastTimingError = float.NaN;
            currentTimingBonus = nextTimingBonus;
        }

        internal void SetDuelFocusCost(int cost)
        {
            focusCost = cost;
            timingBonusEnabled = true;
        }

        public bool TryFocus() => TryFocus(0f);

        internal bool TryFocus(float estimatedTransit)
        {
            var life = GetComponent<CombatantDefeat>();
            if (!isActiveAndEnabled || PracticeSessionControls.BlocksInput(this)
                || punch == null || !punch.isActiveAndEnabled || !punch.IsAttacking || punch.HasResolvedImpact
                || activeAttackId == 0 || Attempted || health == null || !health.isActiveAndEnabled
                || health.IsDefeated || health.IsDamageStopped || (life != null && life.IsStopped)
                || energy == null || !energy.TrySpend(focusCost)) return false;

            // One paid attempt per accepted punch. Holding or spamming the focus
            // button cannot keep testing for a lucky frame or spend repeatedly.
            Attempted = true;
            LastTimingError = punch.AttackElapsed - estimatedTransit - punch.WindupDuration;
            // Input Update precedes hit resolution in LateUpdate. A crossing
            // frame may be just past contact; no resolved hit can be changed.
            TimingMatched = Mathf.Abs(LastTimingError) <= WindowSeconds;
            nextTimingBonus = false;
            return true;
        }

        internal AttackContext EnhanceImpact(AttackContext attack)
        {
            if (!isActiveAndEnabled || !Attempted || attack.AttackId != activeAttackId
                || (attack.Kind != AttackKind.BasicPunch && attack.Kind != AttackKind.EmpoweredPunch)) return attack;
            if (TimingMatched)
            {
                int damage = Mathf.Max(attack.RequestedDamage, Mathf.RoundToInt(attack.RequestedDamage * damageMultiplier));
                return attack.WithImpact(AttackKind.BlackFlash, damage);
            }
            if (timingBonusEnabled && attack.Kind == AttackKind.BasicPunch)
                return attack.WithImpact(AttackKind.EmpoweredPunch, Mathf.RoundToInt(attack.RequestedDamage * 1.35f));
            return attack;
        }

        internal void ConfirmImpact(DamageResult result)
        {
            if (!result.Applied || result.Attack.Kind != AttackKind.BlackFlash
                || result.Attack.AttackId != activeAttackId || confirmedAttackId == activeAttackId) return;
            confirmedAttackId = activeAttackId;
            LandedCount++;
            LastDamage = result.ActualDamage;
            if (timingBonusEnabled) nextTimingBonus = true;
            Landed?.Invoke(result);
        }

        internal void CancelPunch()
        {
            activeAttackId = 0;
            Attempted = TimingMatched = false;
        }

        private void OnDisable() { CancelPunch(); }
    }
}
