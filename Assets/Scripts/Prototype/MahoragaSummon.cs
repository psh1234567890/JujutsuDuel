using System;
using JujutsuDuel.Diagnostics;
using TMPro;
using UnityEngine;
using Phenomenon = JujutsuDuel.Prototype.MahoragaAdaptation.Phenomenon;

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
        private MahoragaAdaptation borrowed;
        private MahoragaWheelLevelFollow borrowedView;
        private DuelDomain voidExposure;
        private Func<Health> emergencyRetarget;
        private bool used;
        private CombatStatusPanel statusPanel;

        public MahoragaCombat Active { get; private set; }
        internal string BorrowedStatus => borrowed?.Status(AdaptationPaused) ?? string.Empty;
        internal MahoragaAdaptation CurrentAdaptation =>
            Active != null && Active.isActiveAndEnabled ? Active.Adaptation : borrowed;
        internal ulong AdaptationSnapshot => CurrentAdaptation?.PackSnapshot(AdaptationPaused,
            Active != null && Active.isActiveAndEnabled) ?? 0UL;
        internal float BorrowedAngle => borrowed?.WheelAngle ?? 0f;
        private bool AdaptationPaused => amplification != null && amplification.IsActive;
        private bool CanObserve => borrowed != null && isActiveAndEnabled && !AdaptationPaused
            && !owner.IsDefeated && !owner.IsDamageStopped;

        private void Awake()
        {
            owner = GetComponent<Health>();
            energy = GetComponent<CursedEnergy>();
            amplification = GetComponent<DomainAmplification>();
            owner.Damaged += ObserveDamage;
        }

        private bool CanUseTechnique() => isActiveAndEnabled && !used && prefab != null
            && !owner.IsDefeated && !owner.IsDamageStopped && !PracticeSessionControls.BlocksInput(this)
            && !DuelTechniqueRecovery.BlocksInnate(this) && (amplification == null || !amplification.RestrictsTechniques);

        internal bool TryBorrowWheel()
        {
            if (borrowed != null || !CanUseTechnique() || !energy.TrySpend(cost)) return false;
            borrowed = new MahoragaAdaptation();
            PresentBorrowedWheel(true, 0f);
            return true;
        }

        private void ObserveDamage(DamageResult result) => ObserveBorrowedAttack(result.Attack);

        internal void ObserveBorrowedAttack(AttackContext attack)
        {
            if (!CanObserve || attack.Attacker == null || attack.Attacker.root == transform.root) return;
            if (attack.Kind == AttackKind.Ao) borrowed.ObserveBlue(attack.ExposureId);
            else if (attack.Kind == AttackKind.Aka) borrowed.Observe(Phenomenon.Red);
        }

        internal void ObserveInfinity()
        {
            if (CanObserve) borrowed.Observe(Phenomenon.Infinity);
        }

        internal void SetEmergencyRetarget(Func<Health> retarget) => emergencyRetarget = retarget;

        internal void ObserveUnlimitedVoid(DuelDomain domain, bool newExposure)
        {
            if (borrowed == null) return;
            voidExposure = domain;
            if (CanObserve && (newExposure || !borrowed.HasObserved(Phenomenon.UnlimitedVoid)))
                borrowed.Observe(Phenomenon.UnlimitedVoid);
        }

        internal void PresentBorrowedWheel(bool visible, float angle)
        {
            if (visible && borrowedView == null && prefab != null)
                borrowedView = prefab.CreateBorrowedWheel(transform);
            if (borrowedView == null) return;
            if (borrowedView.gameObject.activeSelf != visible) borrowedView.gameObject.SetActive(visible);
            if (visible) borrowedView.SetSpin(angle);
        }

        public bool TrySummon() => TrySummon(opponent);

        internal bool TrySummon(Health target, Func<Health> retarget = null)
        {
            if (!CanUseTechnique() || target == null || target.IsDefeated || target.IsDamageStopped)
                return false;
            var body = prefab.GetComponent<CharacterController>();
            if (!TryPosition(body, out Vector3 point) || (borrowed == null && !energy.TrySpend(cost))) return false;
            SpawnAt(target, point, retarget);
            return true;
        }

        private void SpawnAt(Health target, Vector3 point, Func<Health> retarget)
        {
            used = true;
            Active = Instantiate(prefab, point, transform.rotation);
            Active.Initialize(owner, target, amplification, retarget, borrowed);
            borrowed = null;
            voidExposure = null;
            PresentBorrowedWheel(false, 0f);
            if (target.TryGetComponent(out PracticeOpponent ai)) ai.PrioritizeSummon(Active.Health);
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

        private bool TryPosition(CharacterController body, out Vector3 point, bool stayNearOwner = false)
        {
            float radius = body.radius * body.transform.lossyScale.x;
            float ownerRadius = TryGetComponent(out CharacterController ownerBody) ? ownerBody.radius : 0.45f;
            float clearance = Mathf.Max(1.65f, radius + ownerRadius + 0.25f);
            Vector3 lower = Vector3.up * (radius + 0.03f);
            Vector3 upper = Vector3.up * (body.height * body.transform.lossyScale.y - radius + 0.03f);
            bool airSpawn = stayNearOwner && PlayerMotor.IsAboveSurface(transform.position);
            var barriers = FindObjectsByType<DuelDomain>();
            Vector3 ownerCenter = ownerBody != null ? ownerBody.bounds.center : transform.position + Vector3.up;
            // Prefer the original nearby positions before widening the search.
            for (int ring = 1; ring <= 3; ring++)
            for (int i = 0; i < 4; i++)
            {
                Vector3 side = Quaternion.AngleAxis(90f * i, Vector3.up) * transform.right;
                point = transform.position + side * (clearance * ring);
                if (!airSpawn)
                {
                    if (!Physics.Raycast(point + Vector3.up, Vector3.down, out var floor,
                            2f + Mathf.Max(0f, point.y), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        || floor.normal.y <= .7f) continue;
                    point = floor.point + Vector3.up * .03f;
                }

                Vector3 lowerEnd = point + lower;
                Vector3 upperEnd = point + upper;
                if (Physics.CheckCapsule(lowerEnd, upperEnd, radius, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore)) continue;
                bool blocked = false;
                foreach (DuelDomain barrier in barriers)
                {
                    if (barrier.gameObject.scene != gameObject.scene || !barrier.HasClosedBarrier
                        || (!barrier.IsCasting && !barrier.IsActive)) continue;
                    Vector3 center = (lowerEnd + upperEnd) * .5f;
                    if (!barrier.CrossesBarrier(lowerEnd, upperEnd, radius)
                        && barrier.Contains(center) == barrier.Contains(ownerCenter)) continue;
                    blocked = true;
                    break;
                }
                if (!blocked) return true;
            }
            point = default;
            return false;
        }

        private void Update()
        {
            if (borrowed == null) return;
            if (owner.IsDefeated || owner.IsDamageStopped)
            {
                borrowed = null;
                PresentBorrowedWheel(false, 0f);
                return;
            }
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!AdaptationPaused)
            {
                borrowed.Tick(Time.deltaTime);
                if (borrowed.StageOf(Phenomenon.UnlimitedVoid) >= MahoragaAdaptation.VoidMastery
                    && TryBreakUnlimitedVoid()) return;
            }
            PresentBorrowedWheel(true, BorrowedAngle);
        }

        private bool TryBreakUnlimitedVoid()
        {
            DuelDomain domain = voidExposure;
            if (used || prefab == null || domain == null || !domain.IsLocking(owner)
                || !TryPosition(prefab.GetComponent<CharacterController>(), out Vector3 point, stayNearOwner: true))
                return false;
            SpawnAt(domain.Caster, point, emergencyRetarget);
            Active.BreakUnlimitedVoid(domain);
            return true;
        }

        private void LateUpdate()
        {
            if (status == null) return;
            if (statusPanel == null)
                statusPanel = new CombatStatusPanel(status, "Mahoraga Detail HUD",
                    Vector2.one, new Vector2(-24f, -140f), 330f,
                    status.transform.parent.name == "Mahoraga HUD"
                        ? (RectTransform)status.transform.parent : null,
                    capacity: 1 + MahoragaAdaptation.MaximumEntries);
            if (Active != null && Active.isActiveAndEnabled)
            {
                var hp = Active.Health;
                DrawAllAdaptations(Active.Adaptation, 1, "마허라 / 소환 중",
                    CombatVitalsStyle.CharacterColor(false));
                statusPanel.Row(0, $"HP {hp.CurrentHealth}/{hp.MaximumHealth}",
                    (float)hp.CurrentHealth / hp.MaximumHealth,
                    CombatVitalsStyle.CharacterColor(false));
            }
            else if (borrowed != null)
            {
                DrawAllAdaptations(borrowed, 0, "법진 / F 소환 주력 0",
                    CombatVitalsStyle.Energy);
            }
            else
            {
                bool enough = energy != null && energy.CurrentEnergy >= cost;
                statusPanel.Title(used ? "마허라 소환 종료" : $"F 소환 / N 법진 / 주력 {cost}",
                    used || !enough ? CombatVitalsStyle.LowHealth : Color.white, 0);
            }
        }

        private void DrawAllAdaptations(MahoragaAdaptation model, int startRow,
            string heading, Color headingColor)
        {
            int count = model.ObservedCount;
            bool paused = AdaptationPaused;
            statusPanel.Title(heading + (paused ? " / 적응 일시 정지" : ""),
                headingColor, startRow + Mathf.Max(1, count));
            if (count == 0)
            {
                statusPanel.Row(startRow, "관측 대기", -1f, Color.white);
                return;
            }

            int row = startRow;
            foreach (var phenomenon in MahoragaAdaptation.DisplayOrder)
            {
                if (!model.TryProgress(phenomenon, out int stage, out int limit, out float remaining))
                    continue;
                bool complete = stage >= limit;
                float partial = complete ? 1f
                    : 1f - Mathf.Clamp01(remaining / MahoragaAdaptation.StageSeconds);
                float ratio = (stage + partial) / limit;
                string state = complete ? "적응 완료"
                    : paused ? $"일시 정지 {remaining:0.0}s"
                    : $"다음 단계 {remaining:0.0}s";
                statusPanel.Row(row++,
                    $"{MahoragaAdaptation.DisplayName(phenomenon)} {stage}/{limit}  |  {state}",
                    ratio, complete ? CombatVitalsStyle.Energy : CombatVitalsStyle.LowHealth);
            }
        }

        private void OnDisable()
        {
            borrowed = null;
            PresentBorrowedWheel(false, 0f);
            if (Active != null && Active.isActiveAndEnabled) Active.Dismiss();
        }

        private void OnDestroy()
        {
            if (owner != null) owner.Damaged -= ObserveDamage;
        }
    }
}
