using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class DummyHealthBar : MonoBehaviour
    {
        [SerializeField] private Health targetHealth;
        [SerializeField] private RectTransform fill;
        [SerializeField] private TMPro.TMP_Text healthLabel;
        [SerializeField] private TMPro.TMP_Text statusLabel;
        [SerializeField] private string aliveLabel = "DUMMY";

        private void OnEnable()
        {
            if (targetHealth != null)
            {
                targetHealth.Changed += Refresh;
                Refresh();
            }
        }

        private void OnDisable()
        {
            if (targetHealth != null)
            {
                targetHealth.Changed -= Refresh;
            }
        }

        private void Refresh()
        {
            if (fill != null)
            {
                float ratio = (float)targetHealth.CurrentHealth / targetHealth.MaximumHealth;
                fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
            }

            if (healthLabel != null)
            {
                healthLabel.text = $"{targetHealth.CurrentHealth} / {targetHealth.MaximumHealth}";
            }

            if (statusLabel != null)
            {
                statusLabel.text = targetHealth.IsDefeated ? "전투 불능" : KoreanGameText.Name(aliveLabel);
            }
        }
    }
}
