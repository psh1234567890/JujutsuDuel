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

        public bool HasActiveShots => shots.Exists(shot => shot != null && shot.gameObject.activeInHierarchy);

        private void Awake()
        {
            health = GetComponent<Health>();
        }

        public bool TryFire(Vector3 aimPoint, bool spatialAim = false)
        {
            var life = GetComponent<CombatantDefeat>();
            var amplification = GetComponent<DomainAmplification>();
            if (!isActiveAndEnabled || health == null || !health.isActiveAndEnabled || health.IsDefeated
                || health.IsDamageStopped || (life != null && life.IsStopped) || Time.time < nextFireAt
                || energy == null || castOrigin == null || slashPrefab == null
                || (punchAttack != null && punchAttack.IsAttacking)
                || (cleaveAttack != null && cleaveAttack.IsAttacking)
                || (amplification != null && amplification.RestrictsTechniques))
            {
                return false;
            }

            // A flight asset cannot reveal its path through renderers, lights or travelling audio.
            if (slashPrefab.GetComponentsInChildren<Renderer>(true).Length > 0
                || slashPrefab.GetComponentsInChildren<Light>(true).Length > 0
                || slashPrefab.GetComponentsInChildren<AudioSource>(true).Length > 0)
            {
                return false;
            }

            Vector3 direction = aimPoint - castOrigin.position;
            if (!spatialAim) direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f)
            {
                direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            }

            if (direction.sqrMagnitude < 0.001f || !energy.TrySpend(energyCost))
            {
                return false;
            }

            nextFireAt = Time.time + cooldown;
            shots.RemoveAll(shot => shot == null);
            var slash = Instantiate(slashPrefab, castOrigin.position, Quaternion.identity);
            shots.Add(slash);
            slash.Initialize(transform);
            slash.Launch(direction, spatialAim);
            return true;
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
