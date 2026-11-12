using System;
using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CursedEnergy))]
    public sealed class MahoragaSummon : MonoBehaviour
    {
        [SerializeField] private MahoragaCombat prefab;
        [SerializeField] private Health opponent;
        [SerializeField] private TMP_Text status;
        [SerializeField, Min(1)] private int cost = 200;
        private Health owner;
        private CursedEnergy energy;
        private DomainAmplification amplification;
        private bool used;

        public MahoragaCombat Active { get; private set; }

        private void Awake()
        {
            owner = GetComponent<Health>();
            energy = GetComponent<CursedEnergy>();
            amplification = GetComponent<DomainAmplification>();
        }

        public bool TrySummon() => TrySummon(opponent);
        internal void SetDuelCost() => cost = 450;

        internal bool TrySummon(Health target, Func<Health> retarget = null)
        {
            if (DuelTechniqueRecovery.BlocksInnate(this)) return false;
            if (!isActiveAndEnabled || used || prefab == null || target == null || target.IsDefeated
                || target.IsDamageStopped || owner.IsDefeated || owner.IsDamageStopped
                || PracticeSessionControls.BlocksInput(this) || (amplification != null && amplification.RestrictsTechniques))
                return false;
            var body = prefab.GetComponent<CharacterController>();
            if (!TryPosition(body, out Vector3 point) || !energy.TrySpend(cost)) return false;
            used = true;
            Active = Instantiate(prefab, point, transform.rotation);
            Active.Initialize(owner, target, amplification, retarget);
            if (target.TryGetComponent(out PracticeOpponent ai)) ai.PrioritizeSummon(Active.Health);
            return true;
        }

        internal MahoragaCombat CreatePresentation(Vector3 point, Quaternion facing)
        {
            var view = Instantiate(prefab, point, facing);
            view.enabled = false;
            view.Health.enabled = false;
            foreach (var motion in view.GetComponentsInChildren<CombatMotion>(true)) motion.enabled = false;
            foreach (var collider in view.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            return view;
        }

        private bool TryPosition(CharacterController body, out Vector3 point)
        {
            float radius = body.radius;
            float ownerRadius = TryGetComponent(out CharacterController ownerBody) ? ownerBody.radius : 0.45f;
            float clearance = Mathf.Max(1.65f, radius + ownerRadius + 0.25f);
            Vector3 lower = Vector3.up * (radius + 0.03f);
            Vector3 upper = Vector3.up * (body.height - radius + 0.03f);
            for (int i = 0; i < 4; i++)
            {
                Vector3 side = Quaternion.AngleAxis(90f * i, Vector3.up) * transform.right;
                point = transform.position + side * clearance;
                if (Physics.Raycast(point + Vector3.up, Vector3.down, out var floor, 2f + Mathf.Max(0f, point.y), Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore) && Vector3.Dot(floor.normal, Vector3.up) > 0.7f
                    && !Physics.CheckCapsule(floor.point + lower, floor.point + upper, radius,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    point = floor.point + Vector3.up * 0.03f;
                    return true;
                }
            }
            point = default;
            return false;
        }

        private void LateUpdate()
        {
            if (status == null) return;
            if (Active != null && Active.isActiveAndEnabled)
                status.text = $"마허라  {Active.Health.CurrentHealth} / {Active.Health.MaximumHealth}\n{Active.AdaptationStatus}";
            else status.text = used ? "마허라 소환 종료" : $"F  마허라 소환    주력 {cost}";
        }

        private void OnDisable()
        {
            if (Active != null && Active.isActiveAndEnabled) Active.Dismiss();
        }
    }
}
