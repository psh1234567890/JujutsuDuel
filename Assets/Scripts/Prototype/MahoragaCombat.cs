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
        private static readonly int Appearing = Animator.StringToHash("JujutsuDuel.Mahoraga.Appearing");
        private static readonly int Right = Animator.StringToHash("Base Layer.01_RightSlash");
        private static readonly int WorldSlash = Animator.StringToHash("JujutsuDuel.Mahoraga.WorldSlash");
        private static readonly int VoidBreak = Animator.StringToHash("JujutsuDuel.Mahoraga.VoidBreak");
        private static readonly int AkaParry = Animator.StringToHash("JujutsuDuel.Mahoraga.AkaParry");
        private static readonly int Slam = Animator.StringToHash("Base Layer.02_TwoHandSlam");
        private static readonly int Left = Animator.StringToHash("Base Layer.03_LeftSwing");
        private static readonly int Leap = Animator.StringToHash("Base Layer.CombatLeap");
        private static readonly int Flight = Animator.StringToHash("JujutsuDuel.Mahoraga.Flight");
        private static readonly int Head = Animator.StringToHash("Base Layer.05_HeadHit");
        private static readonly int Body = Animator.StringToHash("Base Layer.06_BodyHit");
        private const float SlamRadius = 2.6f;
        internal const float AttackSpeed = 1.5f;
        private const float LaunchPlaybackSpeed = 1.25f;
        private const float RecoveryCutSeconds = .12f;
        private const float SlamContactSeconds = 35f / 30f;
        // Use the source clips' original impact times after trimming their recovery tails.
        private const float SlashContactSeconds = 40f / 30f * 0.56f;
        private const float ParryContactSeconds = 0.10f;
        private const float ParryClipOffset = SlashContactSeconds - ParryContactSeconds;
        private const float InterceptionReach = 2.35f;
        private const float SwingContactSeconds = 106f / 30f * 0.47f;
        private const double RegenDelay = 0.6d;
        private const double RegenInterval = 0.125d;
        private const int RegenPerTick = 8;
        private const float MoveSpeed = 16f;
        private const float LaunchSpeed = 45f;
        private const float AirPursuitSpeed = 36f;
        private const int SlamDamage = 64;
        private const int SwingDamage = 32;
        private const float AirAcceleration = 105f;
        private const float AscendSpeed = 28f;
        private const float DescendSpeed = 18f;
        private const float LaunchMotionSeconds = .25f;
        internal const float AppearanceSeconds = .8f;
        private const float VerticalStrikeRange = 1.8f;
        private const float WorldSlashCooldown = 4f;
        private const int WorldSlashDamage = 100;
        private MahoragaAdaptation adaptation = new MahoragaAdaptation();
        private Health owner, target;
        private System.Func<Health> retarget;
        private DomainAmplification amplification;
        private DismantleAttack slashSource;
        private DuelDomain domainToBreak;
        private CharacterController controller;
        private CombatMotion combatMotion;
        private CityPursuit pursuit;
        private MahoragaAirMotion airMotion;
        private float firstAttackAt, impactAt, actionEndsAt, blackFlashRecoveryEndsAt, appearsUntil;
        private float nextWorldSlashAt;
        private double nextRegenAt;
        private int currentPose, moveIndex, pendingDamage;
        private int poseRevision, landingRevision;
        private float pendingRange;
        private SpellOrb pendingInterception;
        private Vector3 airVelocity;
        private float airStartedAt;
        private bool airPursuit;
        private bool started;
        private bool adaptedBladePresented;

        public Health Health { get; private set; }

        internal bool OccludesCamera(Vector3 eye, Vector3 target)
        {
            if (controller == null || !gameObject.activeInHierarchy || Health == null || Health.IsDefeated)
                return false;
            // Client presentation disables the collider, so use the capsule's dimensions.
            Vector3 scale = transform.lossyScale;
            float diameter = 2f * controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var body = new Bounds(transform.TransformPoint(controller.center),
                new Vector3(diameter, controller.height * Mathf.Abs(scale.y), diameter));
            return SummonOcclusionCue.IsOccluding(eye, target, body);
        }
        public int WheelTurns => adaptation.WheelTurns;
        public float WheelAngle => adaptation.WheelAngle;
        internal int PoseHash => currentPose;
        internal int PoseRevision => poseRevision;
        internal int LandingRevision => landingRevision;
        private float BodyScale => transform.lossyScale.y;
        private bool CanSlam => !airPursuit && Physics.SphereCast(transform.position + Vector3.up * .45f,
            .22f, Vector3.down, out RaycastHit ground, .42f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && ground.normal.y >= .6f && ground.collider.GetComponentInParent<Health>() == null;
        private int NextStrike => moveIndex == 1 && !CanSlam ? 2 : moveIndex;
        internal bool WarnsSlam => slamWarning.enabled;
        public bool BypassesInfinity => adaptation.StageOf(Phenomenon.Infinity) >= MahoragaAdaptation.InfinityBypass;
        internal bool CanUseWorldSlash => adaptation.StageOf(Phenomenon.Infinity) >= MahoragaAdaptation.WorldSlash;
        internal bool BypassesUnlimitedVoid => adaptation.StageOf(Phenomenon.UnlimitedVoid) >= MahoragaAdaptation.VoidMastery;
        internal float AkaPushScale => MahoragaAdaptation.OrbEffectPercent(adaptation.StageOf(Phenomenon.Red)) / 100f;
        internal MahoragaAdaptation Adaptation => adaptation;
        private bool AdaptationPaused => amplification != null && amplification.IsActive;

        public string AdaptationStatus => adaptation.Status(AdaptationPaused);

        internal bool BelongsTo(Transform actor) => owner != null && actor.IsChildOf(owner.transform);

        private void Awake()
        {
            Health = GetComponent<Health>();
            controller = GetComponent<CharacterController>();
            combatMotion = GetComponent<CombatMotion>();
            pursuit = new CityPursuit(controller);
            if (animator != null)
            {
                airMotion = gameObject.AddComponent<MahoragaAirMotion>();
                airMotion.Bind(animator);
            }
            Health.Damaged += React;
        }

        internal void Initialize(Health summoner, Health opponent, DomainAmplification ownerAmplification,
            Func<Health> findNextTarget = null, MahoragaAdaptation inherited = null)
        {
            owner = summoner;
            target = opponent;
            amplification = ownerAmplification;
            slashSource = summoner.GetComponent<DismantleAttack>();
            retarget = findNextTarget;
            if (inherited != null) adaptation = inherited;
            if (wheel != null) wheel.SetSpin(WheelAngle);
            appearsUntil = firstAttackAt = Time.time + AppearanceSeconds;
            started = true;
            SetPose(Appearing);
        }

        internal int FilterDamage(AttackContext attack)
        {
            if (!started || owner == null || owner.IsDamageStopped
                || (attack.Attacker != null && BelongsTo(attack.Attacker))) return 0;
            Phenomenon? phenomenon = attack.Kind switch
            {
                AttackKind.Ao => Phenomenon.Blue,
                AttackKind.Aka => Phenomenon.Red,
                AttackKind.Murasaki or AttackKind.RemoteMurasaki => Phenomenon.Purple,
                AttackKind.Dismantle or AttackKind.Cleave => Phenomenon.Slash,
                _ => null
            };
            if (!phenomenon.HasValue) return attack.RequestedDamage;
            int stage = phenomenon == Phenomenon.Blue ? adaptation.ObserveBlue(attack.ExposureId, AdaptationPaused)
                : adaptation.Observe(phenomenon.Value, AdaptationPaused);
            int percent = phenomenon is Phenomenon.Blue or Phenomenon.Red
                ? MahoragaAdaptation.OrbEffectPercent(stage)
                : stage == 2 ? 0 : stage == 1 ? 30 : 100;
            return (int)(((long)attack.RequestedDamage * percent + 99) / 100);
        }

        internal float AttractionScale(AttackContext attack)
        {
            if (!started || attack.Kind != AttackKind.Ao) return 1f;
            int stage = adaptation.ObserveBlue(attack.ExposureId, AdaptationPaused);
            return MahoragaAdaptation.OrbEffectPercent(stage) / 100f;
        }

        internal void ObserveUnlimitedVoid(bool newExposure)
        {
            if (started && !AdaptationPaused && (newExposure || !adaptation.HasObserved(Phenomenon.UnlimitedVoid)))
                adaptation.Observe(Phenomenon.UnlimitedVoid);
        }

        internal void BreakUnlimitedVoid(DuelDomain domain)
        {
            domainToBreak = domain;
            Vector3 outward = Vector3.ProjectOnPlane(transform.position - domain.Center, Vector3.up);
            if (outward.sqrMagnitude > .01f) transform.rotation = Quaternion.LookRotation(outward);
            BeginStrike(VoidBreak, rightSlash, 0, 0f, SlashContactSeconds, Time.time);
        }

        internal void PresentAdaptedEnergy(bool active)
        {
            if (!active || adaptedBladePresented) return;
            adaptedBladePresented = true;
            var blade = Array.Find(GetComponentsInChildren<MeshRenderer>(true),
                renderer => renderer.name == "Mahoraga_ExorcismBlade");
            if (blade == null) return;
            var properties = new MaterialPropertyBlock();
            blade.GetPropertyBlock(properties);
            var color = new Color(1f, .25f, .18f);
            properties.SetColor("_BaseColor", color);
            properties.SetColor("_Color", color);
            blade.SetPropertyBlock(properties);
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
            if (!AdaptationPaused)
            {
                if (adaptation.Tick(Time.deltaTime)) Health.Heal(Health.MaximumHealth);
                if (wheel != null) wheel.SetSpin(WheelAngle);
            }
            PresentAdaptedEnergy(BypassesInfinity);
            double regenTime = Time.timeAsDouble;
            if (regenTime >= nextRegenAt && Health.CurrentHealth < Health.MaximumHealth)
            {
                int ticks = 1 + (int)((regenTime - nextRegenAt) / RegenInterval);
                nextRegenAt += ticks * RegenInterval;
                Health.Heal(RegenPerTick * ticks);
            }

            if (now < blackFlashRecoveryEndsAt || (combatMotion != null && combatMotion.BlocksMovement)) return;
            if (domainToBreak != null)
            {
                if (now >= impactAt)
                {
                    domainToBreak.BreakForAdaptedSummon(owner);
                    domainToBreak = null;
                }
                return;
            }
            if (Health.ActionsLocked)
            {
                pendingDamage = 0;
                actionEndsAt = now;
                airVelocity = Vector3.zero;
                slamWarning.enabled = false;
                SetPose(Idle);
                return;
            }
            if (now < appearsUntil) return;
            Vector3 targetCenter = target.TryGetComponent(out CharacterController targetBody) && targetBody.enabled
                ? targetBody.bounds.center : target.transform.position + Vector3.up;
            if (DuelDomain.Separates(gameObject.scene, controller.bounds.center, targetCenter))
            {
                pendingDamage = 0;
                pendingInterception = null;
                actionEndsAt = now;
                airVelocity = Vector3.zero;
                slamWarning.enabled = false;
                SetPose(airPursuit ? Flight : Idle);
                return;
            }
            TickCombat(now);
        }

        private void TickCombat(float now)
        {
            Vector3 offset = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            if (pendingDamage > 0 && currentPose == Slam && !CanSlam)
            {
                pendingDamage = 0;
                actionEndsAt = now;
                slamWarning.enabled = false;
                SetPose(Idle);
            }
            if (pendingDamage > 0 && now >= impactAt) ResolveStrike(offset);
            if (currentPose == WorldSlash && now < actionEndsAt) return;
            if (TryStartWorldSlash(now)) return;
            float targetHeight = target.transform.position.y - transform.position.y;
            bool targetInAir = PlayerMotor.IsAboveSurface(target.transform.position);
            if (airPursuit || (targetInAir && now >= actionEndsAt))
            {
                if (!airPursuit) airStartedAt = now;
                airPursuit = true;
                FollowInAir(offset, targetHeight, targetInAir, now);
                return;
            }
            if (now < actionEndsAt)
            {
                // Close the gap during recovery after a hit pushes the target away.
                Vector3 follow = pendingDamage == 0 && (currentPose == Right || currentPose == Slam || currentPose == Left)
                    ? GroundDirection(out _) : Vector3.zero;
                controller.SimpleMove(follow * MoveSpeed);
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
            if (TryStrikeInReach(distance, targetHeight, now)) return;
            Vector3 direction = GroundDirection(out bool detouring);
            MoveOnGround(direction, detouring);
        }

        private Vector3 GroundDirection(out bool detouring) => pursuit.Direction(target.transform.position,
            (NextStrike == 2 ? 1.55f : 1.85f) * BodyScale, MoveSpeed * Time.deltaTime, out detouring);

        private bool TryStrikeInReach(float distance, float height, float now)
        {
            int strike = NextStrike;
            float startRange = strike == 2 ? (airPursuit ? 1.85f : 1.65f) : 2.05f;
            if (now < firstAttackAt || now < actionEndsAt || Mathf.Abs(height) > VerticalStrikeRange * BodyScale
                || distance > startRange * BodyScale || !HasSight()) return false;
            if (strike == 1) BeginStrike(Slam, slam, SlamDamage, SlamRadius, SlamContactSeconds, now);
            else if (strike == 2) BeginStrike(Left, leftSwing, SwingDamage, airPursuit ? 2f : 1.8f, SwingContactSeconds, now);
            else BeginStrike(Right, rightSlash, 10, 2.35f, SlashContactSeconds, now);
            moveIndex = (strike + 1) % 3;
            return true;
        }

        private void FollowInAir(Vector3 offset, float height, bool targetInAir, float now)
        {
            float dt = Time.deltaTime;
            float distance = offset.magnitude;
            bool closeSwing = pendingDamage > 0 ? currentPose == Left : NextStrike == 2;
            bool detouring = pursuit.TryFlightDetour(target.transform.position, out Vector3 waypoint);
            Vector3 course = waypoint - transform.position;
            float climb = course.y - (!detouring && !targetInAir ? .16f : 0f);
            course.y = 0f;
            Vector3 facing = detouring && pendingDamage == 0 ? course : offset;
            if (facing.sqrMagnitude > .04f) transform.rotation = Quaternion.LookRotation(facing);
            float stopDistance = detouring ? 0f : (closeSwing ? 1.55f : 1.85f) * BodyScale;
            float remaining = course.magnitude;
            Vector3 heading = remaining > .05f ? course / remaining : detouring ? Vector3.zero : transform.forward;
            bool launching = now - airStartedAt < LaunchMotionSeconds;
            float speedLimit = launching ? LaunchSpeed : AirPursuitSpeed;
            Vector3 desired = Vector3.ClampMagnitude((heading * (remaining - stopDistance) + Vector3.up * climb) * 7f,
                speedLimit);
            float verticalLimit = desired.y >= 0f ? AscendSpeed : DescendSpeed;
            if (Mathf.Abs(desired.y) > verticalLimit) desired *= verticalLimit / Mathf.Abs(desired.y);
            airVelocity = Vector3.MoveTowards(airVelocity, desired, AirAcceleration * PlayerMotor.AirMoveMultiplier * dt);
            Vector3 displacement = airVelocity * dt;
            displacement.y = Mathf.Min(displacement.y, Mathf.Max(0f, CityArena.FlightCeiling - transform.position.y));
            CollisionFlags contacts = controller.Move(displacement);
            if ((contacts & CollisionFlags.Sides) != 0) airVelocity = Vector3.up * airVelocity.y;
            if ((contacts & CollisionFlags.Above) != 0 && airVelocity.y > 0f) airVelocity.y = 0f;
            if (!targetInAir && (contacts & CollisionFlags.Below) != 0 && height < .6f)
            {
                airPursuit = false;
                airVelocity = Vector3.zero;
                landingRevision++;
                airMotion?.Land();
            }
            if (now < actionEndsAt) return;
            if (!airPursuit) SetPose(Idle);
            else if (launching) SetPose(Leap);
            else if (!TryStrikeInReach(distance, height, now)) SetPose(Flight);
        }

        private bool TryPursueSpell(float now)
        {
            bool blue = adaptation.StageOf(Phenomenon.Blue) >= MahoragaAdaptation.OrbMastery;
            bool red = adaptation.StageOf(Phenomenon.Red) >= MahoragaAdaptation.OrbMastery;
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
            if (currentPose == WorldSlash)
            {
                slashSource?.FireWorldSlash(this, target, damage);
                return;
            }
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
            if (target.TryGetComponent(out InfinityDefense infinity) && infinity.IsActive && !CanUseWorldSlash)
                adaptation.Observe(Phenomenon.Infinity, AdaptationPaused);
            Vector3 direction = offset.sqrMagnitude > .001f ? offset.normalized : transform.forward;
            if (target.ApplyDamage(AttackContext.Create(transform, AttackKind.MahoragaStrike, damage, direction)).Applied)
                target.GetComponent<CombatMotion>()?.TryKnockback(direction, damage == SlamDamage ? 1.35f : 1f, .18f);
            return true;
        }

        private bool TryStartWorldSlash(float now)
        {
            if (!CanUseWorldSlash || slashSource == null || now < firstAttackAt || now < actionEndsAt
                || now < nextWorldSlashAt || !slashSource.CanFireWorldSlash(this, target)) return false;
            Vector3 direction = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            if (direction.sqrMagnitude > .01f) transform.rotation = Quaternion.LookRotation(direction);
            nextWorldSlashAt = now + WorldSlashCooldown;
            BeginStrike(WorldSlash, rightSlash, WorldSlashDamage, 0f, SlashContactSeconds, now);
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
            bool blackFlash = result.Attack.Kind == AttackKind.BlackFlash;
            if (Health.IsDefeated || (!blackFlash && (pendingDamage > 0 || Time.time < actionEndsAt))) return;
            if (blackFlash)
            {
                pendingDamage = 0;
                pendingInterception = null;
                domainToBreak = null;
                slamWarning.enabled = false;
                airVelocity = Vector3.zero;
            }
            bool heavy = blackFlash || result.ActualDamage >= 30;
            actionEndsAt = Time.time + Mathf.Min(0.5f, (heavy ? headHit : bodyHit).length);
            if (blackFlash) blackFlashRecoveryEndsAt = actionEndsAt;
            SetPose(heavy ? Head : Body, true);
        }

        private void SetPose(int pose, bool restart = false)
        {
            if (!restart && pose == currentPose) return;
            int previousState = AnimatorStateFor(currentPose);
            currentPose = pose;
            poseRevision++;
            airMotion?.SetMotion(pose == Flight, pose != Flight && pose != Idle && pose != Walk && pose != Appearing);
            if (pose == Appearing) airMotion?.Appear();
            bool parry = pose == AkaParry;
            animator.speed = pose == Leap ? LaunchPlaybackSpeed :
                pose == Right || pose == Slam || pose == Left || pose == VoidBreak || pose == WorldSlash || parry ? AttackSpeed : 1f;
            int animatorState = AnimatorStateFor(pose);
            if (restart || previousState != animatorState)
                animator.CrossFadeInFixedTime(animatorState, 0.08f, 0, parry ? ParryClipOffset : 0f);
        }

        private static int AnimatorStateFor(int pose)
        {
            if (pose == Flight || pose == Appearing) return Idle;
            return pose == AkaParry || pose == VoidBreak || pose == WorldSlash ? Right : pose;
        }

        internal void Dismiss()
        {
            Health.StopReceivingDamage();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        internal void Present(int pose, int revision, int landings, float spin, bool warning)
        {
            bool firstUpdate = currentPose == 0;
            if (pose != 0 && (pose != currentPose || revision != poseRevision))
            {
                SetPose(pose, true);
                poseRevision = revision;
            }
            if (landings != landingRevision)
            {
                if (!firstUpdate) airMotion?.Land();
                landingRevision = landings;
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
