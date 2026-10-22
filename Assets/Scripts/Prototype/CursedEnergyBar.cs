using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class CursedEnergyBar : MonoBehaviour
    {
        [SerializeField] private CursedEnergy energy;
        [SerializeField] private RectTransform fill;
        [SerializeField] private TMPro.TMP_Text valueLabel;
        [SerializeField] private TMPro.TMP_Text statusLabel;

        private void OnEnable()
        {
            if (energy != null)
            {
                energy.Changed += Refresh;
                energy.SpendRejected += ShowRejected;
                Refresh();
            }
        }

        private void OnDisable()
        {
            if (energy != null)
            {
                energy.Changed -= Refresh;
                energy.SpendRejected -= ShowRejected;
            }
        }

        private void Refresh()
        {
            if (fill != null)
            {
                fill.anchorMax = new Vector2(
                    Mathf.Clamp01((float)energy.CurrentEnergy / energy.MaximumEnergy), 1f);
            }

            if (valueLabel != null)
            {
                valueLabel.text = $"{energy.CurrentEnergy} / {energy.MaximumEnergy}";
            }

            if (statusLabel != null)
            {
                statusLabel.text = energy.CurrentEnergy == 0 ? "ENERGY EMPTY" : "CURSED ENERGY";
                statusLabel.color = new Color(0.94f, 0.97f, 1f);
            }
        }

        private void ShowRejected()
        {
            if (statusLabel != null)
            {
                statusLabel.text = "NEED ENERGY";
                statusLabel.color = new Color(1f, 0.7f, 0.25f);
            }
        }
    }
}
