using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(PlayerMotor), typeof(PunchAttack))]
    public sealed class PracticeOpponent : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PunchAttack punch;
        [SerializeField, Min(0f)] private float openingDelay = 1f;
        [SerializeField, Min(0.1f)] private float stoppingDistance = 1.35f;
        [SerializeField, Min(0.1f)] private float attackDistance = 1.6f;
        [SerializeField, Min(0.01f)] private float attackInterval = 0.85f;

        private Health health;
        private float readyAt;
        private float nextPunchAt;

        private void Awake()
        {
            health = GetComponent<Health>();
            if (motor == null)
            {
                motor = GetComponent<PlayerMotor>();
            }

            if (punch == null)
            {
                punch = GetComponent<PunchAttack>();
            }

            readyAt = Time.time + openingDelay;
        }

        private void Update()
        {
            var life = GetComponent<CombatantDefeat>();
            if (health == null || !health.isActiveAndEnabled || health.IsDefeated || health.IsDamageStopped
                || (life != null && life.IsStopped) || target == null || !target.gameObject.activeInHierarchy
                || target.root == transform.root || motor == null || !motor.isActiveAndEnabled
                || punch == null || !punch.isActiveAndEnabled || Time.time < readyAt)
            {
                return;
            }

            var targetHealth = target.GetComponent<Health>();
            if (targetHealth == null || !targetHealth.isActiveAndEnabled || targetHealth.IsDefeated || targetHealth.IsDamageStopped)
            {
                return;
            }

            Vector3 offset = Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up);
            float distance = offset.magnitude;
            Vector3 movement = distance > stoppingDistance ? offset.normalized : Vector3.zero;
            motor.Tick(movement, target.position, Time.deltaTime);

            if (distance <= attackDistance && distance > 0.01f && Time.time >= nextPunchAt
                && Vector3.Dot(transform.forward, offset.normalized) >= 0.8f && punch.TryPunch())
            {
                // Reuse normal windup, reach, wall checks and damage. No direct or guaranteed hit.
                nextPunchAt = Time.time + attackInterval;
            }
        }
    }
}
