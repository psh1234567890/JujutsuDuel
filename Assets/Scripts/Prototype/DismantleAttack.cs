using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CursedEnergy))]
    public sealed class DismantleAttack : MonoBehaviour
    {
        [SerializeField] private CursedEnergy energy;
        [SerializeField] private PunchAttack punchAttack;
        [SerializeField] private CleaveAttack cleaveAttack;
        [SerializeField] private Transform castOrigin;
        [SerializeField] private SpellOrb slashPrefab;
        [SerializeField, Min(1)] private int energyCost = 15;
        [SerializeField, Min(0f)] private float cooldown = 0.6f;

        private readonly List<SpellOrb> shots = new List<SpellOrb>();
        private Health health;
        private float nextFireAt;

        public bool HasActiveShots => shots.Exists(shot => shot != null && shot.gameObject.activeInHierarchy
            && shot.Kind == AttackKind.Dismantle);
        internal IReadOnlyList<SpellOrb> Shots => shots;
        internal Vector3 AimOrigin => castOrigin.position;
        internal float AimRange => slashPrefab.MaximumDistance;
        internal int EnergyCost => energyCost;
        internal float CooldownRemaining => Mathf.Max(0f, nextFireAt - Time.time);
        internal bool CanPreview => CanFire() && energy.CurrentEnergy >= energyCost;

        private void Awake()
        {
            health = GetComponent<Health>();
        }

        private bool CanFire()
        {
            var life = GetComponent<CombatantDefeat>();
            var amplification = GetComponent<DomainAmplification>();
            return isActiveAndEnabled && health != null && health.isActiveAndEnabled && !health.IsDefeated
                && !health.IsDamageStopped && (life == null || !life.IsStopped) && Time.time >= nextFireAt
                && energy != null && castOrigin != null && slashPrefab != null
                && (punchAttack == null || !punchAttack.IsAttacking)
                && (cleaveAttack == null || !cleaveAttack.IsAttacking)
                && (amplification == null || !amplification.RestrictsTechniques);
        }

        internal Vector3 AimDirection(Vector3 aimPoint, bool spatialAim) => SpellOrb.DirectionTo(
            AimOrigin, aimPoint, spatialAim, Vector3.ProjectOnPlane(transform.forward, Vector3.up));

        public bool TryFire(Vector3 aimPoint, bool spatialAim = false)
        {
            if (DuelTechniqueRecovery.BlocksInnate(this)) return false;
            if (!CanFire()) return false;

            // Keep the simulation asset hidden; only the owner's view draws the slash.
            if (slashPrefab.GetComponentsInChildren<Renderer>(true).Length > 0
                || slashPrefab.GetComponentsInChildren<Light>(true).Length > 0
                || slashPrefab.GetComponentsInChildren<AudioSource>(true).Length > 0)
            {
                return false;
            }

            Vector3 direction = AimDirection(aimPoint, spatialAim);

            if (direction.sqrMagnitude < 0.001f || !energy.TrySpend(energyCost))
            {
                return false;
            }

            nextFireAt = Time.time + cooldown;
            LaunchSlash(transform, castOrigin.position, direction, spatialAim);
            SukunaTechniqueVoice.Play(transform, AttackKind.Dismantle);
            return true;
        }

        internal bool CanFireWorldSlash(MahoragaCombat source, Health target)
        {
            if (!isActiveAndEnabled || slashPrefab == null || target == null
                || target.IsDefeated || target.IsDamageStopped) return false;
            Vector3 origin = SlashOrigin(source);
            Vector3 offset = TargetCenter(target) - origin;
            float distance = offset.magnitude;
            return distance > .1f && distance <= slashPrefab.MaximumDistance
                && !Physics.SphereCast(origin, .2f, offset / distance, out _, distance,
                    CityArena.GeometryMask, QueryTriggerInteraction.Ignore);
        }

        internal void FireWorldSlash(MahoragaCombat source, Health target, int damage)
        {
            if (!CanFireWorldSlash(source, target)) return;
            Vector3 origin = SlashOrigin(source);
            LaunchSlash(source.transform, origin, TargetCenter(target) - origin, true, damage);
        }

        private static Vector3 SlashOrigin(MahoragaCombat source) => source.GetComponent<CharacterController>().bounds.center;
        private static Vector3 TargetCenter(Health target) => target.TryGetComponent(out CharacterController body)
            ? body.bounds.center : target.transform.position + Vector3.up;

        private void LaunchSlash(Transform source, Vector3 origin, Vector3 direction, bool spatialAim, int worldDamage = 0)
        {
            shots.RemoveAll(shot => shot == null);
            var slash = Instantiate(slashPrefab, origin, Quaternion.identity);
            if (worldDamage > 0) slash.ConfigureWorldSlash(worldDamage);
            shots.Add(slash);
            slash.Initialize(source);
            slash.Launch(direction, spatialAim);
        }

        private void OnDisable()
        {
            foreach (var slash in shots)
            {
                if (slash != null)
                {
                    slash.gameObject.SetActive(false);
                    Destroy(slash.gameObject);
                }
            }

            shots.Clear();
            // Disabling a component must not reset its paid cooldown.
        }
    }
}
