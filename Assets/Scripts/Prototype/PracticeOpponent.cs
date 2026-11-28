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
        private bool domainUsed, prepareAka, retreatingFromSummon;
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
            retreatingFromSummon = ao != null && targetHealth == summonTarget && Mathf.Abs(heightDifference) < 2.5f
                && distance < (retreatingFromSummon || held != null ? 4.8f : 3.4f);
            float step = PlayerMotor.HorizontalSpeed(motor.WalkSpeed, motor.IsAirborne) * Time.deltaTime;
            bool detouring = false;
            Vector3 exit = targetPosition;
            bool leavingShrine = domain != null && domain.TryGetShrineExit(transform.position, targetPosition, out exit);
            Vector3 movement;
            if (leavingShrine)
            {
                Vector3 route = exit - transform.position;
                heightDifference = route.y;
                movement = Vector3.ProjectOnPlane(route, Vector3.up).normalized;
            }
            else if (retreatingFromSummon)
            {
                movement = RetreatDirection(offset);
            }
            else
            {
                movement = pursuit.Direction(targetPosition, stopAt, step, out detouring);
                if (domain != null && detouring && Mathf.Abs(heightDifference) > .65f
                    && pursuit.TryFlightDetour(targetPosition, out Vector3 waypoint))
                {
                    Vector3 route = waypoint - transform.position;
                    heightDifference = route.y;
                    movement = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(route, Vector3.up) / Mathf.Max(.01f, step), 1f);
                }
            }

            Vector3 facingPoint = detouring && movement.sqrMagnitude > .001f
                ? transform.position + movement * 10f : targetPosition;
            if (domain != null)
            {
                bool wantsDash = retreatingFromSummon ? distance < 2.5f : !detouring && distance >= 16f && held == null;
                if (!leavingShrine && wantsDash && movement.sqrMagnitude > .5f && !punch.IsAttacking
                    && (cleave == null || !cleave.IsAttacking)
                    && pursuit.CanPass(transform.position, transform.position + movement * 14.5f))
                    motor.TryAerialDash(movement);
                motor.TickAerial(movement, facingPoint, Time.deltaTime, heightDifference > (leavingShrine ? .25f : .65f),
                    heightDifference < -.14f, null);
                if (leavingShrine || TryDuelAction(targetHealth, held, cleaveRange)) return;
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

        private Vector3 RetreatDirection(Vector3 offset)
        {
            Vector3 away = offset.sqrMagnitude > .001f ? -offset.normalized : -transform.forward;
            Vector3 origin = transform.position;
            if (pursuit.CanPass(origin, origin + away * 2.5f)) return away;
            Vector3 angled = Quaternion.AngleAxis(55f, Vector3.up) * away;
            if (pursuit.CanPass(origin, origin + angled * 2.5f)) return angled;
            angled = Quaternion.AngleAxis(-55f, Vector3.up) * away;
            return pursuit.CanPass(origin, origin + angled * 2.5f) ? angled : Vector3.zero;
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
                else if ((range < attackDistance && targetHealth != summonTarget) || range > 24f) held.ConsumeHeld();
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
            bool used = domain.HasClosedBarrier ? TryGojoSpell(aim, range, targetHealth == summonTarget)
                : range <= 22f && summon != null && (targetPosition.y > 3f && PlayerMotor.IsAboveSurface(targetPosition) ||
                    health.CurrentHealth <= health.MaximumHealth * .70f) && summon.TrySummon(targetHealth)
                    || range <= cleaveRange && cleave != null && cleave.TryCleave()
                    || range >= 3f && dismantle != null && range < dismantle.AimRange - 3f && dismantle.TryFire(aim, true);
            if (!used) return false;
            nextTechniqueAt = Time.time + 4f;
            return true;
        }

        private bool TryGojoSpell(Vector3 aim, float range, bool againstMahoraga)
        {
            if (range < (againstMahoraga ? 1.8f : 3f) || range > 13f) return false;
            HeldSpell spell = prepareAka ? aka : ao;
            if (spell == null || !spell.CanPrepare || !spell.TryToggle(aim, true)) return false;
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
