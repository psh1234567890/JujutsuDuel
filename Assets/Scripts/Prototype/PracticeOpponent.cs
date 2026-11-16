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
        private CityPursuit pursuit;
        private float readyAt;
        private float nextPunchAt;
        private Health summonTarget;

        public bool IsPassive { get; private set; }

        internal void PrioritizeSummon(Health summon) { summonTarget = summon; }

        public void SetPassive(bool passive)
        {
            if (IsPassive == passive) return;
            IsPassive = passive;
            if (passive)
            {
                if (punch == null) punch = GetComponent<PunchAttack>();
                // Only an in-flight attack needs cancellation. Before Awake, an idle
                // punch has no cached fist rest pose yet and must not be reset.
                if (punch != null && punch.IsAttacking) punch.CancelAttack();
            }
            else
            {
                float resumeAt = Time.time + Mathf.Max(0f, openingDelay);
                readyAt = Mathf.Max(readyAt, resumeAt);
                nextPunchAt = Mathf.Max(nextPunchAt, resumeAt);
            }
        }

        private void Awake()
        {
            health = GetComponent<Health>();
            pursuit = new CityPursuit(GetComponent<CharacterController>());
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
            if (IsPassive || PracticeSessionControls.BlocksInput(this)) return;
            var life = GetComponent<CombatantDefeat>();
            if (health == null || !health.isActiveAndEnabled || health.IsDefeated || health.IsDamageStopped
                || (life != null && life.IsStopped) || target == null || !target.gameObject.activeInHierarchy
                || target.root == transform.root || motor == null || !motor.isActiveAndEnabled
                || punch == null || !punch.isActiveAndEnabled || Time.time < readyAt)
            {
                return;
            }

            var targetHealth = summonTarget != null && summonTarget.isActiveAndEnabled
                && !summonTarget.IsDefeated && !summonTarget.IsDamageStopped ? summonTarget : target.GetComponent<Health>();
            if (targetHealth == null || !targetHealth.isActiveAndEnabled || targetHealth.IsDefeated || targetHealth.IsDamageStopped)
            {
                return;
            }

            Vector3 targetPosition = targetHealth.transform.position;
            Vector3 offset = Vector3.ProjectOnPlane(targetPosition - transform.position, Vector3.up);
            float distance = offset.magnitude;
            Vector3 movement = pursuit.Direction(targetPosition, stoppingDistance, motor.WalkSpeed * Time.deltaTime, out bool detouring);
            Vector3 facingPoint = detouring && movement.sqrMagnitude > .001f
                ? transform.position + movement * 10f : targetPosition;
            motor.Tick(movement, facingPoint, Time.deltaTime);

            if (!detouring && distance <= attackDistance && distance > 0.01f && Time.time >= nextPunchAt
                && Vector3.Dot(transform.forward, offset.normalized) >= 0.8f && punch.TryPunch())
            {
                // Reuse normal windup, reach, wall checks and damage. No direct or guaranteed hit.
                nextPunchAt = Time.time + attackInterval;
            }
        }
    }
}
