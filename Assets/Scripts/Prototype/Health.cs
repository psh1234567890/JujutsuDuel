using System;
using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class Health : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maximumHealth = 100;
        private readonly HashSet<long> appliedAttacks = new HashSet<long>();

        public int MaximumHealth => Mathf.Max(1, maximumHealth);
        public int CurrentHealth { get; private set; }
        public bool IsDefeated => CurrentHealth <= 0;
        public bool IsDamageStopped { get; private set; }
        private readonly HashSet<DuelDomain> domainLocks = new HashSet<DuelDomain>();
        internal bool DomainEffectLocked => domainLocks.Count != 0;
        internal bool CastingDomain { get; set; }
        public bool ActionsLocked => CastingDomain || DomainEffectLocked;

        internal void SetDuelMaximum(int maximum)
        {
            maximumHealth = maximum;
            CurrentHealth = MaximumHealth;
            Changed?.Invoke();
        }

        internal void SetDomainLock(DuelDomain domain, bool locked)
        {
            bool wasLocked = DomainEffectLocked;
            if (locked) domainLocks.Add(domain);
            else domainLocks.Remove(domain);
            if (DomainEffectLocked != wasLocked && TryGetComponent(out DuelTechniqueRecovery recovery))
                recovery.TrackVoidLock(locked);
        }

        internal DuelDomain DomainLockSource
        {
            get
            {
                foreach (DuelDomain domain in domainLocks)
                    if (domain != null) return domain;
                return null;
            }
        }
        public event Action Changed;
        public event Action<DamageResult> Damaged;

        private void Awake()
        {
            CurrentHealth = MaximumHealth;
            Changed?.Invoke();
        }

        public bool ApplyDamage(int amount)
        {
            // Compatibility for callers without provenance; never infer a character or skill.
            return ApplyDamage(AttackContext.Create(null, AttackKind.Unknown, amount, Vector3.zero)).Applied;
        }

        public void StopReceivingDamage()
        {
            IsDamageStopped = true;
        }

        internal int Heal(int amount)
        {
            if (!isActiveAndEnabled || IsDefeated || IsDamageStopped || amount <= 0) return 0;
            int restored = Mathf.Min(amount, MaximumHealth - CurrentHealth);
            if (restored <= 0) return 0;
            CurrentHealth += restored;
            Changed?.Invoke();
            return restored;
        }

        internal bool IsFriendlySummonOf(Transform actor)
        {
            return actor != null && TryGetComponent(out MahoragaCombat summon) && summon.BelongsTo(actor);
        }

        public DamageResult ApplyDamage(AttackContext attack)
        {
            int before = CurrentHealth;

            if (!isActiveAndEnabled || IsDefeated || IsDamageStopped || attack.RequestedDamage <= 0
                || attack.AttackId <= 0 || !appliedAttacks.Add(attack.AttackId))
            {
                return new DamageResult(attack, this, before, before);
            }

            if (TryGetComponent(out SimpleDomain simpleDomain) && simpleDomain.Blocks(attack))
                return new DamageResult(attack, this, before, before);

            var infinity = GetComponent<InfinityDefense>();
            if (infinity != null && infinity.Blocks(attack))
            {
                return new DamageResult(attack, this, before, before);
            }

            int damage = TryGetComponent(out MahoragaCombat summon) ? summon.FilterDamage(attack) : attack.RequestedDamage;
            if (damage <= 0) return new DamageResult(attack, this, before, before);
            CurrentHealth -= Mathf.Min(before, damage);
            // Capture the actual HP change before any listener can cause another change.
            var result = new DamageResult(attack, this, before, CurrentHealth);
            Changed?.Invoke();
            Damaged?.Invoke(result);
            return result;
        }
    }
}
