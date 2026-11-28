using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class SpellOrb : MonoBehaviour
    {
        [SerializeField, Min(1)] private int damage = 40;
        [Tooltip("Damage in the current local and LAN duels. Zero uses the base damage.")]
        [SerializeField, Min(0)] private int duelDamage;
        [SerializeField] private AttackKind attackKind;
        [SerializeField, Min(0.01f)] private float speed = 12f;
        [SerializeField, Min(0.01f)] private float maximumDistance = 20f;
        [SerializeField, Min(0.01f)] private float radius = 0.24f;
        [Tooltip("Time left at a flight impact. Zero preserves immediate removal for other spells.")]
        [SerializeField, Min(0f)] private float persistenceDuration;
        [Tooltip("Horizontal pull range while persistent. Zero disables attraction.")]
        [SerializeField, Min(0f)] private float pullRadius;
        [Tooltip("Maximum horizontal pull speed in metres per second.")]
        [SerializeField, Min(0f)] private float pullSpeed;
        [Tooltip("Horizontal push distance on accepted damage. Zero disables knockback.")]
        [SerializeField, Min(0f)] private float knockbackDistance;
        [SerializeField, Min(0f)] private float knockbackDuration;
        [Tooltip("Contact radius for a persistent Ao's fusion volume. Zero disables fusion.")]
        [SerializeField, Min(0f)] private float fusionContactRadius;
        [SerializeField] private LineRenderer fusionRange;
        [SerializeField] private RemoteMurasaki remoteFusionPrefab;

        private const float AoCoreRadius = .9f;
        private const int AoContactDamage = 6;
        private const float AoContactInterval = .25f;
        private const float AkaMaximumTurnSpeed = 9f;
        private static readonly HashSet<SpellOrb> activeFields = new HashSet<SpellOrb>();

        private readonly HashSet<Health> pulledTargets = new HashSet<Health>();
        private readonly HashSet<Health> piercedTargets = new HashSet<Health>();
        private Transform owner;
        private CityBreach cityBreach;
        private Vector3 direction;
        private float distanceRemaining;
        private bool finished;
        private float persistentUntil;
        private float nextContactAt;
        private AttackContext attack;
        private bool consumed;
        private int launchedFrame;
        private int persistentFrame;

        public bool IsLaunched { get; private set; }
        internal long FlightId => attack.AttackId;
        internal SpellState FlightState => IsPersistent ? SpellState.Persistent
            : IsLaunched ? SpellState.Flying : SpellState.Holding;
        public bool IsPersistent { get; private set; }
        public bool IsAvailable => !consumed && isActiveAndEnabled && gameObject.activeInHierarchy;
        public Transform Owner => owner;
        internal RemoteMurasaki RemoteFusionSource => remoteFusionPrefab;
        internal AttackKind Kind => attackKind;
        internal float ReleasedVisualScale => attackKind == AttackKind.Ao ? 2.5f : 1f;
        private float FlightRadius => radius * ReleasedVisualScale;
        private bool PiercesFighters => attackKind == AttackKind.Ao || attackKind == AttackKind.Aka;
        private bool HasLiveField => IsPersistent && IsAvailable && Time.time < persistentUntil
            && owner != null && owner.gameObject.activeInHierarchy;
        internal event System.Action<Vector3> RemoteFusionCreated;
        internal float MaximumDistance => cityBreach != null
            ? Mathf.Max(maximumDistance, CityBreach.PurpleRange) : maximumDistance;

        internal bool CanBeIntercepted => IsAvailable && IsLaunched
            && (attackKind == AttackKind.Ao ? IsPersistent && Time.time < persistentUntil
                : attackKind == AttackKind.Aka && !finished);

        internal bool TryPredictInterception(float windup, out Vector3 point)
        {
            float travel = speed * windup;
            point = IsPersistent ? transform.position : transform.position + direction * travel;
            return CanBeIntercepted && (IsPersistent
                ? Time.time + windup < persistentUntil
                : travel < distanceRemaining);
        }

        internal bool TryIntercept()
        {
            if (!CanBeIntercepted) return false;
            ConsumeForFusion();
            return true;
        }
        // Read-only presentation data. Existing pull/lifetime logic remains below.
        public float ConfiguredPullRadius => Mathf.Max(0f, pullRadius);
        public float ConfiguredPullSpeed => Mathf.Max(0f, pullSpeed);
        public float PersistentSecondsRemaining => IsPersistent ? Mathf.Max(0f, persistentUntil - Time.time) : 0f;
        public event System.Action<SpellImpactResult> HitApplied;
        public event System.Action<SpellFlightResolution> FlightResolved;

        public void Initialize(Transform ownerTransform)
        {
            owner = ownerTransform;
            if (owner != null && attackKind == AttackKind.Murasaki)
                cityBreach = CityBreach.ForScene(owner.gameObject.scene);
        }

        internal void ConfigureWorldSlash(int damage)
        {
            attackKind = AttackKind.MahoragaWorldSlash;
            this.damage = damage;
            duelDamage = 0;
        }

        internal static Vector3 DirectionTo(Vector3 origin, Vector3 target, bool spatialAim, Vector3 fallback)
        {
            Vector3 direction = target - origin;
            if (!spatialAim) direction.y = 0f;
            return direction.sqrMagnitude < 0.01f ? fallback : direction;
        }

        public void Launch(Vector3 launchDirection, bool spatialAim = false, float selectedRange = -1f)
        {
            if (IsLaunched || finished || owner == null)
            {
                return;
            }

            if (!spatialAim) launchDirection.y = 0f;

            if (launchDirection.sqrMagnitude < 0.001f)
            {
                return;
            }

            direction = launchDirection.normalized;
            int castDamage = duelDamage > 0 && owner.TryGetComponent<DuelTechniqueRecovery>(out _)
                ? duelDamage : damage;
            attack = AttackContext.Create(owner, attackKind, castDamage, direction);
            // A negative range preserves the original full-range behavior for
            // spell types that do not expose an adjustable launch distance.
            distanceRemaining = selectedRange > 0f
                ? Mathf.Clamp(selectedRange, Mathf.Min(4f, MaximumDistance), MaximumDistance)
                : MaximumDistance;
            IsLaunched = true;
            launchedFrame = Time.frameCount;
            transform.SetParent(null, true);
            transform.rotation = Quaternion.LookRotation(direction);

            // A hand extending through a wall must not launch on its far side.
            Vector3 bodyOrigin = new Vector3(owner.position.x, transform.position.y, owner.position.z);
            Vector3 handOffset = transform.position - bodyOrigin;

            float blockedHandDistance = 0f;
            if (TryOverlap(bodyOrigin, out Collider bodyBlocker, checkingHand: true)
                || TrySweep(bodyOrigin, handOffset.normalized, handOffset.magnitude,
                    out bodyBlocker, out blockedHandDistance, checkingHand: true))
            {
                // A blocked launch is not a valid field placement beyond the blocker.
                Impact(bodyBlocker, false, bodyOrigin + handOffset.normalized * blockedHandDistance);
                return;
            }

            ResolveOverlap();
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            // A stopped Ao remains active as a field until its own expiry.
            if (IsPersistent)
            {
                if (Time.time >= persistentUntil)
                {
                    IsPersistent = false;
                    activeFields.Remove(this);
                    Destroy(gameObject);
                }

                return;
            }

            if (!IsLaunched || finished || Time.deltaTime <= 0f)
            {
                return;
            }

            if (ResolveOverlap())
            {
                return;
            }

            if (attackKind == AttackKind.Aka) TurnTowardField(Time.deltaTime);
            float distance = Mathf.Min(speed * Time.deltaTime, distanceRemaining);
            while (distance > 0f)
            {
                bool blocked = TrySweep(transform.position, direction, distance,
                    out Collider hit, out float hitDistance);
                if (TryFindFusion(transform.position, direction, distance, out SpellOrb field, out float fusionDistance)
                    && (!blocked || fusionDistance < hitDistance - .0001f
                        || (Mathf.Abs(fusionDistance - hitDistance) <= .0001f
                            && hit.GetComponentInParent<Health>() != null))
                    && TryFuse(field)) return;
                if (!blocked) break;

                transform.position += direction * hitDistance;
                Impact(hit, travelAfterContact: Mathf.Max(0f, distanceRemaining - hitDistance));
                if (finished || !IsAvailable) return;
                distanceRemaining -= hitDistance;
                distance -= hitDistance;
                if (ResolveOverlap()) return;
            }

            transform.position += direction * distance;
            distanceRemaining -= distance;

            if (distanceRemaining <= 0f)
            {
                finished = true;
                // Only Ao becomes an airborne attraction field at its selected
                // endpoint. Aka and other spells still expire without a hit.
                if (attackKind == AttackKind.Ao && persistenceDuration > 0f)
                    BeginPersistence();
                else
                    Destroy(gameObject);

                if (!IsPersistent)
                    FlightResolved?.Invoke(new SpellFlightResolution(attack, transform.position, default, SpellFlightEndReason.RangeLimit));
            }
        }

        private void TurnTowardField(float deltaTime)
        {
            Vector3 origin = transform.position;
            Vector3 pull = Vector3.zero;
            float strongest = 0f;
            foreach (SpellOrb field in activeFields)
            {
                if (!field.HasLiveField || field.gameObject.scene != gameObject.scene || field.pullRadius <= 0f) continue;
                Vector3 toField = field.transform.position - origin;
                float distance = toField.magnitude;
                if (distance <= .001f || distance >= field.pullRadius || !CanSeeField(origin, field)) continue;
                float strength = 1f - distance / field.pullRadius;
                pull += toField / distance * strength;
                strongest = Mathf.Max(strongest, strength);
            }

            if (pull.sqrMagnitude < .0001f) return;
            direction = Vector3.RotateTowards(direction, pull.normalized, AkaMaximumTurnSpeed * strongest * deltaTime, 0f);
            transform.rotation = Quaternion.LookRotation(direction);
            attack = attack.WithDirection(direction);
        }

        private void FixedUpdate()
        {
            if (!HasLiveField || PracticeSessionControls.IsSimulationPaused(this)) return;
            ApplyFieldContactDamage();
            if (pullRadius <= 0f || pullSpeed <= 0f) return;

            pulledTargets.Clear();
            float step = pullSpeed * Mathf.Min(Time.fixedDeltaTime, persistentUntil - Time.time);

            foreach (Collider candidate in Physics.OverlapSphere(transform.position, pullRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var target = candidate.GetComponentInParent<Health>();

                if (target == null || !target.isActiveAndEnabled || target.IsDefeated
                    || BelongsToOwner(candidate) || !pulledTargets.Add(target))
                {
                    continue;
                }

                var controller = target.GetComponent<CharacterController>();
                Vector3 center = controller != null && controller.enabled
                    ? controller.bounds.center : target.transform.position + Vector3.up;
                Vector3 offset = transform.position - center;
                offset.y = 0f;
                float distance = offset.magnitude;

                if (distance <= 0.001f || distance > pullRadius || !HasPullSight(target, center))
                {
                    continue;
                }

                Vector3 displacement = offset / distance * Mathf.Min(step, distance);
                if (target.TryGetComponent(out MahoragaCombat mahoraga))
                    displacement *= mahoraga.AttractionScale(attack);
                else if (target.TryGetComponent(out MahoragaSummon summoner))
                    summoner.ObserveBorrowedAttack(attack);

                var motion = target.GetComponent<CombatMotion>();
                if (motion != null)
                {
                    motion.QueuePull(displacement);
                }
                else
                {
                    CombatMotion.Move(target, displacement);
                }
            }
        }

        private void ApplyFieldContactDamage()
        {
            if (Time.time < nextContactAt) return;
            nextContactAt += AoContactInterval;
            AttackContext pulse = attack.DamageTick(AoContactDamage);
            pulledTargets.Clear();
            foreach (Collider collider in Physics.OverlapSphere(transform.position, AoCoreRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var target = collider.GetComponentInParent<Health>();
                if (target == null || BelongsToOwner(collider) || !IsFighter(target) || !pulledTargets.Add(target)) continue;
                var center = target.GetComponent<CharacterController>().bounds.center;
                if (HasPullSight(target, center)) target.ApplyDamage(pulse.WithDirection((center - transform.position).normalized));
            }
        }

        private bool CanSeeField(Vector3 from, SpellOrb field)
        {
            Vector3 offset = field.transform.position - from;
            foreach (RaycastHit hit in Physics.RaycastAll(from, offset.normalized, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!hit.transform.IsChildOf(owner) && hit.collider.GetComponentInParent<Health>() == null) return false;
            }
            return true;
        }

        private bool HasPullSight(Health target, Vector3 targetCenter)
        {
            Vector3 offset = transform.position - targetCenter;
            foreach (RaycastHit hit in Physics.RaycastAll(targetCenter, offset.normalized,
                offset.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!BelongsToOwner(hit.collider) && !hit.transform.IsChildOf(target.transform)
                    && hit.collider.GetComponentInParent<Health>() == null)
                {
                    return false;
                }
            }

            return true;
        }

        private bool BelongsToOwner(Collider candidate)
        {
            if (owner == null) return false;
            if (candidate.transform.IsChildOf(owner)) return true;
            var target = candidate.GetComponentInParent<Health>();
            if (attackKind == AttackKind.MahoragaWorldSlash && target != null
                && owner.TryGetComponent(out MahoragaCombat summon) && summon.BelongsTo(target.transform))
                return true;
            return target != null && target.IsFriendlySummonOf(owner);
        }

        private bool ResolveOverlap()
        {
            bool blocked = TryOverlap(transform.position, out Collider hit);
            // Solid geometry wins a simultaneous overlap. Health targets do not hide a touched Ao.
            if ((!blocked || hit.GetComponentInParent<Health>() != null)
                && TryFindFusion(transform.position, Vector3.zero, 0f, out SpellOrb field, out _)
                && TryFuse(field))
            {
                return true;
            }

            while (blocked)
            {
                Impact(hit);
                if (finished || !IsAvailable) return true;
                blocked = TryOverlap(transform.position, out hit);
            }

            return false;
        }

        private bool TryFindFusion(Vector3 origin, Vector3 castDirection, float travel,
            out SpellOrb field, out float contactDistance)
        {
            field = null;
            contactDistance = float.PositiveInfinity;
            if (attackKind != AttackKind.Aka || remoteFusionPrefab == null || !IsLaunched
                || finished || !IsAvailable || owner == null || !owner.gameObject.activeInHierarchy)
            {
                return false;
            }

            foreach (SpellOrb candidate in activeFields)
            {
                // Require an established field at launch; simultaneous dual shots stay independent.
                if (!candidate.HasLiveField || candidate.owner != owner
                    || candidate.persistentFrame >= launchedFrame || candidate.fusionContactRadius <= 0f)
                {
                    continue;
                }

                Vector3 offset = origin - candidate.transform.position;
                float combinedRadius = radius + candidate.fusionContactRadius;
                float outside = offset.sqrMagnitude - combinedRadius * combinedRadius;
                float distance = 0f;
                if (outside > 0f)
                {
                    float along = Vector3.Dot(offset, castDirection);
                    float discriminant = along * along - outside;
                    if (travel <= 0f || discriminant < 0f)
                    {
                        continue;
                    }

                    distance = -along - Mathf.Sqrt(discriminant);
                    if (distance < 0f || distance > travel)
                    {
                        continue;
                    }
                }

                if (distance >= contactDistance)
                {
                    continue;
                }

                if (CanSeeField(origin + castDirection * distance, candidate))
                {
                    field = candidate;
                    contactDistance = distance;
                }
            }

            return field != null;
        }

        private bool TryFuse(SpellOrb field)
        {
            if (finished || !IsAvailable || field == null || !field.IsAvailable
                || !field.IsPersistent || Time.time >= field.persistentUntil || field.owner != owner)
            {
                return false;
            }

            var result = Instantiate(remoteFusionPrefab, field.transform.position, Quaternion.identity);
            if (!result.Initialize(owner))
            {
                Destroy(result.gameObject);
                return false;
            }

            // Both are retired before another projectile or input request can reuse the field.
            field.ConsumeForFusion();
            ConsumeForFusion();
            RemoteFusionCreated?.Invoke(result.transform.position);
            return true;
        }

        private void ConsumeForFusion()
        {
            consumed = true;
            finished = true;
            IsPersistent = false;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDisable() => activeFields.Remove(this);

        private static bool IsFighter(Health target) =>
            target.TryGetComponent(out CharacterController body) && body.enabled;

        private bool SkipTarget(Health target, bool checkingHand) => target != null
            && (piercedTargets.Contains(target) || (checkingHand
                && (attackKind == AttackKind.Murasaki || PiercesFighters && IsFighter(target))));

        private bool TryOverlap(Vector3 position, out Collider result, bool checkingHand = false)
        {
            result = null;

            foreach (Collider candidate in Physics.OverlapSphere(position, checkingHand ? radius : FlightRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var target = candidate.GetComponentInParent<Health>();
                if (BelongsToOwner(candidate) || SkipTarget(target, checkingHand))
                {
                    continue;
                }

                // If a wall and a target overlap, the wall blocks damage.
                if (target == null)
                {
                    result = candidate;
                    return true;
                }

                result = candidate;
            }

            return result != null;
        }

        private bool TrySweep(Vector3 origin, Vector3 castDirection, float distance,
            out Collider result, out float hitDistance, bool checkingHand = false)
        {
            result = null;
            hitDistance = 0f;

            if (distance <= 0f)
            {
                return false;
            }

            float closest = float.PositiveInfinity;

            foreach (RaycastHit hit in Physics.SphereCastAll(origin, checkingHand ? radius : FlightRadius, castDirection, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var target = hit.collider.GetComponentInParent<Health>();
                if (!BelongsToOwner(hit.collider) && !SkipTarget(target, checkingHand)
                    && (hit.distance < closest || (hit.distance == closest && target == null)))
                {
                    closest = hit.distance;
                    result = hit.collider;
                    hitDistance = hit.distance;
                }
            }

            return result != null;
        }

        private void BeginPersistence()
        {
            IsPersistent = true;
            persistentFrame = Time.frameCount;
            persistentUntil = Time.time + persistenceDuration;
            nextContactAt = Time.time + AoContactInterval;
            activeFields.Add(this);
            if (fusionRange == null || fusionContactRadius <= 0f) return;

            fusionRange.enabled = true;
            fusionRange.positionCount = 64;
            for (int index = 0; index < fusionRange.positionCount; index++)
            {
                float angle = index * Mathf.PI * 2f / fusionRange.positionCount;
                fusionRange.SetPosition(index, new Vector3(transform.position.x
                    + Mathf.Cos(angle) * fusionContactRadius, 0.03f,
                    transform.position.z + Mathf.Sin(angle) * fusionContactRadius));
            }
        }

        private void Impact(Collider collider, bool allowPersistence = true, Vector3? flightEndPoint = null,
            float travelAfterContact = -1f)
        {
            if (finished)
            {
                return;
            }

            if (allowPersistence && owner != null && cityBreach != null &&
                cityBreach.TryCut(collider, transform.position, direction,
                    travelAfterContact >= 0f ? travelAfterContact : distanceRemaining))
                return;

            var target = collider.GetComponentInParent<Health>();
            bool pierced = allowPersistence && PiercesFighters && target != null && IsFighter(target);
            finished = !pierced;
            if (pierced) piercedTargets.Add(target);
            if (finished && allowPersistence && persistenceDuration > 0f)
                BeginPersistence();
            DamageResult appliedDamage = default;
            Vector3 impactPoint = transform.position;
            Vector3 appliedPushDirection = Vector3.zero;
            bool knockbackAccepted = false;

            if (target != null)
            {
                DamageResult result = target.ApplyDamage(attack);
                appliedDamage = result;
                if (result.Applied && target != null && !target.IsDefeated
                    && knockbackDistance > 0f && knockbackDuration > 0f)
                {
                    Vector3 pushDirection = owner == null ? direction
                        : Vector3.ProjectOnPlane(target.transform.position - owner.position, Vector3.up);
                    if (pushDirection.sqrMagnitude < 0.001f)
                    {
                        pushDirection = direction;
                    }

                    var motion = target.GetComponent<CombatMotion>();
                    if (motion != null)
                    {
                        float push = attackKind == AttackKind.Aka && target.TryGetComponent(out MahoragaCombat mahoraga)
                            ? knockbackDistance * mahoraga.AkaPushScale : knockbackDistance;
                        knockbackAccepted = motion.TryKnockback(pushDirection, push, knockbackDuration);
                        appliedPushDirection = pushDirection.normalized;
                    }
                }
            }

            if (allowPersistence && attackKind == AttackKind.Murasaki && appliedDamage.Applied)
            {
                piercedTargets.Add(target);
                pierced = true;
                finished = false;
            }
            if (finished && !IsPersistent)
            {
                Destroy(gameObject);
            }
            // Damage, movement request and normal cleanup are committed first.
            // An observer cannot keep a finished projectile alive by throwing.
            if (appliedDamage.Applied)
                HitApplied?.Invoke(new SpellImpactResult(appliedDamage, impactPoint, appliedPushDirection, knockbackAccepted));
            if (!pierced && !IsPersistent)
                FlightResolved?.Invoke(new SpellFlightResolution(attack, flightEndPoint ?? impactPoint, appliedDamage, SpellFlightEndReason.Collision));
        }
    }
}
