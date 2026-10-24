using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class PunchAttack : MonoBehaviour
    {
        [SerializeField] private Transform fist;
        [SerializeField, Min(0.01f)] private float windup = 0.12f;
        [SerializeField, Min(0.01f)] private float recovery = 0.30f;
        [SerializeField] private Vector3 hitCenter = new Vector3(0f, 1.1f, 0.95f);
        [SerializeField, Min(0.01f)] private float hitRadius = 0.55f;
        [SerializeField, Min(1)] private int damage = 20;
        [SerializeField] private CursedEnergy energy;
        [SerializeField, Min(1)] private int empoweredCost = 20;
        [SerializeField, Min(1)] private int empoweredDamage = 35;
        [SerializeField] private HeldSpell aoSpell;
        [SerializeField] private HeldSpell akaSpell;
        [SerializeField] private MurasakiSpell murasakiSpell;
        [SerializeField] private CleaveAttack cleaveAttack;

        private readonly HashSet<Health> struckTargets = new HashSet<Health>();
        private Vector3 fistRestPosition;
        private float startedAt;
        private bool hitResolved;
        private AttackContext attack;
        private Renderer fistRenderer;
        private MaterialPropertyBlock originalFistProperties;
        private MaterialPropertyBlock empoweredFistProperties;

        public bool IsAttacking { get; private set; }
        public bool IsEmpowered { get; private set; }
        // Read-only presentation timing. Hit resolution remains owned by this component.
        public float WindupDuration => windup;
        public float RecoveryDuration => recovery;
        public float AttackElapsed => IsAttacking ? Mathf.Max(0f, Time.time - startedAt) : 0f;

        private void Awake()
        {
            if (fist != null)
            {
                fistRestPosition = fist.localPosition;
                fistRenderer = fist.GetComponent<Renderer>();

                if (fistRenderer != null)
                {
                    originalFistProperties = new MaterialPropertyBlock();
                    empoweredFistProperties = new MaterialPropertyBlock();
                    fistRenderer.GetPropertyBlock(originalFistProperties);
                    fistRenderer.GetPropertyBlock(empoweredFistProperties);
                    empoweredFistProperties.SetColor("_BaseColor", new Color(1f, 0.65f, 0.12f));
                }
            }
        }

        // Input and future controllers request a punch; this component owns its timing.
        public bool TryPunch(bool empowered = false)
        {
            if (!isActiveAndEnabled || IsAttacking || (cleaveAttack != null && cleaveAttack.IsAttacking)
                || (aoSpell != null && aoSpell.State == SpellState.Holding)
                || (akaSpell != null && akaSpell.State == SpellState.Holding)
                || (murasakiSpell != null && murasakiSpell.State == SpellState.Holding))
            {
                return false;
            }

            // Prototype rule: spend once on an accepted start, including misses.
            if (empowered && (energy == null || !energy.TrySpend(empoweredCost)))
            {
                return false;
            }

            IsEmpowered = empowered;
            attack = AttackContext.Create(transform,
                empowered ? AttackKind.EmpoweredPunch : AttackKind.BasicPunch,
                empowered ? empoweredDamage : damage, transform.forward);
            IsAttacking = true;
            startedAt = Time.time;
            hitResolved = false;

            if (fistRenderer != null)
            {
                fistRenderer.SetPropertyBlock(empowered
                    ? empoweredFistProperties : originalFistProperties);
            }

            return true;
        }

        private void LateUpdate()
        {
            if (!IsAttacking)
            {
                return;
            }

            float elapsed = Time.time - startedAt;

            if (!hitResolved && elapsed >= windup)
            {
                hitResolved = true;
                ResolveHit();
            }

            float extension = elapsed <= windup
                ? elapsed / windup
                : 1f - (elapsed - windup) / recovery;

            if (fist != null)
            {
                Vector3 extendedPosition = new Vector3(0.18f, hitCenter.y, hitCenter.z + 0.15f);
                fist.localPosition = Vector3.Lerp(fistRestPosition, extendedPosition,
                    Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(extension)));
            }

            if (elapsed >= windup + recovery)
            {
                IsAttacking = false;
                IsEmpowered = false;
                RestoreFist();
            }
        }

        private void ResolveHit()
        {
            // Aiming can change during windup; the hit uses the current facing as before.
            attack = attack.WithDirection(transform.forward);
            Vector3 origin = transform.position + Vector3.up * hitCenter.y;
            Vector3 center = transform.TransformPoint(hitCenter);
            Collider[] colliders = Physics.OverlapSphere(center, hitRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            struckTargets.Clear();

            foreach (Collider candidate in colliders)
            {
                Health target = candidate.GetComponentInParent<Health>();

                if (target == null || !target.isActiveAndEnabled
                    || target.transform.root == transform.root || struckTargets.Contains(target))
                {
                    continue;
                }

                Vector3 toTarget = candidate.ClosestPoint(origin) - origin;

                if (Vector3.Dot(toTarget, transform.forward) <= 0f)
                {
                    continue;
                }

                // A wall or another solid object between the body and target blocks the punch.
                if (Physics.Raycast(origin, toTarget.normalized, out RaycastHit obstruction,
                    toTarget.magnitude + 0.02f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)
                    && obstruction.collider.GetComponentInParent<Health>() != target)
                {
                    continue;
                }

                struckTargets.Add(target);
                target.ApplyDamage(attack);
            }
        }

        private void OnDisable()
        {
            IsAttacking = false;
            IsEmpowered = false;
            RestoreFist();
        }

        private void RestoreFist()
        {

            if (fist != null)
            {
                fist.localPosition = fistRestPosition;
            }

            if (fistRenderer != null && originalFistProperties != null)
            {
                fistRenderer.SetPropertyBlock(originalFistProperties);
            }
        }

        private void OnDrawGizmosSelected()
        {
            // Editor-only range guide; the game view never renders a hitbox.
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            Gizmos.DrawWireSphere(transform.TransformPoint(hitCenter), hitRadius);
        }
    }
}
