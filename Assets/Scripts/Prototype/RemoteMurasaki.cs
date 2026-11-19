using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class RemoteMurasaki : MonoBehaviour
    {
        [SerializeField, Min(1)] private int damage = 80;
        [Tooltip("Damage in the current local and LAN duels. Zero uses the base damage.")]
        [SerializeField, Min(0)] private int duelDamage;
        [SerializeField, Min(0.01f)] private float blastRadius = 3f;
        [SerializeField, Min(0f)] private float warningDuration = 0.35f;
        [SerializeField, Min(0.01f)] private float lingerDuration = 0.3f;
        [SerializeField] private LineRenderer rangeLine;
        [SerializeField] private Renderer coreRenderer;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private readonly HashSet<Health> affected = new HashSet<Health>();
        private Transform owner;
        private CityBreach city;
        private AttackContext attack;
        private float startedAt;
        private bool initialized;
        private bool cancelled;
        private bool visualOnly;
        private bool burstStarted;
        private MaterialPropertyBlock coreProperties;

        public bool IsDetonated { get; private set; }
        public Transform Owner => owner;
        private float EffectiveRadius => city != null ? CityBreach.BlastRadius : blastRadius;

        public bool Initialize(Transform attacker) => Initialize(attacker, false);

        internal bool Initialize(Transform attacker, bool presentationOnly)
        {
            if (initialized || cancelled || !isActiveAndEnabled || attacker == null
                || !attacker.gameObject.activeInHierarchy)
            {
                return false;
            }

            owner = attacker;
            city = CityBreach.ForScene(gameObject.scene);
            visualOnly = presentationOnly;
            if (!visualOnly)
            {
                int castDamage = duelDamage > 0 && owner.TryGetComponent<DuelTechniqueRecovery>(out _)
                    ? duelDamage : damage;
                attack = AttackContext.Create(owner, AttackKind.RemoteMurasaki, castDamage, Vector3.zero);
            }
            startedAt = Time.time;
            initialized = true;
            coreProperties = new MaterialPropertyBlock();
            if (rangeLine != null)
            {
                rangeLine.positionCount = 64;
                rangeLine.transform.localPosition = new Vector3(0f, 0.03f - transform.position.y, 0f);
                for (int index = 0; index < rangeLine.positionCount; index++)
                {
                    float angle = index * Mathf.PI * 2f / rangeLine.positionCount;
                    rangeLine.SetPosition(index, new Vector3(Mathf.Cos(angle), 0f,
                        Mathf.Sin(angle)) * EffectiveRadius);
                }
            }

            return true;
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!initialized || cancelled)
            {
                return;
            }

            if (owner == null || !owner.gameObject.activeInHierarchy)
            {
                Destroy(gameObject);
                return;
            }

            float elapsed = Time.time - startedAt;
            if (!IsDetonated && elapsed >= warningDuration)
            {
                Detonate();
            }

            if (coreRenderer != null && !burstStarted)
            {
                float flash = IsDetonated ? 1f - Mathf.Clamp01((elapsed - warningDuration)
                    / Mathf.Max(0.01f, lingerDuration)) : 0f;
                coreProperties.SetColor(BaseColor, Color.Lerp(new Color(0.65f, 0.12f, 1f),
                    Color.white, flash));
                coreRenderer.SetPropertyBlock(coreProperties);
                coreRenderer.transform.localScale = Vector3.one * (0.5f + flash * 0.5f);
            }

            if (elapsed >= warningDuration + (burstStarted ? RemotePurpleBurst.Lifetime : lingerDuration))
            {
                Destroy(gameObject);
            }
        }

        private void Detonate()
        {
            // Commit before damage callbacks so re-entry cannot create another damage pulse.
            IsDetonated = true;
            burstStarted = RemotePurpleBurst.Spawn(transform);
            if (burstStarted)
            {
                if (rangeLine != null) rangeLine.enabled = false;
                if (coreRenderer != null) coreRenderer.enabled = false;
            }
            if (visualOnly) return;
            float radius = EffectiveRadius;
            foreach (Collider collider in Physics.OverlapSphere(transform.position, radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (cancelled || owner == null || !owner.gameObject.activeInHierarchy)
                {
                    break;
                }

                var target = collider.GetComponentInParent<Health>();
                if (target == null || !target.isActiveAndEnabled || target.IsDefeated
                    || target.transform.IsChildOf(owner) || target.IsFriendlySummonOf(owner) || !affected.Add(target))
                {
                    continue;
                }

                Vector3 direction = Vector3.ProjectOnPlane(target.transform.position - transform.position,
                    Vector3.up);
                if (direction.sqrMagnitude > radius * radius || !HasSight(target))
                {
                    continue;
                }

                target.ApplyDamage(attack.WithDirection(direction.normalized));
            }

            city?.Blast(transform.position);
        }

        private bool HasSight(Health target)
        {
            Vector3 offset = target.transform.position + Vector3.up - transform.position;
            foreach (RaycastHit hit in Physics.RaycastAll(transform.position, offset.normalized,
                offset.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<Health>() == null
                    && !hit.transform.IsChildOf(owner))
                {
                    return false;
                }
            }

            return true;
        }

        private void OnDisable()
        {
            cancelled = true;
            if (initialized && Application.isPlaying)
            {
                Destroy(gameObject);
            }
        }
    }
}
