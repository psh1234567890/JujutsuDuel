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

        public DamageResult ApplyDamage(AttackContext attack)
        {
            int before = CurrentHealth;

            if (!isActiveAndEnabled || IsDefeated || IsDamageStopped || attack.RequestedDamage <= 0
                || attack.AttackId <= 0 || !appliedAttacks.Add(attack.AttackId))
            {
                return new DamageResult(attack, this, before, before);
            }

            var infinity = GetComponent<InfinityDefense>();
            if (infinity != null && infinity.Blocks(attack))
            {
                return new DamageResult(attack, this, before, before);
            }

            CurrentHealth -= Mathf.Min(before, attack.RequestedDamage);
            // Capture the actual HP change before any listener can cause another change.
            var result = new DamageResult(attack, this, before, CurrentHealth);
            Changed?.Invoke();
            Damaged?.Invoke(result);
            return result;
        }
    }
}
