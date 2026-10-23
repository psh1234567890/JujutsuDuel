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

        public int HitCount { get; private set; }
        public bool IsReacting { get; private set; }

        private void Awake()
        {
            health = GetComponent<Health>();
            if (visual != null)
            {
                restPosition = visual.localPosition;
            }

            if (bodyRenderer != null)
            {
                originalProperties = new MaterialPropertyBlock();
                flashProperties = new MaterialPropertyBlock();
                bodyRenderer.GetPropertyBlock(originalProperties);
                bodyRenderer.GetPropertyBlock(flashProperties);
                restColor = originalProperties.HasColor(BaseColor)
                    ? originalProperties.GetColor(BaseColor)
                    : bodyRenderer.sharedMaterial.GetColor(BaseColor);
            }
        }

        private void OnEnable()
        {
            health.Changed += OnHealthChanged;
            health.Damaged += OnDamaged;
            OnHealthChanged();
        }

        private void OnHealthChanged()
        {
            if (health.IsDefeated)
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
            return isActiveAndEnabled && health.ApplyDamage(
                AttackContext.Create(null, AttackKind.Unknown, damage, direction)).Applied;
        }

        private void OnDamaged(DamageResult result)
        {
            HitCount++;

            if (health.IsDefeated)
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

            if (visual != null)
            {
                visual.localPosition = restPosition;
            }

            if (bodyRenderer != null && originalProperties != null)
            {
                bodyRenderer.SetPropertyBlock(originalProperties);
            }
        }

        private void OnDisable()
        {
            health.Changed -= OnHealthChanged;
            health.Damaged -= OnDamaged;
            RestoreVisual();
        }
    }
}
