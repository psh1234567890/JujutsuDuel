using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    [DefaultExecutionOrder(-90)]
    public sealed class CombatantDefeat : MonoBehaviour
    {
        private Health health;
        public bool IsStopped { get; private set; }

        private void Awake()
        {
            health = GetComponent<Health>();
        }

        private void OnEnable()
        {
            health.Changed += StopIfDefeated;
            StopIfDefeated();
        }

        private void OnDisable()
        {
            if (health != null)
            {
                health.Changed -= StopIfDefeated;
            }
        }

        private void StopIfDefeated()
        {
            if (!IsStopped && !health.IsDefeated)
            {
                return;
            }

            StopCombat();
        }

        public void StopCombat()
        {
            IsStopped = true;
            // Deactivate before deferred destruction: no later Update can resolve an owned attack.
            foreach (var orb in FindObjectsByType<SpellOrb>())
            {
                if (orb.Owner == transform)
                {
                    orb.gameObject.SetActive(false);
                    Destroy(orb.gameObject);
                }
            }

            foreach (var area in FindObjectsByType<RemoteMurasaki>())
            {
                if (area.Owner == transform)
                {
                    area.gameObject.SetActive(false);
                    Destroy(area.gameObject);
                }
            }

            Stop<PlayerInputReader>();
            Stop<PracticeOpponent>();
            Stop<PlayerMotor>();
            Stop<PunchAttack>();
            Stop<BlackFlashPunch>();
            Stop<HeldSpell>();
            Stop<MurasakiSpell>();
            Stop<DismantleAttack>();
            Stop<CleaveAttack>();
            Stop<InfinityDefense>();
            Stop<SimpleDomain>();
            Stop<DomainAmplification>();
            Stop<CombatMotion>();
            // Keep the actor, Health, collision, camera and defeat presentation available.
        }

        private void Stop<T>() where T : Behaviour
        {
            foreach (var component in GetComponents<T>())
            {
                component.enabled = false;
            }
        }
    }
}
