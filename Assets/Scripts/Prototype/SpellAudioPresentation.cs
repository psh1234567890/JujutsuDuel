using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum SpellAudioCue { Creation, Launch, Hit }

    // Temporary local synthesis, observing accepted actions only. Never owns combat timing.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(220)]
    public sealed class SpellAudioPresentation : MonoBehaviour
    {
        public const int VoiceCapacity = 6;
        public HeldSpell ao, aka;
        public MurasakiSpell murasaki;
        public bool soundEnabled;
        [Range(0f, 0.5f)] public float volume = 0.18f;

        private readonly SpellOrb[] tracked = new SpellOrb[2];
        private readonly HashSet<SpellOrb> trackedAo = new HashSet<SpellOrb>();
        private readonly AudioClip[] clips = new AudioClip[9];
        private readonly AudioSource[] voices = new AudioSource[VoiceCapacity];
        private GameObject ownedRoot;
        private int nextVoice;
        private bool networkAudio;

        internal void UseSpatialNetworkAudio() => networkAudio = true;

        public int CreationCueCount { get; private set; }
        public int LaunchCueCount { get; private set; }
        public int HitCueCount { get; private set; }
        public int PlayedCueCount => CreationCueCount + LaunchCueCount + HitCueCount;
        public AttackKind LastKind { get; private set; }
        public SpellAudioCue LastCue { get; private set; }
        public AudioSource LastVoice { get; private set; }
        public int GeneratedClipCount { get { int n = 0; foreach (var clip in clips) if (clip != null) n++; return n; } }
        public int GeneratedVoiceCount { get { int n = 0; foreach (var voice in voices) if (voice != null) n++; return n; } }

        private void OnEnable()
        {
            if (ao != null) { ao.Created += AoCreated; ao.Launched += AoLaunched; }
            if (aka != null) { aka.Created += AkaCreated; aka.Launched += AkaLaunched; }
            if (murasaki != null) { murasaki.Fused += PurpleCreated; murasaki.Launched += PurpleLaunched; }
            RefreshTracked();
        }

        private void AoCreated(SpellOrb orb) { TrackAo(orb); Play(AttackKind.Ao, SpellAudioCue.Creation, orb.transform.position); }
        private void AkaCreated(SpellOrb orb) { Track(0, orb); Play(AttackKind.Aka, SpellAudioCue.Creation, orb.transform.position); }
        private void PurpleCreated(SpellOrb orb) { Track(1, orb); Play(AttackKind.Murasaki, SpellAudioCue.Creation, orb.transform.position); }
        private void AoLaunched(SpellOrb orb) => Play(AttackKind.Ao, SpellAudioCue.Launch, orb.transform.position);
        private void AkaLaunched(SpellOrb orb) => Play(AttackKind.Aka, SpellAudioCue.Launch, orb.transform.position);
        private void PurpleLaunched(SpellOrb orb) => Play(AttackKind.Murasaki, SpellAudioCue.Launch, orb.transform.position);

        private void RefreshTracked()
        {
            bool useAo = ao != null && ao.isActiveAndEnabled;
            trackedAo.RemoveWhere(orb => RemoveAoIfInactive(orb, useAo));
            if (useAo)
            {
                TrackAo(ao.ActiveOrb);
                foreach (SpellOrb orb in ao.AoFlights) TrackAo(orb);
            }
            Track(0, aka != null && aka.isActiveAndEnabled ? aka.ActiveOrb : null);
            Track(1, murasaki != null && murasaki.isActiveAndEnabled ? murasaki.ActiveOrb : null);
        }

        private void TrackAo(SpellOrb orb)
        {
            if (orb != null && orb.IsAvailable && trackedAo.Add(orb)) orb.HitApplied += OnHit;
        }

        private bool RemoveAoIfInactive(SpellOrb orb, bool useAo)
        {
            if (useAo && orb != null && orb.IsAvailable) return false;
            orb.HitApplied -= OnHit;
            return true;
        }

        private void Track(int index, SpellOrb orb)
        {
            if (ReferenceEquals(tracked[index], orb)) return;
            // Detach even after Unity native destruction (fake-null must not skip C# events).
            if (!ReferenceEquals(tracked[index], null)) tracked[index].HitApplied -= OnHit;
            tracked[index] = orb;
            if (orb != null) orb.HitApplied += OnHit;
        }

        private void OnHit(SpellImpactResult hit)
        {
            if (!hit.Damage.Applied || hit.Damage.ActualDamage <= 0 || hit.Damage.Attack.Attacker != transform) return;
            Play(hit.Damage.Attack.Kind, SpellAudioCue.Hit, hit.Point);
        }

        private static int KindIndex(AttackKind kind)
        {
            return kind == AttackKind.Ao ? 0 : kind == AttackKind.Aka ? 1 : kind == AttackKind.Murasaki ? 2 : -1;
        }

        public AudioClip GetGeneratedClip(AttackKind kind, SpellAudioCue cue)
        {
            int index = KindIndex(kind), stage = (int)cue;
            return index < 0 || stage < 0 || stage > 2 ? null : clips[index * 3 + stage];
        }

        internal void Play(AttackKind kind, SpellAudioCue cue, Vector3 position)
        {
            int kindIndex = KindIndex(kind);
            if (!isActiveAndEnabled || !soundEnabled || kindIndex < 0 || (uint)cue > 2 ||
                PracticeSessionControls.IsSimulationPaused(this)) return;
            float gain = float.IsNaN(volume) || float.IsInfinity(volume) ? 0.18f : Mathf.Clamp(volume, 0f, 0.5f);
            if (gain <= 0f) return;
            EnsureAudio();
            var voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % VoiceCapacity;
            voice.Stop();
            if (networkAudio) voice.transform.position = position;
            voice.clip = clips[kindIndex * 3 + (int)cue];
            voice.volume = gain;
            voice.Play();
            LastVoice = voice; LastKind = kind; LastCue = cue;
            if (cue == SpellAudioCue.Creation) CreationCueCount++;
            else if (cue == SpellAudioCue.Launch) LaunchCueCount++;
            else HitCueCount++;
        }

        private void EnsureAudio()
        {
            if (ownedRoot != null) return;
            ownedRoot = new GameObject("Spell audio - presentation only");
            if (!networkAudio) ownedRoot.transform.SetParent(transform, false);
            for (int kind = 0; kind < 3; kind++)
                for (int cue = 0; cue < 3; cue++) clips[kind * 3 + cue] = Synthesize(kind, cue);
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = new GameObject("Spell voice " + i).AddComponent<AudioSource>();
                voice.transform.SetParent(ownedRoot.transform, false);
                voice.playOnAwake = false; voice.loop = false;
                voice.spatialBlend = networkAudio ? 1f : 0f; voice.pitch = 1f; voice.priority = 144;
                voice.dopplerLevel = 0f;
                voice.rolloffMode = AudioRolloffMode.Linear;
                voice.minDistance = 4f;
                voice.maxDistance = 32f;
                voice.ignoreListenerPause = false;
                voices[i] = voice;
            }
        }

        private static AudioClip Synthesize(int kind, int cue)
        {
            const int rate = 22050;
            float duration = kind == 2 ? 0.36f + cue * 0.03f : 0.18f + kind * 0.04f + cue * 0.03f;
            var data = new float[Mathf.CeilToInt(rate * duration)];
            var noise = new System.Random(20261028 + kind * 17 + cue);
            float start = kind == 0 ? 650f : kind == 1 ? 220f : 320f;
            float end = kind == 0 ? 1100f : kind == 1 ? 400f : 480f;
            if (cue == 1) { start = kind == 0 ? 1000f : kind == 1 ? 360f : 180f; end = kind == 0 ? 180f : 70f; }
            if (cue == 2) { start = kind == 0 ? 180f : kind == 1 ? 110f : 75f; end = kind == 0 ? 60f : 30f; }
            float filtered = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate, progress = t / duration;
                float phase = 2f * Mathf.PI * (start * t + 0.5f * (end - start) / duration * t * t);
                filtered = Mathf.Lerp(filtered, (float)noise.NextDouble() * 2f - 1f, 0.16f + 0.12f * cue);
                float tone = Mathf.Sin(phase);
                if (kind == 2) tone = 0.6f * tone + 0.4f * Mathf.Sin(phase * 1.5f);
                float envelope = Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-progress * (cue == 0 ? 3f : 5f))
                    * Mathf.Clamp01((duration - t) / 0.025f);
                data[i] = envelope * (0.64f * tone + (cue == 0 ? 0.12f : 0.32f) * filtered);
            }
            data[data.Length - 1] = 0f;
            var clip = AudioClip.Create("Temporary " + (kind == 0 ? "Ao" : kind == 1 ? "Aka" : "Murasaki")
                + " " + (SpellAudioCue)cue, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void Update()
        {
            RefreshTracked();
            if (!soundEnabled) StopVoices();
        }

        private void StopVoices()
        {
            foreach (var voice in voices) if (voice != null) voice.Stop();
        }

        private void OnDisable()
        {
            if (ao != null) { ao.Created -= AoCreated; ao.Launched -= AoLaunched; }
            if (aka != null) { aka.Created -= AkaCreated; aka.Launched -= AkaLaunched; }
            if (murasaki != null) { murasaki.Fused -= PurpleCreated; murasaki.Launched -= PurpleLaunched; }
            foreach (SpellOrb orb in trackedAo) orb.HitApplied -= OnHit;
            trackedAo.Clear();
            for (int i = 0; i < tracked.Length; i++) Track(i, null);
            StopVoices();
        }

        private void OnDestroy()
        {
            foreach (var clip in clips) if (clip != null) Destroy(clip);
            if (ownedRoot != null) Destroy(ownedRoot);
        }
    }
}
