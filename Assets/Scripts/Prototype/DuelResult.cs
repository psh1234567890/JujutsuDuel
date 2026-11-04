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
        [SerializeField] private TMPro.TMP_Text restartLabel;
        [SerializeField] private string playerName = "PLAYER";
        [SerializeField] private string opponentName = "DUMMY";

        public DuelOutcome Outcome { get; private set; }
        public bool IsRestarting { get; private set; }

        private void Update()
        {
            if (PracticeSessionControls.BlocksInput(this)) return;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            {
                TryRestart();
            }
        }

        public bool TryRestart()
        {
            if (!isActiveAndEnabled || Outcome == DuelOutcome.Fighting || IsRestarting)
            {
                return false;
            }

            return RestartScene();
        }

        public bool TryRestartPractice()
        {
            if (!isActiveAndEnabled || Outcome != DuelOutcome.Fighting || IsRestarting
                || !PracticeSessionControls.IsSimulationPaused(this)) return false;
            return RestartScene();
        }

        private bool RestartScene()
        {
            var scene = gameObject.scene;
            if (scene.buildIndex < 0 || !Application.CanStreamedLevelBeLoaded(scene.buildIndex))
            {
                if (restartLabel != null)
                {
                    restartLabel.text = "다시 시작할 수 없습니다";
                }

                return false;
            }

            // Recreate scene-owned state together; repeated presses cannot queue another load.
            IsRestarting = true;
            UnityEngine.AsyncOperation operation;
            try
            {
                operation = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene.buildIndex,
                    UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
            catch (System.Exception error)
            {
                IsRestarting = false;
                RefreshPresentation();
                Debug.LogWarning("Practice restart request failed: " + error.Message, this);
                return false;
            }
            if (operation == null)
            {
                IsRestarting = false;
                RefreshPresentation();
                return false;
            }

            // Only an accepted scene load may freeze the old round. A rejected
            // request must leave HP/action state playable and cannot cancel a hit.
            StopIncomingCombat();
            RefreshPresentation();
            return true;
        }

        private void StopIncomingCombat()
        {
            // Freeze both HP stores before cancellation can invoke other gameplay callbacks.
            if (playerHealth != null) playerHealth.StopReceivingDamage();
            if (opponentHealth != null) opponentHealth.StopReceivingDamage();
            if (playerHealth != null) playerHealth.GetComponent<CombatantDefeat>()?.StopCombat();
            if (opponentHealth != null && opponentHealth != playerHealth)
                opponentHealth.GetComponent<CombatantDefeat>()?.StopCombat();
        }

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
            StopIncomingCombat();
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
                outcomeLabel.text = Outcome == DuelOutcome.Victory ? "승리"
                    : Outcome == DuelOutcome.Defeat ? "패배"
                    : Outcome == DuelOutcome.Draw ? "무승부" : string.Empty;
                outcomeLabel.color = Outcome == DuelOutcome.Victory ? new Color(0.25f, 0.95f, 0.65f)
                    : Outcome == DuelOutcome.Defeat ? new Color(1f, 0.4f, 0.45f) : Color.white;
            }

            if (detailLabel != null)
            {
                detailLabel.text = Outcome == DuelOutcome.Victory ? KoreanGameText.Name(playerName) + " 승리"
                    : Outcome == DuelOutcome.Defeat ? KoreanGameText.Name(opponentName) + " 승리"
                    : Outcome == DuelOutcome.Draw ? "동시 전투 불능" : string.Empty;
            }

            if (restartLabel != null)
            {
                restartLabel.text = IsRestarting ? "다시 시작하는 중..."
                    : Outcome == DuelOutcome.Fighting ? string.Empty : "R 키로 다시 대전";
            }
        }
    }
}
