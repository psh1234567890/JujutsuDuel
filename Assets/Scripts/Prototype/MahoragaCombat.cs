using System;
using JujutsuDuel.Diagnostics;
using UnityEngine;
using Phenomenon = JujutsuDuel.Prototype.MahoragaAdaptation.Phenomenon;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CharacterController))]
    public sealed class MahoragaCombat : MonoBehaviour
    {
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
        internal const float AttackSpeed = 1.25f;
        private const float RecoveryCutSeconds = .12f;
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
        private const float MoveSpeed = 18f;
        private const int SlamDamage = 64;
        private const int SwingDamage = 32;
        private const float JumpGravity = 25f;
        private const float JumpHeight = 10.5f;
        private const float JumpCooldown = 2f;
        private const float JumpApproachRange = 9f;
        private const float AirSteering = 50f;
        private const float LeapStrikeReach = 2.35f;
        private const float LeapStopDistance = 1.85f;
        private const float VerticalStrikeRange = 1.8f;
        private MahoragaAdaptation adaptation = new MahoragaAdaptation();
        private Health owner, target;
        private System.Func<Health> retarget;
        private DomainAmplification amplification;
        private CharacterController controller;
        private CityPursuit pursuit;
        private float firstAttackAt, impactAt, actionEndsAt;
        private double nextRegenAt;
        private int currentPose, moveIndex, pendingDamage;
        private int poseRevision;
        private float pendingRange;
        private SpellOrb pendingInterception;
        private Vector3 jumpVelocity;
        private float nextJumpAt, leapHitAt;
        private bool jumping, leapCanStrike;
        private bool started;

        public Health Health { get; private set; }
        public int WheelTurns => adaptation.WheelTurns;
        public float WheelAngle => adaptation.WheelAngle;
        internal int PoseHash => currentPose;
        internal int PoseRevision => poseRevision;
        private float BodyScale => transform.lossyScale.y;
        internal bool WarnsSlam => slamWarning.enabled;
        public bool BypassesInfinity => adaptation.StageOf(Phenomenon.Infinity) > 0;
        internal bool BypassesUnlimitedVoid => adaptation.StageOf(Phenomenon.UnlimitedVoid) > 0;
        private bool AdaptationPaused => amplification != null && amplification.IsActive;

        public string AdaptationStatus => adaptation.Status(AdaptationPaused);

        internal bool BelongsTo(Transform actor) => owner != null && actor.IsChildOf(owner.transform);

        private void Awake()
        {
            Health = GetComponent<Health>();
            controller = GetComponent<CharacterController>();
            pursuit = new CityPursuit(controller);
            Health.Damaged += React;
        }

        internal void Initialize(Health summoner, Health opponent, DomainAmplification ownerAmplification,
            Func<Health> findNextTarget = null, MahoragaAdaptation inherited = null)
        {
            owner = summoner;
            target = opponent;
            amplification = ownerAmplification;
            retarget = findNextTarget;
            if (inherited != null) adaptation = inherited;
            if (wheel != null) wheel.SetSpin(WheelAngle);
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
            int stage = phenomenon == Phenomenon.Blue ? adaptation.ObserveBlue(attack.AttackId, AdaptationPaused)
                : adaptation.Observe(phenomenon.Value, AdaptationPaused);
            if (stage == 2) return 0;
            return stage == 1 ? (int)(((long)attack.RequestedDamage * 3 + 9) / 10) : attack.RequestedDamage;
        }

        internal float AttractionScale(AttackContext attack)
        {
            if (!started || attack.Kind != AttackKind.Ao) return 1f;
            int stage = adaptation.ObserveBlue(attack.AttackId, AdaptationPaused);
            return stage == 2 ? 0f : stage == 1 ? 0.3f : 1f;
        }

        internal void ObserveUnlimitedVoid(bool newExposure)
        {
            if (started && !AdaptationPaused && (newExposure || !adaptation.HasObserved(Phenomenon.UnlimitedVoid)))
                adaptation.Observe(Phenomenon.UnlimitedVoid);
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
                leapCanStrike = false;
                firstAttackAt = Time.time + 0.4f;
                slamWarning.enabled = false;
                SetPose(Idle);
            }
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            float now = Time.time;
            if (!AdaptationPaused)
            {
                if (adaptation.Tick(Time.deltaTime)) Health.Heal(Health.MaximumHealth);
                if (wheel != null) wheel.SetSpin(WheelAngle);
            }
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
                leapCanStrike = false;
                slamWarning.enabled = false;
                SetPose(Idle);
                return;
            }
            TickCombat(now);
        }

        private void TickCombat(float now)
        {
            Vector3 offset = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            if (pendingDamage > 0 && now >= impactAt) ResolveStrike(offset);
            if (jumping)
            {
                TickJump(offset, now);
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
            if (targetHeight > 0.85f && targetHeight <= JumpHeight + VerticalStrikeRange * BodyScale
                && distance <= JumpApproachRange && controller.isGrounded
                && now >= nextJumpAt && now >= firstAttackAt && HasSight())
            {
                BeginJump(offset, now);
                return;
            }
            if (Mathf.Abs(targetHeight) <= VerticalStrikeRange * BodyScale
                && distance <= (moveIndex == 2 ? 1.65f : 2.05f) * BodyScale && now >= firstAttackAt && HasSight())
            {
                if (moveIndex == 1) BeginStrike(Slam, slam, SlamDamage, SlamRadius, SlamContactSeconds, now);
                else if (moveIndex == 2) BeginStrike(Left, leftSwing, SwingDamage, 1.8f, SwingContactSeconds, now);
                else BeginStrike(Right, rightSlash, 10, 2.35f, SlashContactSeconds, now);
                moveIndex = (moveIndex + 1) % 3;
                return;
            }
            Vector3 direction = pursuit.Direction(target.transform.position,
                (moveIndex == 2 ? 1.55f : 1.85f) * BodyScale, MoveSpeed * Time.deltaTime, out bool detouring);
            MoveOnGround(direction, detouring);
        }

        private void BeginJump(Vector3 offset, float now)
        {
            float initialSpeed = Mathf.Sqrt(2f * JumpGravity * JumpHeight);
            float timeToApex = initialSpeed / JumpGravity;
            jumpVelocity = Vector3.ClampMagnitude(offset / timeToApex, MoveSpeed) + Vector3.up * initialSpeed;
            jumping = true;
            leapCanStrike = true;
            leapHitAt = now + SlashContactSeconds / AttackSpeed;
            SetPose(Leap, true);
        }

        private void TickJump(Vector3 offset, float now)
        {
            float deltaTime = Time.deltaTime;
            Vector3 flatVelocity = Vector3.ProjectOnPlane(jumpVelocity, Vector3.up);
            float distance = offset.magnitude;
            Vector3 toward = distance > .05f ? offset / distance : transform.forward;
            // Stay inside sword reach without descending onto the target's capsule.
            Vector3 desired = Vector3.ClampMagnitude(toward * ((distance - LeapStopDistance * BodyScale) * 5f), MoveSpeed);
            jumpVelocity = Vector3.MoveTowards(flatVelocity, desired, AirSteering * deltaTime)
                + Vector3.up * jumpVelocity.y;
            if (offset.sqrMagnitude > .04f) transform.rotation = Quaternion.LookRotation(offset);
            Vector3 displacement = jumpVelocity * deltaTime - Vector3.up * (0.5f * JumpGravity * deltaTime * deltaTime);
            jumpVelocity.y -= JumpGravity * deltaTime;
            CollisionFlags contacts = controller.Move(displacement);
            if ((contacts & CollisionFlags.Sides) != 0) jumpVelocity = Vector3.up * jumpVelocity.y;
            if ((contacts & CollisionFlags.Above) != 0 && jumpVelocity.y > 0f) jumpVelocity.y = 0f;
            offset = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            if (leapCanStrike && now >= leapHitAt && TryHitTarget(offset, LeapStrikeReach * BodyScale, 10))
                leapCanStrike = false;
            if ((contacts & CollisionFlags.Below) == 0 || jumpVelocity.y > 0f) return;
            jumping = false;
            nextJumpAt = Time.time + JumpCooldown;
            actionEndsAt = now + .10f;
            SetPose(Idle);
        }

        private bool TryPursueSpell(float now)
        {
            bool blue = adaptation.StageOf(Phenomenon.Blue) == 2;
            bool red = adaptation.StageOf(Phenomenon.Red) == 2;
            if ((!blue && !red) || now < firstAttackAt) return false;

            Vector3 origin = transform.position + Vector3.up * (1.4f * BodyScale);
            float reach = InterceptionReach * BodyScale;
            SpellOrb best = null;
            Vector3 approach = default;
            float bestDistance = 12f * 12f;
            foreach (var orb in FindObjectsByType<SpellOrb>())
            {
                bool isBlue = orb.Kind == AttackKind.Ao;
                float windup = (isBlue ? SlashContactSeconds : ParryContactSeconds) / AttackSpeed;
                if (orb.Owner != target.transform || (isBlue ? !blue : !red)
                    || !orb.TryPredictInterception(windup, out Vector3 point)) continue;
                Vector3 offset = point - origin;
                float distance = offset.sqrMagnitude;
                // A fast projectile must enter sword reach during the parry.
                // Only a standing Ao field can be pursued on foot.
                if (!isBlue && distance > reach * reach) continue;
                if (Mathf.Abs(offset.y) > 2.25f * BodyScale || distance >= bestDistance || !HasSight(point, origin)) continue;
                bestDistance = distance;
                best = orb;
                approach = offset;
            }
            if (best == null) return false;

            approach.y = 0f;
            if (approach.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(approach);
            if (bestDistance <= reach * reach)
            {
                bool parry = best.Kind == AttackKind.Aka;
                BeginStrike(parry ? AkaParry : Right, rightSlash, 10, InterceptionReach,
                    parry ? ParryContactSeconds : SlashContactSeconds, now);
                pendingInterception = best;
            }
            else
            {
                Vector3 direction = pursuit.Direction(transform.position + approach,
                    reach * .65f, MoveSpeed * Time.deltaTime, out bool detouring);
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
            pendingRange = reach * BodyScale;
            impactAt = now + contactSeconds / AttackSpeed;
            float sourceStart = pose == AkaParry ? ParryClipOffset : 0f;
            actionEndsAt = Mathf.Max(impactAt + .10f, now + (clip.length - sourceStart) / AttackSpeed - RecoveryCutSeconds);
            SetPose(pose, true);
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
                    Vector3 origin = transform.position + Vector3.up * (1.4f * BodyScale);
                    Vector3 point = orb.transform.position;
                    if ((point - origin).sqrMagnitude <= pendingRange * pendingRange && HasSight(point, origin))
                        orb.TryIntercept();
                }
                return;
            }
            TryHitTarget(offset, pendingRange, damage);
        }

        private bool TryHitTarget(Vector3 offset, float reach, int damage)
        {
            if (offset.sqrMagnitude > reach * reach
                || Mathf.Abs(target.transform.position.y - transform.position.y) > VerticalStrikeRange * BodyScale
                || (currentPose != Slam && offset.sqrMagnitude > 0.01f
                    && Vector3.Dot(transform.forward, offset.normalized) < 0.55f)
                || !HasSight()) return false;
            if (target.TryGetComponent(out InfinityDefense infinity) && infinity.IsActive && !BypassesInfinity)
                adaptation.Observe(Phenomenon.Infinity, AdaptationPaused);
            target.ApplyDamage(AttackContext.Create(transform, AttackKind.MahoragaStrike, damage, offset.normalized));
            return true;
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
            poseRevision++;
            bool parry = pose == AkaParry;
            animator.speed = pose == Right || pose == Slam || pose == Left || pose == Leap || parry ? AttackSpeed : 1f;
            animator.CrossFadeInFixedTime(parry ? Right : pose, 0.08f, 0, parry ? ParryClipOffset : 0f);
        }

        internal void Dismiss()
        {
            Health.StopReceivingDamage();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        internal void Present(int pose, int revision, float spin, bool warning)
        {
            if (pose != 0 && (pose != currentPose || revision != poseRevision))
            {
                SetPose(pose, true);
                poseRevision = revision;
            }
            wheel.SetSpin(spin);
            slamWarning.enabled = warning;
        }

        internal MahoragaWheelLevelFollow CreateBorrowedWheel(Transform character)
        {
            if (wheel == null) return null;
            Transform head = FindHead(character);
            var view = Instantiate(wheel, character, false);
            view.name = "Borrowed Mahoraga Wheel";
            view.character = character;
            view.head = head != null ? head : character;
            view.placementProfile = null;
            view.placementScale = 1f;
            view.heightAboveHeadBone = head != null ? .48f : 2.35f;
            view.forwardOffset = 0f;
            view.lateralOffset = 0f;
            view.transform.localScale = Vector3.one * (wheel.transform.lossyScale.x * .72f);
            view.ApplyNow();
            return view;
        }

        private static Transform FindHead(Transform character)
        {
            foreach (Animator model in character.GetComponentsInChildren<Animator>())
            {
                if (!model.isHuman || model.avatar == null || !model.avatar.isValid) continue;
                Transform head = model.GetBoneTransform(HumanBodyBones.Head);
                if (head != null) return head;
            }
            foreach (Transform bone in character.GetComponentsInChildren<Transform>())
                if (bone.name == "Head" || bone.name.EndsWith(":Head", StringComparison.Ordinal)
                    || bone.name.EndsWith("_Head", StringComparison.Ordinal)) return bone;
            return null;
        }

        private void OnDestroy()
        {
            if (Health != null) Health.Damaged -= React;
        }
    }
}
