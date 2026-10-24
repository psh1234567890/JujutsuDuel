using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum DuelOutcome
    {
        Fighting,
        Victory,
        Defeat,
        Draw
    }

    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class DuelResult : MonoBehaviour
    {
        [SerializeField] private Health playerHealth;
        [SerializeField] private Health opponentHealth;
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private TMPro.TMP_Text outcomeLabel;
        [SerializeField] private TMPro.TMP_Text detailLabel;

        public DuelOutcome Outcome { get; private set; }

        private void OnEnable()
        {
            RefreshPresentation();
        }

        private void OnDisable()
        {
            if (resultPanel != null)
            {
                resultPanel.SetActive(false);
            }
        }

        private void LateUpdate()
        {
            if (Outcome != DuelOutcome.Fighting || playerHealth == null || opponentHealth == null
                || playerHealth == opponentHealth || !playerHealth.isActiveAndEnabled
                || !opponentHealth.isActiveAndEnabled)
            {
                return;
            }

            bool playerDown = playerHealth.IsDefeated;
            bool opponentDown = opponentHealth.IsDefeated;
            if (!playerDown && !opponentDown)
            {
                return;
            }

            // Read both HP states after this frame's combat, before latching the first verdict.
            Outcome = playerDown && opponentDown ? DuelOutcome.Draw
                : playerDown ? DuelOutcome.Defeat : DuelOutcome.Victory;
            // Freeze HP before cancelling actions; the surviving actor keeps its remaining HP.
            playerHealth.StopReceivingDamage();
            opponentHealth.StopReceivingDamage();
            playerHealth.GetComponent<CombatantDefeat>()?.StopCombat();
            opponentHealth.GetComponent<CombatantDefeat>()?.StopCombat();
            RefreshPresentation();
        }

        private void RefreshPresentation()
        {
            if (resultPanel != null)
            {
                resultPanel.SetActive(Outcome != DuelOutcome.Fighting);
            }

            if (outcomeLabel != null)
            {
                outcomeLabel.text = Outcome == DuelOutcome.Victory ? "VICTORY"
                    : Outcome == DuelOutcome.Defeat ? "DEFEAT"
                    : Outcome == DuelOutcome.Draw ? "DRAW" : string.Empty;
                outcomeLabel.color = Outcome == DuelOutcome.Victory ? new Color(0.25f, 0.95f, 0.65f)
                    : Outcome == DuelOutcome.Defeat ? new Color(1f, 0.4f, 0.45f) : Color.white;
            }

            if (detailLabel != null)
            {
                detailLabel.text = Outcome == DuelOutcome.Victory ? "PLAYER WINS"
                    : Outcome == DuelOutcome.Defeat ? "DUMMY WINS"
                    : Outcome == DuelOutcome.Draw ? "DOUBLE KO" : string.Empty;
            }
        }
    }
}
