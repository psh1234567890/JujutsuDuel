using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum PracticeFrameMode
    {
        DisplaySync,
        Limit60,
        Limit120,
        Unlimited
    }

    // Opt-in for this practice scene, not a permanent ProjectSettings edit.
    // Session selection survives scene restarts, but no PlayerPrefs/files are written.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-210)]
    public sealed class PracticeFramePacing : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Button modeButton;
        [SerializeField] private TMP_Text modeLabel;
        private static PracticeFramePacing owner;
        private static PracticeFrameMode selectedMode;
        private int previousTarget, previousVsync, appliedTarget, appliedVsync;
        private bool ownsSettings;

        public PracticeFrameMode Mode => selectedMode;
        public bool IsOwner => ownsSettings && owner == this;
        public UnityEngine.UI.Button ModeButton => modeButton;
        public int RequestedFrameRate => appliedTarget;
        public int RequestedVsync => appliedVsync;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            owner = null;
            selectedMode = PracticeFrameMode.DisplaySync;
        }

        private void OnEnable()
        {
            if (owner != null && owner != this)
            {
                Debug.LogError("Another practice frame-pacing controller already owns the global settings.", this);
                enabled = false;
                return;
            }
            owner = this;
            previousTarget = Application.targetFrameRate;
            previousVsync = QualitySettings.vSyncCount;
            ownsSettings = true;
            if (modeButton != null) modeButton.onClick.AddListener(CycleMode);
            TrySetMode(selectedMode);
        }

        public void CycleMode()
        {
            TrySetMode((PracticeFrameMode)(((int)selectedMode + 1) % 4));
        }

        public bool TrySetMode(PracticeFrameMode mode)
        {
            if (!isActiveAndEnabled || !IsOwner || (int)mode < 0 || (int)mode > 3) return false;
            selectedMode = mode;
            appliedVsync = mode == PracticeFrameMode.DisplaySync ? 1 : 0;
            appliedTarget = mode == PracticeFrameMode.Limit60 ? 60
                : mode == PracticeFrameMode.Limit120 ? 120 : -1;
            QualitySettings.vSyncCount = appliedVsync;
            Application.targetFrameRate = appliedTarget;
            if (modeLabel != null)
            {
                modeLabel.text = "화면 설정: " + (mode == PracticeFrameMode.DisplaySync ? "수직 동기화"
                    : mode == PracticeFrameMode.Limit60 ? "초당 60프레임 제한"
                    : mode == PracticeFrameMode.Limit120 ? "초당 120프레임 제한" : "프레임 제한 없음");
            }
            return true;
        }

        private void OnDisable()
        {
            if (modeButton != null) modeButton.onClick.RemoveListener(CycleMode);
            if (ownsSettings)
            {
                // The values form one policy: VSync can override a numeric cap.
                // Restore atomically only while the whole policy is still ours.
                if (Application.targetFrameRate == appliedTarget && QualitySettings.vSyncCount == appliedVsync)
                {
                    Application.targetFrameRate = previousTarget;
                    QualitySettings.vSyncCount = previousVsync;
                }
                ownsSettings = false;
            }
            if (owner == this) owner = null;
        }
    }
}
