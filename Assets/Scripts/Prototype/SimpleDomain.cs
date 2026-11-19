using System;
using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health), typeof(CursedEnergy))]
    [DefaultExecutionOrder(-175)]
    public sealed class SimpleDomain : MonoBehaviour
    {
        [SerializeField] private Material fieldMaterial;
        [SerializeField] private TMP_Text status;
        [SerializeField] private DuelDomain hostileDomain;
        [SerializeField] private bool automaticDefense;
        [SerializeField, Min(1)] private int energyCost = 50;
        [SerializeField, Min(0.5f)] private float radius = 2.5f;
        [SerializeField, Min(0.1f)] private float duration = 8f;
        [SerializeField, Min(1f)] private float domainPressure = 4f;
        [SerializeField, Min(0f)] private float cooldown = 1f;
        [SerializeField] private SimpleDomainPoseSettings activationPose = new SimpleDomainPoseSettings();

        internal const float ActivationSeconds = 1f;
        private const float PoseBlendInSeconds = .14f;
        private const float PoseBlendOutSeconds = .24f;

        private Health health;
        private CursedEnergy energy;
        private PracticeOpponent opponent;
        private SimpleDomainField field;
        private float remaining, readyAt;
        private float activationStartedAt = float.NegativeInfinity;
        private Func<Health, bool> networkPressure;
        private SimpleDomainPoseSettings savedPose;

        public bool IsActive => field != null && CanAct();
        public float Remaining => IsActive ? remaining : 0f;
        internal byte Integrity => IsActive ? (byte)Mathf.CeilToInt(remaining / duration * 100f) : (byte)0;
        internal SimpleDomainPoseSettings PoseSettings => savedPose ??= SimpleDomainPoseSettings.LoadSaved(activationPose);
        internal bool UnderPressure { get; private set; }
        internal bool BlocksMovement => CanAct() && Time.time < activationStartedAt + ActivationSeconds;
        internal float ActivationPoseWeight
        {
            get
            {
                float elapsed = Time.time - activationStartedAt;
                const float releaseAt = ActivationSeconds - PoseBlendOutSeconds;
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, PoseBlendInSeconds, elapsed))
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(releaseAt, ActivationSeconds, elapsed)));
            }
        }

        internal void PresentActivation() => activationStartedAt = Time.time;

        internal void ConfigureNetworkPressure(Func<Health, bool> pressure)
        {
            networkPressure = pressure;
            automaticDefense = false;
        }

        internal void SetHostileDomain(DuelDomain domain) => hostileDomain = domain;

        internal SimpleDomainField CreatePresentation() => SimpleDomainField.Create(transform, radius, fieldMaterial);

        private void Awake()
        {
            health = GetComponent<Health>();
            energy = GetComponent<CursedEnergy>();
            opponent = GetComponent<PracticeOpponent>();
            RefreshStatus();
        }

        private bool CanAct() => isActiveAndEnabled && health != null && health.isActiveAndEnabled
            && !health.IsDefeated && !health.IsDamageStopped;

        public bool TryToggle()
        {
            if (!CanAct() || PracticeSessionControls.BlocksInput(this)) return false;
            if (!IsActive) return TryActivate();
            End();
            return true;
        }

        public bool TryActivate()
        {
            if (!CanAct() || IsActive || PracticeSessionControls.BlocksInput(this) || Time.time < readyAt
                || fieldMaterial == null || energy == null || !energy.TrySpend(energyCost)) return false;
            remaining = duration;
            field = SimpleDomainField.Create(transform, radius, fieldMaterial);
            PresentActivation();
            GetComponent<PlayerMotor>()?.CancelDash();
            RefreshStatus();
            return true;
        }

        internal bool Blocks(AttackContext attack) => IsActive && attack.IsDomainSureHit
            && attack.Attacker != null && attack.Attacker.root != transform.root;

        private void Update()
        {
            if (!CanAct()) { End(); return; }
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            bool underPressure = networkPressure != null ? networkPressure(health)
                : hostileDomain != null && hostileDomain.Threatens(health);
            UnderPressure = underPressure;
            if (automaticDefense && underPressure && !IsActive && energy.CurrentEnergy >= energyCost
                && opponent != null && opponent.isActiveAndEnabled && !opponent.IsPassive)
                TryActivate();
            if (IsActive)
            {
                remaining = Mathf.Max(0f, remaining - Time.deltaTime * (underPressure ? domainPressure : 1f));
                if (remaining <= 0f) End();
                else field.ShowIntegrity(remaining / duration, underPressure);
            }
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (status == null) return;
            string text = IsActive ? (automaticDefense ? "상대 간이영역" : "H  간이영역")
                + $"  ·  유지 {Mathf.CeilToInt(remaining / duration * 100f)}%"
                : automaticDefense ? "" : Time.time < readyAt ? "H  간이영역  ·  다시 펼칠 준비 중"
                : $"H  간이영역  ·  주력 {energyCost}";
            if (status.text != text) status.text = text;
        }

        private void End()
        {
            if (field != null)
            {
                field.Collapse();
                field = null;
                remaining = 0f;
                readyAt = Time.time + cooldown;
            }
            RefreshStatus();
        }

        private void OnDisable() => End();
    }
}
