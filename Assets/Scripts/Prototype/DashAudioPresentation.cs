using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class DashAudioPresentation : MonoBehaviour
    {
        public PlayerMotor motor;
        public CombatantDefeat life;
        public AudioSource source;
        public AudioClip clip;
        public bool soundEnabled = true;
        public int PlayedCueCount { get; private set; }
        public AudioClip LastClip { get; private set; }
        public double LastDspTime { get; private set; }

        private void OnEnable()
        {
            if (motor != null) motor.DashStarted += OnDashStarted;
        }

        private void OnDashStarted()
        {
            if (!soundEnabled || motor == null || !motor.isActiveAndEnabled
                || life != null && life.IsStopped || PracticeSessionControls.IsSimulationPaused(this)
                || source == null || !source.isActiveAndEnabled || clip == null) return;
            source.Stop();
            source.clip = clip; source.pitch = 1f; source.Play();
            LastClip = clip; LastDspTime = AudioSettings.dspTime; PlayedCueCount++;
        }

        private void Update()
        {
            if (!soundEnabled || motor == null || !motor.isActiveAndEnabled
                || life != null && life.IsStopped || PracticeSessionControls.IsSimulationPaused(this))
                StopVoice();
        }

        private void OnDisable()
        {
            if (motor != null) motor.DashStarted -= OnDashStarted;
            StopVoice();
        }

        private void StopVoice()
        {
            if (source != null) source.Stop();
        }
    }
}
