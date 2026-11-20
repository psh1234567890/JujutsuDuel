using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum PracticeOpponentMode
    {
        Sparring,
        Stationary
    }

    // Opt-in for the current practice scene. Selection lives only for this app session.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-205)]
    public sealed class PracticeOpponentOptions : MonoBehaviour
    {
        [SerializeField] private PracticeOpponent opponent;
        [SerializeField] private DuelResult duel;
        [SerializeField] private UnityEngine.UI.Button modeButton;
        [SerializeField] private TMP_Text modeLabel;
        [SerializeField] private TMP_Text hudModeLabel;

        private static PracticeOpponentOptions owner;
        private static PracticeOpponentMode selectedMode;

        internal static void SelectStartingMode(PracticeOpponentMode mode)
        {
            selectedMode = mode;
        }
        private bool originalPassive, appliedPassive, ownsPassive;

        public PracticeOpponent Opponent => opponent;
        public PracticeOpponentMode Mode => selectedMode;
        public UnityEngine.UI.Button ModeButton => modeButton;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            owner = null;
            selectedMode = PracticeOpponentMode.Sparring;
        }

        private void OnEnable()
        {
            if (owner != null && owner != this)
            {
                Debug.LogError("Another practice opponent-options controller already owns this session.", this);
                enabled = false;
                return;
            }
            if (opponent == null || duel == null)
            {
                Debug.LogError("Practice opponent options require the existing opponent and duel references.", this);
                enabled = false;
                return;
            }
            owner = this;
            originalPassive = opponent.IsPassive;
            ownsPassive = true;
            appliedPassive = originalPassive;
            if (modeButton != null) modeButton.onClick.AddListener(CycleMode);
            TrySetMode(selectedMode);
            RefreshInteractable();
        }

        private void CycleMode()
        {
            TrySetMode(selectedMode == PracticeOpponentMode.Sparring
                ? PracticeOpponentMode.Stationary : PracticeOpponentMode.Sparring);
        }

        public bool TrySetMode(PracticeOpponentMode mode)
        {
            if (!isActiveAndEnabled || owner != this || !ownsPassive || opponent == null || duel == null
                || duel.Outcome != DuelOutcome.Fighting || duel.IsRestarting
                || (mode != PracticeOpponentMode.Sparring && mode != PracticeOpponentMode.Stationary)) return false;
            bool passive = mode == PracticeOpponentMode.Stationary;
            opponent.SetPassive(passive);
            selectedMode = mode;
            appliedPassive = passive;
            if (modeLabel != null)
                modeLabel.text = passive ? "상대: 고정 표적" : "상대: 자동 대전";
            if (hudModeLabel != null)
                hudModeLabel.text = passive ? "고정 표적: 이동·공격 정지" : "자동 대전: 컴퓨터 작동 중";
            RefreshInteractable();
            return true;
        }

        private void LateUpdate()
        {
            RefreshInteractable();
        }

        private void RefreshInteractable()
        {
            if (modeButton != null)
                modeButton.interactable = ownsPassive && owner == this && duel != null
                    && duel.Outcome == DuelOutcome.Fighting && !duel.IsRestarting;
        }

        private void OnDisable()
        {
            if (modeButton != null)
            {
                modeButton.onClick.RemoveListener(CycleMode);
                modeButton.interactable = false;
            }
            if (ownsPassive && opponent != null && opponent.IsPassive == appliedPassive)
                opponent.SetPassive(originalPassive);
            ownsPassive = false;
            if (owner == this) owner = null;
        }
    }
}
