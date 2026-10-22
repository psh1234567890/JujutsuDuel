using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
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

        public int HitCount { get; private set; }
        public bool IsReacting { get; private set; }

        private void Awake()
        {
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

        public void ReceivePunch(Vector3 direction)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            HitCount++;
            IsReacting = true;
            hitAt = Time.time;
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
            RestoreVisual();
        }
    }
}
