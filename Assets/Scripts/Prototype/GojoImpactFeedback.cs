using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(300)]
    public sealed class GojoImpactFeedback : MonoBehaviour
    {
        public Transform attacker;
        public Health target;
        public Camera viewCamera;
        public AudioSource impactSource;
        public AudioClip basicImpactClip, empoweredImpactClip;
        [Range(0f, 1f)] public float importedImpactGain = 1f;
        public bool soundEnabled = true, hitStopEnabled = true;
        public float shakeDistance = 0.035f, shakeDuration = 0.10f, hitStopDuration = 0.035f;
        private AudioClip impact;
        private readonly HashSet<long> played = new HashSet<long>();
        private Vector3 appliedShake;
        private float shakeUntil, stopUntil, originalScale;
        private bool ownsStop;

        public int ImpactCount { get; private set; }
        public bool HitStopActive => ownsStop;
        public int PlayedImpactCount { get; private set; }
        public AudioClip LastImpactClip { get; private set; }
        public AttackKind LastImpactKind { get; private set; }
        public double LastImpactDspTime { get; private set; }

        private void Awake()
        {
            const int rate = 22050;
            var samples = new float[2205];
            var noise = new System.Random(20261025);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                float envelope = Mathf.Exp(-t * 55f);
                samples[i] = envelope * (0.55f * Mathf.Sin(2f * Mathf.PI * (130f - t * 650f) * t)
                    + 0.25f * ((float)noise.NextDouble() * 2f - 1f));
            }
            impact = AudioClip.Create("Local synthesized impact - temporary", samples.Length, 1, rate, false);
            impact.SetData(samples, 0);
        }

        private void OnEnable()
        {
            if (target != null) target.Damaged += OnDamage;
        }

        private void OnDamage(DamageResult result)
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            if (result.Attack.Attacker != attacker || (result.Attack.Kind != AttackKind.BasicPunch
                && result.Attack.Kind != AttackKind.EmpoweredPunch && result.Attack.Kind != AttackKind.BlackFlash)
                || !played.Add(result.Attack.AttackId)) return;
            ImpactCount++;
            shakeUntil = Time.unscaledTime + shakeDuration;
            PlayImpactSound(result.Attack.Kind);
            if (hitStopEnabled && Time.timeScale > 0f)
            {
                if (!ownsStop) originalScale = Time.timeScale;
                ownsStop = true;
                Time.timeScale = Mathf.Min(originalScale, 0.08f);
                stopUntil = Time.unscaledTime + hitStopDuration;
            }
        }

        internal void PlayImpactSound(AttackKind kind)
        {
            bool empowered = kind == AttackKind.EmpoweredPunch || kind == AttackKind.BlackFlash;
            var imported = empowered ? empoweredImpactClip : basicImpactClip;
            var selected = imported != null ? imported : impact;
            float gain = imported != null
                ? (float.IsNaN(importedImpactGain) || float.IsInfinity(importedImpactGain) ? 1f : Mathf.Clamp01(importedImpactGain))
                : 0.35f;
            if (soundEnabled && impactSource != null && impactSource.isActiveAndEnabled && selected != null && gain > 0f)
            {
                // Imported trial clips already contain their timing/gain edits.
                // Keep their original pitch; legacy comparison scenes retain synthesis.
                impactSource.pitch = imported != null ? 1f : empowered ? 0.85f : 1f;
                impactSource.PlayOneShot(selected, gain);
                LastImpactClip = selected; LastImpactKind = kind;
                LastImpactDspTime = AudioSettings.dspTime; PlayedImpactCount++;
            }
        }

        private void Update()
        {
            if (!soundEnabled && impactSource != null) impactSource.Stop();
            RemoveShake();
            if (ownsStop && Time.unscaledTime >= stopUntil) RestoreTime();
        }

        private void LateUpdate()
        {
            if (viewCamera == null || Time.unscaledTime >= shakeUntil) return;
            // New rear-follow camera applies one bounded impulse. Avoid
            // layering the legacy high-frequency shake on top of it.
            if (viewCamera.TryGetComponent(out PrototypeCamera rig) && rig.UsesRearFollow) return;
            float strength = Mathf.Clamp01((shakeUntil - Time.unscaledTime) / Mathf.Max(0.001f, shakeDuration));
            appliedShake = (viewCamera.transform.right * Mathf.Sin(Time.unscaledTime * 161f)
                + viewCamera.transform.up * Mathf.Cos(Time.unscaledTime * 193f)) * (strength * shakeDistance);
            viewCamera.transform.position += appliedShake;
        }

        private void RestoreTime()
        {
            if (!ownsStop) return;
            // Do not overwrite a separate pause or time-scale change.
            if (Mathf.Approximately(Time.timeScale, Mathf.Min(originalScale, 0.08f))) Time.timeScale = originalScale;
            ownsStop = false;
        }

        private void RemoveShake()
        {
            if (viewCamera != null) viewCamera.transform.position -= appliedShake;
            appliedShake = Vector3.zero;
        }

        private void OnDisable()
        {
            if (target != null) target.Damaged -= OnDamage;
            CancelTransientFeedback();
        }

        public void CancelTransientFeedback()
        {
            if (impactSource != null) impactSource.Stop();
            RemoveShake();
            RestoreTime();
            shakeUntil = 0f;
        }

        private void OnDestroy()
        {
            if (impact != null) Destroy(impact);
        }
    }
}
