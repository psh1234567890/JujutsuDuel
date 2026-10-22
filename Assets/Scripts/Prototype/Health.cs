using System;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class Health : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maximumHealth = 100;

        public int MaximumHealth => Mathf.Max(1, maximumHealth);
        public int CurrentHealth { get; private set; }
        public bool IsDefeated => CurrentHealth <= 0;
        public event Action Changed;

        private void Awake()
        {
            CurrentHealth = MaximumHealth;
            Changed?.Invoke();
        }

        public bool ApplyDamage(int amount)
        {
            if (!isActiveAndEnabled || IsDefeated || amount <= 0)
            {
                return false;
            }

            CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
            Changed?.Invoke();
            return true;
        }
    }
}
