using System;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class CursedEnergy : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maximumEnergy = 1000;

        public int MaximumEnergy => Mathf.Max(1, maximumEnergy);
        public int CurrentEnergy { get; private set; }
        public event Action Changed;
        public event Action SpendRejected;

        internal void SetDuelMaximum(int maximum)
        {
            maximumEnergy = maximum;
            CurrentEnergy = MaximumEnergy;
            Changed?.Invoke();
        }

        private void Awake()
        {
            CurrentEnergy = MaximumEnergy;
            Changed?.Invoke();
        }

        public bool TrySpend(int amount)
        {
            if (!isActiveAndEnabled || amount <= 0)
            {
                return false;
            }

            if (CurrentEnergy < amount)
            {
                SpendRejected?.Invoke();
                return false;
            }

            CurrentEnergy -= amount;
            Changed?.Invoke();
            return true;
        }
    }
}
