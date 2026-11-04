using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public sealed class DummyHitReaction : MonoBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField, Min(0.01f)] private float reactionDuration = 0.22f;
        [SerializeField, Min(0f)] private float recoilDistance = 0.16f;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private MaterialPropertyBlock originalProperties;
        private MaterialPropertyBlock flashProperties;
        private Vector3 restPosition;
        private Vector3 recoilDirection;
        private Color restColor;
        private float hitAt;
        private Health health;
        private Health subscribedHealth;
        private Transform cachedVisual;
        private Renderer cachedRenderer;

        public int HitCount { get; private set; }
        public bool IsReacting { get; private set; }

        private void Awake()
        {
            health = GetComponent<Health>();
            EnsureVisualState();
        }

        private void EnsureVisualState()
        {
            // References may be assigned after Awake or replaced while this component is live.
            // Restore the previous target before capturing the new target's own rest state.
            if (cachedVisual != visual)
            {
                if (cachedVisual != null) cachedVisual.localPosition = restPosition;
                cachedVisual = visual;
                if (cachedVisual != null) restPosition = cachedVisual.localPosition;
            }

            if (cachedRenderer != bodyRenderer
                || (bodyRenderer != null && (originalProperties == null || flashProperties == null)))
            {
                if (cachedRenderer != null && originalProperties != null)
                    cachedRenderer.SetPropertyBlock(originalProperties);
                cachedRenderer = bodyRenderer;
                originalProperties = null;
                flashProperties = null;
                if (cachedRenderer != null)
                {
                    originalProperties = new MaterialPropertyBlock();
                    flashProperties = new MaterialPropertyBlock();
                    cachedRenderer.GetPropertyBlock(originalProperties);
                    cachedRenderer.GetPropertyBlock(flashProperties);
                    var material = cachedRenderer.sharedMaterial;
                    restColor = originalProperties.HasColor(BaseColor)
                        ? originalProperties.GetColor(BaseColor)
                        : material != null && material.HasProperty(BaseColor)
                            ? material.GetColor(BaseColor) : Color.white;
                }
            }
        }

        private void OnEnable()
        {
            UnsubscribeHealth();
            health = GetComponent<Health>();
            EnsureVisualState();
            if (health == null) return;
            subscribedHealth = health;
            health.Changed += OnHealthChanged;
            health.Damaged += OnDamaged;
            OnHealthChanged();
        }

        private void OnHealthChanged()
        {
            EnsureVisualState();
            if (health != null && health.IsDefeated)
            {
                RestoreVisual();

                if (bodyRenderer != null)
                {
                    flashProperties.SetColor(BaseColor, new Color(0.22f, 0.25f, 0.30f));
                    bodyRenderer.SetPropertyBlock(flashProperties);
                }
            }
        }

        public bool ReceiveHit(int damage, Vector3 direction)
        {
            return isActiveAndEnabled && health != null && health.ApplyDamage(
                AttackContext.Create(null, AttackKind.Unknown, damage, direction)).Applied;
        }

        private void OnDamaged(DamageResult result)
        {
            EnsureVisualState();
            HitCount++;

            if (health == null || health.IsDefeated)
            {
                return;
            }

            IsReacting = true;
            hitAt = Time.time;
            Vector3 direction = result.Attack.Direction;
            direction.y = 0f;
            recoilDirection = transform.InverseTransformDirection(direction.normalized);
            ApplyReaction(0f);
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (!IsReacting)
            {
                return;
            }

            float progress = (Time.time - hitAt) / reactionDuration;

            if (progress >= 1f)
            {
                RestoreVisual();
                return;
            }

            ApplyReaction(progress);
        }

        private void ApplyReaction(float progress)
        {
            EnsureVisualState();
            if (visual != null)
            {
                visual.localPosition = restPosition
                    + recoilDirection * (Mathf.Sin(progress * Mathf.PI) * recoilDistance);
            }

            if (bodyRenderer != null)
            {
                flashProperties.SetColor(BaseColor, Color.Lerp(Color.white, restColor, progress));
                bodyRenderer.SetPropertyBlock(flashProperties);
            }
        }

        private void RestoreVisual()
        {
            IsReacting = false;

            if (cachedVisual != null)
            {
                cachedVisual.localPosition = restPosition;
            }

            if (cachedRenderer != null && originalProperties != null)
            {
                cachedRenderer.SetPropertyBlock(originalProperties);
            }
        }

        private void UnsubscribeHealth()
        {
            if (subscribedHealth == null) return;
            subscribedHealth.Changed -= OnHealthChanged;
            subscribedHealth.Damaged -= OnDamaged;
            subscribedHealth = null;
        }

        private void OnDisable()
        {
            UnsubscribeHealth();
            RestoreVisual();
        }
    }
}
