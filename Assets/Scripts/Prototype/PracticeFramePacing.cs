using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum PracticeFrameMode
    {
        DisplaySync,
        Limit60,
        Limit120,
        Unlimited,
        Limit30,
        Limit144,
        Limit240
    }

    // Opt-in for this practice scene, not a permanent ProjectSettings edit.
    // Session selection survives scene restarts, but no PlayerPrefs/files are written.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-210)]
    public sealed class PracticeFramePacing : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Button modeButton;
        [SerializeField] private TMP_Text modeLabel;
        private static readonly PracticeFrameMode[] Order =
        {
            PracticeFrameMode.DisplaySync, PracticeFrameMode.Limit30, PracticeFrameMode.Limit60,
            PracticeFrameMode.Limit120, PracticeFrameMode.Limit144, PracticeFrameMode.Limit240,
            PracticeFrameMode.Unlimited
        };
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
            int index = System.Array.IndexOf(Order, selectedMode);
            var next = Order[(index + 1) % Order.Length];
            if (TrySetMode(next)) LocalDuelSettingsMenu.SaveFrameMode(next);
        }

        public bool TrySetMode(PracticeFrameMode mode)
        {
            if (!isActiveAndEnabled || !IsOwner || (int)mode < 0 || (int)mode > (int)PracticeFrameMode.Limit240) return false;
            selectedMode = mode;
            appliedVsync = mode == PracticeFrameMode.DisplaySync ? 1 : 0;
            appliedTarget = mode switch
            {
                PracticeFrameMode.Limit30 => 30,
                PracticeFrameMode.Limit60 => 60,
                PracticeFrameMode.Limit120 => 120,
                PracticeFrameMode.Limit144 => 144,
                PracticeFrameMode.Limit240 => 240,
                _ => -1
            };
            QualitySettings.vSyncCount = appliedVsync;
            Application.targetFrameRate = appliedTarget;
            if (modeLabel != null)
                modeLabel.text = "화면 설정: " + ModeName(mode);
            return true;
        }

        internal static string ModeName(PracticeFrameMode mode) => mode switch
        {
            PracticeFrameMode.DisplaySync => "수직 동기화",
            PracticeFrameMode.Limit30 => "30 FPS",
            PracticeFrameMode.Limit60 => "60 FPS",
            PracticeFrameMode.Limit120 => "120 FPS",
            PracticeFrameMode.Limit144 => "144 FPS",
            PracticeFrameMode.Limit240 => "240 FPS",
            _ => "제한 없음"
        };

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
