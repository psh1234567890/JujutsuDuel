using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    internal sealed class GojoSpellChant : MonoBehaviour
    {
        private const int InterruptDamage = 50;
        private Health health;
        private CombatMotion motion;
        private HeldSpell ao, aka;
        private MurasakiSpell purple;
        private AudioSource voice;
        private AttackKind preparing;
        private HeldSpell queuedIngredient;
        private double readyAt;

        internal event System.Action<AttackKind> Cancelled;

        private bool Interrupted => health != null && (health.ActionsLocked || health.IsDefeated || health.IsDamageStopped)
            || motion != null && motion.IsKnockedBack;

        private bool IsChanting => preparing != AttackKind.Unknown
            && (Time.timeAsDouble < readyAt || voice != null && voice.isPlaying);

        internal static GojoSpellChant GetOrAdd(GameObject owner) =>
            owner.TryGetComponent(out GojoSpellChant chant) ? chant : owner.AddComponent<GojoSpellChant>();

        internal void Bind(Health owner)
        {
            health = owner;
            motion = GetComponent<CombatMotion>();
            foreach (var spell in GetComponents<HeldSpell>())
            {
                if (spell.Kind == AttackKind.Ao) ao = spell;
                else if (spell.Kind == AttackKind.Aka) aka = spell;
                else continue;
                spell.Chant = this;
            }
            purple = GetComponent<MurasakiSpell>();
            if (purple != null) purple.Chant = this;
            health.Damaged += OnDamaged;
        }

        internal static AudioClip ClipFor(AttackKind kind)
        {
            string path = kind switch
            {
                AttackKind.Ao => "TechniqueVoices/GojoAoVoice",
                AttackKind.Aka => "TechniqueVoices/GojoAkaVoice",
                AttackKind.Murasaki => "DuelCombat/GojoMurasakiVoice",
                _ => null
            };
            return path != null ? Resources.Load<AudioClip>(path) : null;
        }

        internal bool HasQueuedIngredient(HeldSpell spell) => queuedIngredient == spell;
        internal bool Busy => IsChanting;
        internal bool CanBegin(AttackKind kind) => !IsChanting && !Interrupted && ClipFor(kind) != null;
        internal bool CanRelease(AttackKind kind) => !Interrupted && (preparing != kind || !IsChanting);

        internal bool TryQueueIngredient(HeldSpell spell)
        {
            AttackKind kind = spell.Kind;
            if (!IsChanting || Interrupted || preparing == kind || ClipFor(kind) == null
                || preparing is not (AttackKind.Ao or AttackKind.Aka)
                || kind is not (AttackKind.Ao or AttackKind.Aka))
                return false;
            queuedIngredient = spell;
            return true;
        }

        internal void Begin(AttackKind kind)
        {
            var clip = ClipFor(kind);
            preparing = kind;
            readyAt = Time.timeAsDouble + clip.length;
            PlayVoice(clip, 0f);
        }

        internal void Present(AttackKind kind, float elapsed)
        {
            var clip = ClipFor(kind);
            if (clip == null || elapsed >= clip.length) return;
            preparing = kind;
            PlayVoice(clip, elapsed);
        }

        private void PlayVoice(AudioClip clip, float elapsed)
        {
            if (voice == null)
            {
                voice = new GameObject("Gojo spell chant").AddComponent<AudioSource>();
                voice.transform.SetParent(transform, false);
                voice.transform.localPosition = Vector3.up * 1.6f;
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
                voice.volume = .8f;
                voice.dopplerLevel = 0f;
                voice.rolloffMode = AudioRolloffMode.Linear;
                voice.minDistance = 6f;
                voice.maxDistance = 34f;
            }
            voice.Stop();
            voice.clip = clip;
            voice.time = elapsed;
            voice.Play();
        }

        internal void StopVoice()
        {
            queuedIngredient = null;
            preparing = AttackKind.Unknown;
            voice?.Stop();
        }

        internal void Cancel(AttackKind kind, bool releasePending = false)
        {
            bool pending = releasePending;
            if (preparing == kind)
            {
                pending |= IsChanting;
                StopVoice();
            }
            if (pending) Cancelled?.Invoke(kind);
        }

        private void Interrupt()
        {
            queuedIngredient = null;
            if (aka != null && aka.ReleasePending) aka.ConsumeHeld();
            if (purple != null && purple.ReleasePending) purple.CancelHeld();
            if (!IsChanting) return;
            if (preparing == AttackKind.Ao) ao?.ConsumeHeld();
            else if (preparing == AttackKind.Aka) aka?.ConsumeHeld();
            else if (preparing == AttackKind.Murasaki) purple?.CancelHeld();
        }

        private void Update()
        {
            if (health == null || PracticeSessionControls.IsSimulationPaused(this)) return;
            if (Interrupted)
            {
                Interrupt();
                return;
            }
            if (queuedIngredient == null || IsChanting) return;
            HeldSpell next = queuedIngredient;
            queuedIngredient = null;
            // Creating an ingredient doesn't use aim; a later press supplies the release direction.
            if (next.CanPrepare) next.TryToggle(Vector3.zero);
        }

        private void OnDamaged(DamageResult hit)
        {
            if (hit.ActualDamage >= InterruptDamage) Interrupt();
        }

        private void OnDisable() => StopVoice();

        private void OnDestroy()
        {
            if (health != null) health.Damaged -= OnDamaged;
        }
    }
}
