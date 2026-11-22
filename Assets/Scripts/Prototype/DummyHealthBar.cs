using UnityEngine;
using UnityEngine.UI;
using TMPro;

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

        private string duelPrefix;
        private bool duelStyled;
        private Color fullColor;
        internal Health Target => targetHealth;
        internal RectTransform GaugeFill => fill;
        internal TMP_Text GaugeValue => healthLabel;

        internal void ConfigureForDuel(bool own, bool gojo)
        {
            duelStyled = true;
            duelPrefix = own ? "내 체력" : "상대 체력";
            fullColor = CombatVitalsStyle.CharacterColor(gojo);
            CombatVitalsStyle.Configure((RectTransform)transform, fill, statusLabel, healthLabel,
                own ? Vector2.zero : new Vector2(.5f, 1f),
                own ? new Vector2(24f, 96f) : new Vector2(0f, -45f), fullColor);
            if (targetHealth != null) Refresh();
        }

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
                if (duelStyled && fill.TryGetComponent(out Image image))
                    image.color = ratio <= .25f ? CombatVitalsStyle.LowHealth : fullColor;
            }

            if (healthLabel != null)
            {
                healthLabel.text = $"{targetHealth.CurrentHealth} / {targetHealth.MaximumHealth}";
            }

            if (statusLabel != null)
            {
                statusLabel.text = targetHealth.IsDefeated ? "전투 불능"
                    : duelStyled ? duelPrefix + " / " + KoreanGameText.Name(aliveLabel) : KoreanGameText.Name(aliveLabel);
                if (duelStyled) statusLabel.color = targetHealth.IsDefeated ? CombatVitalsStyle.LowHealth : Color.white;
            }
        }
    }

    internal static class CombatVitalsStyle
    {
        internal static readonly Color Panel = new Color32(12, 19, 32, 230);
        internal static readonly Color Track = new Color32(43, 48, 65, 255);
        internal static readonly Color Energy = new Color32(168, 143, 255, 255);
        internal static readonly Color LowHealth = new Color32(255, 178, 73, 255);
        internal static Color CharacterColor(bool gojo) => gojo
            ? new Color32(125, 199, 255, 255) : new Color32(255, 133, 155, 255);

        internal static void Configure(RectTransform panel, RectTransform fill, TMP_Text heading, TMP_Text value,
            Vector2 anchor, Vector2 position, Color fillColor)
        {
            panel.anchorMin = panel.anchorMax = panel.pivot = anchor;
            panel.anchoredPosition = position;
            panel.sizeDelta = new Vector2(320f, 62f);
            if (panel.TryGetComponent(out Image bg)) { bg.color = Panel; bg.raycastTarget = false; }
            if (fill != null)
            {
                if (fill.parent is RectTransform track)
                {
                    track.anchorMin = Vector2.zero;
                    track.anchorMax = Vector2.right;
                    track.pivot = new Vector2(.5f, 0f);
                    track.anchoredPosition = new Vector2(0f, 10f);
                    track.sizeDelta = new Vector2(-24f, 13f);
                    if (track.TryGetComponent(out Image image)) { image.color = Track; image.raycastTarget = false; }
                }
                if (fill.TryGetComponent(out Image foreground))
                {
                    foreground.color = fillColor;
                    foreground.raycastTarget = false;
                }
            }
            Label(heading, new Vector2(0f, 1f), new Vector2(12f, -6f), new Vector2(165f, 26f), TextAlignmentOptions.Left, 16f);
            Label(value, Vector2.one, new Vector2(-12f, -6f), new Vector2(135f, 26f), TextAlignmentOptions.Right, 17f);
        }

        private static void Label(TMP_Text label, Vector2 anchor, Vector2 position, Vector2 size,
            TextAlignmentOptions alignment, float fontSize)
        {
            if (label == null) return;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            label.color = Color.white;
            label.margin = Vector4.zero;
            label.alignment = alignment;
            label.fontSize = fontSize;
            label.enableAutoSizing = false;
            label.raycastTarget = false;
        }
    }
}
