using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    internal sealed class DuelTechniqueRecovery : MonoBehaviour
    {
        internal const float BurnoutSeconds = 40f;
        private const int RepairLimit = 3;
        private const int HealingPerSecond = 30;
        internal const int GojoMaximumHealth = 1000;
        internal const int SukunaMaximumHealth = 2000;
        private const double VoidDomainLockSeconds = 8d;
        private const double VoidLethalSeconds = 20d;
        private Health health;
        private CursedEnergy energy;
        private CombatMotion motion;
        private PunchAttack punch;
        private BlackFlashPunch flash;
        private InfinityDefense infinity;
        private int energyPerSecond;
        private float burnoutUntil, healingTime, unspentHealing;
        private bool healingHeld, healingInterrupted;
        private bool isSukuna;
        private double voidExposure, voidLockedAt = -1d;

        internal int RepairCount { get; private set; }
        internal int OutputPercent { get; private set; } = 100;
        private double VoidExposureSeconds => voidExposure
            + (voidLockedAt >= 0d ? Time.timeAsDouble - voidLockedAt : 0d);
        internal bool DomainLocked => RepairCount >= RepairLimit || VoidExposureSeconds >= VoidDomainLockSeconds;
        internal float BurnoutRemaining => Mathf.Max(0f, burnoutUntil - Time.time);
        internal bool IsBurnedOut => BurnoutRemaining > 0f;

        internal static DuelTechniqueRecovery Configure(Health owner, bool gojo)
        {
            if (owner.TryGetComponent(out DuelTechniqueRecovery existing)) return existing;
            var state = owner.gameObject.AddComponent<DuelTechniqueRecovery>();
            state.health = owner;
            state.energy = owner.GetComponent<CursedEnergy>();
            state.motion = owner.GetComponent<CombatMotion>();
            state.punch = owner.GetComponent<PunchAttack>();
            state.flash = owner.GetComponent<BlackFlashPunch>();
            state.infinity = owner.GetComponent<InfinityDefense>();
            state.energyPerSecond = gojo ? 3 : 12;
            state.isSukuna = !gojo;
            if (state.flash != null)
            {
                state.flash.SetDuelFocusCost(gojo ? 2 : 10);
                state.flash.Landed += state.RestoreOutput;
            }
            owner.SetDuelMaximum(gojo ? GojoMaximumHealth : SukunaMaximumHealth);
            state.energy?.SetDuelMaximum(gojo ? 1000 : 4000);
            foreach (var spell in owner.GetComponents<HeldSpell>()) spell.SetDuelCost();
            if (gojo && owner.TryGetComponent<HeldSpell>(out _)) GojoSpellChant.GetOrAdd(owner.gameObject).Bind(owner);
            owner.GetComponent<InfinityDefense>()?.SetDuelCost();
            owner.GetComponent<GojoTwoHitCombo>()?.EnableDuelCombo();
            return state;
        }

        internal static bool BlocksInnate(Component actor) =>
            actor.TryGetComponent(out DuelTechniqueRecovery recovery) && recovery.IsBurnedOut;

        internal void BeginBurnout()
        {
            burnoutUntil = Time.time + BurnoutSeconds;
            infinity?.Deactivate();
            foreach (var spell in GetComponents<HeldSpell>()) spell.ConsumeHeld();
            GetComponent<MurasakiSpell>()?.CancelHeld();
        }

        internal bool TryRepair()
        {
            if (!IsBurnedOut || RepairCount >= RepairLimit || !CanAct() || !energy.TrySpend(energyPerSecond * 5)) return false;
            InterruptHealing();
            burnoutUntil = 0f;
            if (++RepairCount >= RepairLimit) OutputPercent = 50;
            return true;
        }

        internal void TrackVoidLock(bool locked)
        {
            if (!isSukuna) return;
            if (locked) voidLockedAt = Time.timeAsDouble;
            else if (voidLockedAt >= 0d)
            {
                voidExposure = VoidExposureSeconds;
                voidLockedAt = -1d;
            }
        }

        internal void SetHealing(bool held)
        {
            healingHeld = held;
            if (!held) healingInterrupted = false;
        }

        internal void InterruptHealing()
        {
            if (healingHeld) healingInterrupted = true;
            healingTime = 0f;
        }

        private bool CanAct() => health != null && health.isActiveAndEnabled && !health.IsDefeated
            && !health.IsDamageStopped && !health.ActionsLocked && energy != null
            && (motion == null || !motion.IsKnockedBack) && (punch == null || !punch.IsAttacking);

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (isSukuna && !health.IsDefeated && VoidExposureSeconds >= VoidLethalSeconds)
            {
                DuelDomain source = health.DomainLockSource;
                Transform attacker = source != null && source.Caster != null ? source.Caster.transform : null;
                health.ApplyDamage(AttackContext.Create(attacker, AttackKind.UnlimitedVoid, health.CurrentHealth, Vector3.zero));
            }
            if (!CanAct())
            {
                InterruptHealing();
                return;
            }
            if (!healingHeld || healingInterrupted || health.CurrentHealth >= health.MaximumHealth)
            {
                healingTime = 0f;
                return;
            }

            healingTime += Time.deltaTime;
            float interval = 1f / energyPerSecond;
            while (healingTime >= interval && health.CurrentHealth < health.MaximumHealth)
            {
                healingTime -= interval;
                if (energy.CurrentEnergy <= 0 || !energy.TrySpend(1))
                {
                    InterruptHealing();
                    break;
                }
                unspentHealing += (float)HealingPerSecond / energyPerSecond * OutputPercent / 100f;
                int restore = Mathf.FloorToInt(unspentHealing);
                unspentHealing -= restore;
                health.Heal(restore);
            }
        }

        private void RestoreOutput(DamageResult _) => OutputPercent = Mathf.Min(100, OutputPercent + 25);

        private void OnDestroy()
        {
            if (flash != null) flash.Landed -= RestoreOutput;
        }
    }
}
