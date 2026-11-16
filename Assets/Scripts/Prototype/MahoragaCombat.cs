using System.Collections.Generic;
using JujutsuDuel.Diagnostics;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CharacterController))]
    public sealed class MahoragaCombat : MonoBehaviour
    {
        private enum Phenomenon { Impact, BlackFlash, Blue, Red, Purple, Slash, Infinity }

        private sealed class Analysis
        {
            public int Stage;
            public float CompleteAt;
        }

        [SerializeField] private Animator animator;
        [SerializeField] private MahoragaWheelLevelFollow wheel;
        [SerializeField] private LineRenderer slamWarning;
        [SerializeField] private AnimationClip rightSlash, slam, leftSwing, headHit, bodyHit;
        private static readonly int Idle = Animator.StringToHash("Base Layer.04_Idle");
        private static readonly int Walk = Animator.StringToHash("Base Layer.CombatWalk");
        private static readonly int Right = Animator.StringToHash("Base Layer.01_RightSlash");
        private static readonly int AkaParry = Animator.StringToHash("JujutsuDuel.Mahoraga.AkaParry");
        private static readonly int Slam = Animator.StringToHash("Base Layer.02_TwoHandSlam");
        private static readonly int Left = Animator.StringToHash("Base Layer.03_LeftSwing");
        private static readonly int Leap = Animator.StringToHash("Base Layer.CombatLeap");
        private static readonly int Head = Animator.StringToHash("Base Layer.05_HeadHit");
        private static readonly int Body = Animator.StringToHash("Base Layer.06_BodyHit");
        private const float SlamRadius = 2.6f;
        private const float SlamContactSeconds = 35f / 30f;
        // Use the source clips' original impact times after trimming their recovery tails.
        private const float SlashContactSeconds = 40f / 30f * 0.56f;
        private const float ParryContactSeconds = 0.20f;
        private const float ParryClipOffset = SlashContactSeconds - ParryContactSeconds;
        private const float InterceptionReach = 2.35f;
        private const float SwingContactSeconds = 106f / 30f * 0.47f;
        private const double RegenDelay = 0.6d;
        private const double RegenInterval = 0.125d;
        private const int RegenPerTick = 8;
        private const float MoveSpeed = 9f;
        private const int SlamDamage = 64;
        private const int SwingDamage = 32;
        private const float JumpGravity = 25f;
        private const float JumpHeight = 5.25f;
        private const float JumpCooldown = 2f;
        private const float JumpApproachRange = 6.5f;
        private const float VerticalStrikeRange = 1.8f;
        private readonly Dictionary<Phenomenon, Analysis> analysis = new Dictionary<Phenomenon, Analysis>();
        private readonly HashSet<long> blueExposures = new HashSet<long>();
        private Health owner, target;
        private System.Func<Health> retarget;
        private DomainAmplification amplification;
        private CharacterController controller;
        private CityPursuit pursuit;
        private float adaptationTime, firstAttackAt, impactAt, actionEndsAt, wheelAngle;
        private double nextRegenAt;
        private int currentPose, moveIndex, pendingDamage;
        private float pendingRange;
        private SpellOrb pendingInterception;
        private Vector3 jumpVelocity;
        private float nextJumpAt;
        private bool jumping;
        private Phenomenon latest;
        private bool started;

        public Health Health { get; private set; }
        public int WheelTurns { get; private set; }
        public float WheelAngle => wheelAngle;
        internal int PoseHash => currentPose;
        internal bool WarnsSlam => slamWarning.enabled;
        public bool BypassesInfinity => StageOf(Phenomenon.Infinity) > 0;
        private bool AdaptationPaused => amplification != null && amplification.IsActive;

        public string AdaptationStatus
        {
            get
            {
                if (AdaptationPaused) return "적응 일시 정지";
                if (analysis.Count == 0) return "적응 대기";
                string name = latest switch
                {
                    Phenomenon.Impact => "물리 타격",
                    Phenomenon.BlackFlash => "흑섬",
                    Phenomenon.Blue => "아오",
                    Phenomenon.Red => "아카",
                    Phenomenon.Purple => "무라사키",
                    Phenomenon.Slash => "참격",
                    _ => "무하한"
                };
                int stage = StageOf(latest);
                return stage == 0 ? name + " 분석 중" : name + " 적응 " + stage + "단계";
            }
        }

        internal bool BelongsTo(Transform actor) => owner != null && actor.IsChildOf(owner.transform);

        private void Awake()
        {
            Health = GetComponent<Health>();
            controller = GetComponent<CharacterController>();
            pursuit = new CityPursuit(controller);
            Health.Damaged += React;
        }

        internal void Initialize(Health summoner, Health opponent, DomainAmplification ownerAmplification,
            System.Func<Health> findNextTarget = null)
        {
            owner = summoner;
            target = opponent;
            amplification = ownerAmplification;
            retarget = findNextTarget;
            firstAttackAt = Time.time + 0.4f;
            started = true;
            SetPose(Idle);
        }

        internal int FilterDamage(AttackContext attack)
        {
            if (!started || owner == null || owner.IsDamageStopped
                || (attack.Attacker != null && BelongsTo(attack.Attacker))) return 0;
            Phenomenon? phenomenon = attack.Kind switch
            {
                AttackKind.BasicPunch or AttackKind.EmpoweredPunch => Phenomenon.Impact,
                AttackKind.BlackFlash => Phenomenon.BlackFlash,
                AttackKind.Ao => Phenomenon.Blue,
                AttackKind.Aka => Phenomenon.Red,
                AttackKind.Murasaki or AttackKind.RemoteMurasaki => Phenomenon.Purple,
                AttackKind.Dismantle or AttackKind.Cleave => Phenomenon.Slash,
                _ => null
            };
            if (!phenomenon.HasValue) return attack.RequestedDamage;
            int stage = phenomenon == Phenomenon.Blue ? ObserveBlue(attack) : Observe(phenomenon.Value);
            if (stage == 2) return 0;
            return stage == 1 ? (int)(((long)attack.RequestedDamage * 3 + 9) / 10) : attack.RequestedDamage;
        }

        internal float AttractionScale(AttackContext attack)
        {
            return started && attack.Kind == AttackKind.Ao ? EffectScale(ObserveBlue(attack)) : 1f;
        }

        private int ObserveBlue(AttackContext attack)
        {
            return !AdaptationPaused && blueExposures.Add(attack.AttackId)
                ? Observe(Phenomenon.Blue) : StageOf(Phenomenon.Blue);
        }

        private static float EffectScale(int stage) => stage == 2 ? 0f : stage == 1 ? 0.3f : 1f;

        private int StageOf(Phenomenon phenomenon)
        {
            return analysis.TryGetValue(phenomenon, out var entry) ? entry.Stage : 0;
        }

        private int Observe(Phenomenon phenomenon)
        {
            if (AdaptationPaused) return StageOf(phenomenon);
            latest = phenomenon;
            if (!analysis.TryGetValue(phenomenon, out var entry))
            {
                float duration = phenomenon switch
                {
                    Phenomenon.Impact => 3.5f,
                    Phenomenon.Infinity or Phenomenon.Purple => 6f,
                    _ => 4.5f
                };
                entry = new Analysis { CompleteAt = adaptationTime + duration };
                analysis.Add(phenomenon, entry);
            }
            else entry.CompleteAt -= 1f;
            // A repeated hit advances the next turn after this hit is resolved.
            return entry.Stage;
        }

        private void Update()
        {
            if (!started) return;
            if (Health.IsDefeated || owner == null || owner.IsDefeated || owner.IsDamageStopped)
            {
                Dismiss();
                return;
            }
            if (target == null || target.IsDefeated || target.IsDamageStopped)
            {
                target = retarget?.Invoke();
                if (target == null)
                {
                    Dismiss();
                    return;
                }
                pendingDamage = 0;
                actionEndsAt = Time.time;
                firstAttackAt = Time.time + 0.4f;
                slamWarning.enabled = false;
                SetPose(Idle);
            }
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            float now = Time.time;
            if (!AdaptationPaused) TickAdaptation(Time.deltaTime);
            double regenTime = Time.timeAsDouble;
            if (regenTime >= nextRegenAt && Health.CurrentHealth < Health.MaximumHealth)
            {
                int ticks = 1 + (int)((regenTime - nextRegenAt) / RegenInterval);
                nextRegenAt += ticks * RegenInterval;
                Health.Heal(RegenPerTick * ticks);
            }

            if (Health.ActionsLocked)
            {
                pendingDamage = 0;
                actionEndsAt = now;
                slamWarning.enabled = false;
                SetPose(Idle);
                return;
            }
            TickCombat(now);
        }

        private void TickAdaptation(float deltaTime)
        {
            adaptationTime += deltaTime;
            foreach (var pair in analysis)
            {
                var entry = pair.Value;
                int limit = pair.Key == Phenomenon.Infinity ? 1 : 2;
                if (entry.Stage >= limit || adaptationTime < entry.CompleteAt) continue;
                entry.Stage++;
                entry.CompleteAt = adaptationTime + 5f;
                latest = pair.Key;
                WheelTurns++;
                Health.Heal(Health.MaximumHealth);
            }

            wheelAngle = Mathf.MoveTowards(wheelAngle, WheelTurns * 45f, deltaTime * 150f);
            wheel.SetSpin(wheelAngle);
        }

        private void TickCombat(float now)
        {
            Vector3 offset = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            if (pendingDamage > 0 && now >= impactAt) ResolveStrike(offset);
            if (jumping)
            {
                TickJump();
                return;
            }
            if (now < actionEndsAt)
            {
                controller.SimpleMove(Vector3.zero);
                return;
            }
            if (currentPose == AkaParry)
            {
                SetPose(Idle);
                actionEndsAt = now + .12f;
                return;
            }
            if (TryPursueSpell(now)) return;
            float distance = offset.magnitude;
            if (distance > 0.01f) transform.rotation = Quaternion.LookRotation(offset);
            float targetHeight = target.transform.position.y - transform.position.y;
            if (targetHeight > 0.85f && targetHeight <= JumpHeight + VerticalStrikeRange
                && distance <= JumpApproachRange && controller.isGrounded
                && now >= nextJumpAt && now >= firstAttackAt && HasSight())
            {
                BeginJump(offset, now);
                return;
            }
            if (Mathf.Abs(targetHeight) <= VerticalStrikeRange
                && distance <= (moveIndex == 2 ? 1.65f : 2.05f) && now >= firstAttackAt && HasSight())
            {
                if (moveIndex == 1) BeginStrike(Slam, slam, SlamDamage, SlamRadius, SlamContactSeconds, now);
                else if (moveIndex == 2) BeginStrike(Left, leftSwing, SwingDamage, 1.8f, SwingContactSeconds, now);
                else BeginStrike(Right, rightSlash, 10, 2.35f, SlashContactSeconds, now);
                moveIndex = (moveIndex + 1) % 3;
                return;
            }
            Vector3 direction = pursuit.Direction(target.transform.position,
                moveIndex == 2 ? 1.55f : 1.85f, MoveSpeed * Time.deltaTime, out bool detouring);
            MoveOnGround(direction, detouring);
        }

        private void BeginJump(Vector3 offset, float now)
        {
            float initialSpeed = Mathf.Sqrt(2f * JumpGravity * JumpHeight);
            float timeToApex = initialSpeed / JumpGravity;
            jumpVelocity = Vector3.ClampMagnitude(offset / timeToApex, 8.5f) + Vector3.up * initialSpeed;
            jumping = true;
            BeginStrike(Leap, rightSlash, 10, 2.35f, SlashContactSeconds, now);
        }

        private void TickJump()
        {
            float deltaTime = Time.deltaTime;
            Vector3 displacement = jumpVelocity * deltaTime - Vector3.up * (0.5f * JumpGravity * deltaTime * deltaTime);
            jumpVelocity.y -= JumpGravity * deltaTime;
            CollisionFlags contacts = controller.Move(displacement);
            if ((contacts & CollisionFlags.Sides) != 0) jumpVelocity = Vector3.up * jumpVelocity.y;
            if ((contacts & CollisionFlags.Above) != 0 && jumpVelocity.y > 0f) jumpVelocity.y = 0f;
            if ((contacts & CollisionFlags.Below) == 0 || jumpVelocity.y > 0f) return;
            jumping = false;
            nextJumpAt = Time.time + JumpCooldown;
        }

        private bool TryPursueSpell(float now)
        {
            bool blue = StageOf(Phenomenon.Blue) == 2;
            bool red = StageOf(Phenomenon.Red) == 2;
            if ((!blue && !red) || now < firstAttackAt) return false;

            Vector3 origin = transform.position + Vector3.up * 1.4f;
            SpellOrb best = null;
            Vector3 approach = default;
            float bestDistance = 12f * 12f;
            foreach (var orb in FindObjectsByType<SpellOrb>())
            {
                bool isBlue = orb.Kind == AttackKind.Ao;
                float windup = isBlue ? SlashContactSeconds : ParryContactSeconds;
                if (orb.Owner != target.transform || (isBlue ? !blue : !red)
                    || !orb.TryPredictInterception(windup, out Vector3 point)) continue;
                Vector3 offset = point - origin;
                float distance = offset.sqrMagnitude;
                // A fast projectile must enter sword reach during the parry.
                // Only a standing Ao field can be pursued on foot.
                if (!isBlue && distance > InterceptionReach * InterceptionReach) continue;
                if (Mathf.Abs(offset.y) > 2.25f || distance >= bestDistance || !HasSight(point, origin)) continue;
                bestDistance = distance;
                best = orb;
                approach = offset;
            }
            if (best == null) return false;

            approach.y = 0f;
            if (approach.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(approach);
            if (bestDistance <= InterceptionReach * InterceptionReach)
            {
                bool parry = best.Kind == AttackKind.Aka;
                BeginStrike(parry ? AkaParry : Right, rightSlash, 10, InterceptionReach,
                    parry ? ParryContactSeconds : SlashContactSeconds, now);
                if (parry) actionEndsAt -= ParryClipOffset;
                pendingInterception = best;
            }
            else
            {
                Vector3 direction = pursuit.Direction(transform.position + approach,
                    InterceptionReach * .65f, MoveSpeed * Time.deltaTime, out bool detouring);
                MoveOnGround(direction, detouring);
            }
            return true;
        }

        private void MoveOnGround(Vector3 direction, bool facePath)
        {
            if (facePath && direction.sqrMagnitude > .001f) transform.rotation = Quaternion.LookRotation(direction);
            SetPose(direction.sqrMagnitude > .001f ? Walk : Idle);
            controller.SimpleMove(direction * MoveSpeed);
        }

        private void BeginStrike(int pose, AnimationClip clip, int damage, float reach, float contactSeconds, float now)
        {
            pendingInterception = null;
            pendingDamage = damage;
            pendingRange = reach;
            impactAt = now + contactSeconds;
            actionEndsAt = now + clip.length;
            SetPose(pose);
            slamWarning.enabled = pose == Slam;
        }

        private void ResolveStrike(Vector3 offset)
        {
            int damage = pendingDamage;
            pendingDamage = 0;
            slamWarning.enabled = false;
            if (!ReferenceEquals(pendingInterception, null))
            {
                SpellOrb orb = pendingInterception;
                pendingInterception = null;
                if (orb != null)
                {
                    Vector3 origin = transform.position + Vector3.up * 1.4f;
                    Vector3 point = orb.transform.position;
                    if ((point - origin).sqrMagnitude <= pendingRange * pendingRange && HasSight(point, origin))
                        orb.TryIntercept();
                }
                return;
            }
            if (offset.sqrMagnitude > pendingRange * pendingRange
                || Mathf.Abs(target.transform.position.y - transform.position.y) > VerticalStrikeRange
                || (currentPose != Slam && offset.sqrMagnitude > 0.01f
                    && Vector3.Dot(transform.forward, offset.normalized) < 0.55f)
                || !HasSight()) return;
            if (target.TryGetComponent(out InfinityDefense infinity) && infinity.IsActive && !BypassesInfinity)
                Observe(Phenomenon.Infinity);
            target.ApplyDamage(AttackContext.Create(transform, AttackKind.MahoragaStrike, damage, offset.normalized));
        }

        private bool HasSight() => HasSight(target.transform.position + Vector3.up, transform.position + Vector3.up);

        private static bool HasSight(Vector3 point, Vector3 origin)
        {
            Vector3 direction = point - origin;
            foreach (var hit in Physics.RaycastAll(origin, direction.normalized, direction.magnitude,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.collider.GetComponentInParent<Health>() == null) return false;
            return true;
        }

        private void React(DamageResult result)
        {
            nextRegenAt = Time.timeAsDouble + RegenDelay;
            if (Health.IsDefeated || pendingDamage > 0 || Time.time < actionEndsAt) return;
            bool heavy = result.Attack.Kind == AttackKind.BlackFlash || result.ActualDamage >= 30;
            actionEndsAt = Time.time + Mathf.Min(0.5f, (heavy ? headHit : bodyHit).length);
            SetPose(heavy ? Head : Body, true);
        }

        private void SetPose(int pose, bool restart = false)
        {
            if (!restart && pose == currentPose) return;
            currentPose = pose;
            bool parry = pose == AkaParry;
            animator.CrossFadeInFixedTime(parry ? Right : pose, 0.08f, 0, parry ? ParryClipOffset : 0f);
        }

        internal void Dismiss()
        {
            Health.StopReceivingDamage();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        internal void Present(int pose, float spin, bool warning)
        {
            if (pose != 0) SetPose(pose);
            wheel.SetSpin(spin);
            slamWarning.enabled = warning;
        }

        private void OnDestroy()
        {
            if (Health != null) Health.Damaged -= React;
        }
    }
}
