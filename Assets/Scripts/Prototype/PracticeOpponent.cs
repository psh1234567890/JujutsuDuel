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
        private CombatMotion combatMotion;
        private DuelDomain domain, enemyDomain;
        private HeldSpell ao, aka;
        private DismantleAttack dismantle;
        private CleaveAttack cleave;
        private InfinityDefense enemyInfinity;
        private DomainAmplification amplification;
        private MahoragaSummon summon;
        private DuelAimVisuals slashView;
        private float readyAt;
        private float nextPunchAt;
        private float nextTechniqueAt, counterAt;
        private bool domainUsed, prepareAka;
        private Health summonTarget;

        public bool IsPassive { get; private set; }

        internal void PrioritizeSummon(Health summon) { summonTarget = summon; }

        internal void ConfigureDuel(DuelDomain own, DuelDomain enemy)
        {
            domain = own;
            enemyDomain = enemy;
            motor.EnableAerialCombat(own.HasClosedBarrier ? CombatCharacter.Gojo : CombatCharacter.Sukuna);
            GetComponentInChildren<GojoMotionPresenter>()?.ConfigureDuel(own);
            if (own.HasClosedBarrier)
            {
                foreach (var spell in GetComponents<HeldSpell>())
                {
                    if (spell.Kind == AttackKind.Ao) ao = spell;
                    if (spell.Kind == AttackKind.Aka) aka = spell;
                }
                return;
            }
            dismantle = GetComponent<DismantleAttack>();
            cleave = GetComponent<CleaveAttack>();
            amplification = GetComponent<DomainAmplification>();
            summon = GetComponent<MahoragaSummon>();
            enemyInfinity = target.GetComponent<InfinityDefense>();
            if (own.LineMaterial != null) slashView = new DuelAimVisuals(transform, own.LineMaterial, true);
        }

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
                domain?.StopDuelCast();
                ao?.ConsumeHeld();
                aka?.ConsumeHeld();
                amplification?.Deactivate();
                summon?.Active?.Dismiss();
                counterAt = 0f;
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
            combatMotion = GetComponent<CombatMotion>();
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
                || punch == null || !punch.isActiveAndEnabled
                || (domain != null && combatMotion != null && combatMotion.IsKnockedBack))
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
            if (Time.time < readyAt)
            {
                // The player can open the fight with a domain before the first AI attack.
                if (domain != null) TryDomain(Vector3.Distance(transform.position, targetPosition), false);
                return;
            }
            Vector3 offset = Vector3.ProjectOnPlane(targetPosition - transform.position, Vector3.up);
            float distance = offset.magnitude;
            float heightDifference = targetPosition.y - transform.position.y;
            HeldSpell held = ao?.State == SpellState.Holding ? ao : aka?.State == SpellState.Holding ? aka : null;
            float cleaveRange = domain != null && !domain.HasClosedBarrier && cleave != null
                ? cleave.ApproachDistance(targetHealth) : 0f;
            float stopAt = held != null ? 5f : stoppingDistance;
            if (cleaveRange > .1f && Mathf.Abs(heightDifference) < .45f && Time.time >= nextTechniqueAt
                && !(enemyInfinity != null && enemyInfinity.IsActive && targetHealth.transform == target))
                stopAt = Mathf.Min(stopAt, cleaveRange - .1f);
            Vector3 movement = pursuit.Direction(targetPosition, stopAt, motor.WalkSpeed * Time.deltaTime, out bool detouring);
            Vector3 facingPoint = detouring && movement.sqrMagnitude > .001f
                ? transform.position + movement * 10f : targetPosition;
            if (domain != null)
            {
                motor.TickAerial(movement, facingPoint, Time.deltaTime, heightDifference > .65f,
                    heightDifference < -.14f, null);
                if (TryDuelAction(targetHealth, held, cleaveRange)) return;
            }
            else motor.Tick(movement, facingPoint, Time.deltaTime);

            if (!detouring && distance <= attackDistance && distance > 0.01f && Time.time >= nextPunchAt
                && (domain == null || Mathf.Abs(heightDifference) < .8f)
                && Vector3.Dot(transform.forward, offset.normalized) >= 0.8f && punch.TryPunch())
            {
                // Reuse normal windup, reach, wall checks and damage. No direct or guaranteed hit.
                nextPunchAt = Time.time + attackInterval;
            }
        }

        private bool TryDuelAction(Health targetHealth, HeldSpell held, float cleaveRange)
        {
            Vector3 targetPosition = targetHealth.transform.position;
            Vector3 aim = targetPosition + Vector3.up * 1.05f;
            float range = Vector3.Distance(transform.position, targetPosition);
            bool visible = !Physics.Linecast(transform.position + Vector3.up * 1.05f, aim,
                CityArena.GeometryMask, QueryTriggerInteraction.Ignore);
            if (TryDomain(range, visible)) return true;
            if (held != null)
            {
                if (held.ReadyToRelease && visible && range < held.SelectedRange - .5f)
                    held.TryToggle(aim, true);
                else if (range < attackDistance || range > 24f) held.ConsumeHeld();
                // Finish the chant and aiming sequence before returning to melee.
                return held.State == SpellState.Holding;
            }

            if (amplification != null)
            {
                bool needed = enemyInfinity != null && enemyInfinity.IsActive &&
                    targetHealth.transform == target && range < 3f;
                if (needed != amplification.RestrictsTechniques) amplification.TryToggle();
                if (needed) return false;
                if (cleave != null && cleave.IsAttacking) return true;
            }

            if (!visible || punch.IsAttacking || Time.time < nextTechniqueAt) return false;
            bool used = domain.HasClosedBarrier ? TryGojoSpell(aim, range)
                : range <= 22f && summon != null && (targetPosition.y > 3f && PlayerMotor.IsAboveSurface(targetPosition) ||
                    health.CurrentHealth <= health.MaximumHealth * .70f) && summon.TrySummon(targetHealth)
                    || range <= cleaveRange && cleave != null && cleave.TryCleave()
                    || range >= 3f && dismantle != null && range < dismantle.AimRange - 3f && dismantle.TryFire(aim, true);
            if (!used) return false;
            nextTechniqueAt = Time.time + 4f;
            return true;
        }

        private bool TryGojoSpell(Vector3 aim, float range)
        {
            if (range < 3f || range > 13f) return false;
            HeldSpell spell = prepareAka ? aka : ao;
            if (spell == null || spell.State != SpellState.Empty || !spell.TryToggle(aim, true)) return false;
            spell.TryAdjustRange(1);
            prepareAka = !prepareAka;
            return true;
        }

        private bool TryDomain(float range, bool visible)
        {
            if (domainUsed) return false;
            bool reacting = enemyDomain.IsCasting && range < (domain.HasClosedBarrier ? 24f : 65f)
                && Vector3.Distance(transform.position, enemyDomain.Center)
                < enemyDomain.Radius + domain.Radius;
            if (reacting && counterAt <= 0f)
                counterAt = Time.time + Mathf.Max(.35f, enemyDomain.CastSeconds - domain.CastSeconds + .04f);
            else if (!reacting) counterAt = 0f;

            bool counter = reacting && Time.time >= counterAt;
            bool pressured = !reacting && visible && health.CurrentHealth <= health.MaximumHealth * .6f
                && range <= (domain.HasClosedBarrier ? 8f : 24f);
            if ((counter || pressured) && (cleave == null || !cleave.IsAttacking) && domain.TryExpand())
            {
                domainUsed = true;
                amplification?.Deactivate();
                return true;
            }
            return reacting;
        }

        private void LateUpdate()
        {
            if (slashView == null || Camera.main is not Camera camera) return;
            foreach (var shot in dismantle.Shots)
                if (shot != null && shot.IsAvailable && shot.IsLaunched)
                    slashView.DrawSlash(camera, shot.transform.position, shot.Kind == AttackKind.MahoragaWorldSlash);
        }

        private void OnDestroy() => slashView?.Dispose();
    }
}
