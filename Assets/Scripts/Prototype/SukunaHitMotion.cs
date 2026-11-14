using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class SukunaHitMotion : MonoBehaviour
    {
        public AnimationClip bodyHit, headHit, bigHeadHit;

        private Health health;
        private AnimationMixerPlayable mixer;
        private readonly AnimationClipPlayable[] reactions = new AnimationClipPlayable[3];
        private int index = -1;
        private float startedAt;

        public AnimationClip ActiveClip { get; private set; }
        internal float ActiveTime { get; private set; }
        internal float ActiveWeight { get; private set; }

        internal void Bind(PlayableGraph graph, AnimationPlayableOutput output, Health source)
        {
            Unbind();
            if (source == null || bodyHit == null || headHit == null || bigHeadHit == null) return;
            var basePose = output.GetSourcePlayable();
            mixer = AnimationMixerPlayable.Create(graph, 4);
            graph.Connect(basePose, 0, mixer, 0);
            mixer.SetInputWeight(0, 1f);
            Connect(graph, bodyHit, 0);
            Connect(graph, headHit, 1);
            Connect(graph, bigHeadHit, 2);
            output.SetSourcePlayable(mixer);
            health = source;
            health.Damaged += OnDamaged;
        }

        private void Connect(PlayableGraph graph, AnimationClip clip, int slot)
        {
            reactions[slot] = AnimationClipPlayable.Create(graph, clip);
            graph.Connect(reactions[slot], 0, mixer, slot + 1);
        }

        private void OnDamaged(DamageResult result)
        {
            if (!isActiveAndEnabled || health.IsDefeated) return;
            // Combat has no head hitbox. This chooses a visual response by impact kind.
            index = result.Attack.Kind == AttackKind.BlackFlash ? 2
                : result.Attack.Kind == AttackKind.EmpoweredPunch ? 1 : 0;
            startedAt = Time.time;
        }

        // Only visual feedback on NGO clients. Never applies damage or changes HP.
        public void PlayNetworkHit()
        {
            if (!isActiveAndEnabled || !mixer.IsValid()) return;
            index = 0;
            startedAt = Time.time;
        }

        internal void Sample(bool attacking)
        {
            if (!mixer.IsValid()) return;
            float weight = 0f;
            ActiveClip = null;
            if (attacking || !isActiveAndEnabled) index = -1;
            if (index >= 0)
            {
                var playable = reactions[index];
                var clip = playable.GetAnimationClip();
                float elapsed = Time.time - startedAt;
                if (elapsed >= clip.length) index = -1;
                else
                {
                    ActiveClip = clip;
                    ActiveTime = elapsed;
                    playable.SetTime(elapsed);
                    weight = Mathf.Min(Mathf.Clamp01(elapsed / 0.05f), Mathf.Clamp01((clip.length - elapsed) / 0.15f));
                }
            }
            ActiveWeight = weight;
            mixer.SetInputWeight(0, 1f - weight);
            for (int i = 0; i < reactions.Length; i++)
                mixer.SetInputWeight(i + 1, i == index ? weight : 0f);
        }

        internal void Unbind()
        {
            if (health != null) health.Damaged -= OnDamaged;
            health = null;
            mixer = default;
            index = -1;
            ActiveClip = null;
            ActiveTime = ActiveWeight = 0f;
        }
    }
}
