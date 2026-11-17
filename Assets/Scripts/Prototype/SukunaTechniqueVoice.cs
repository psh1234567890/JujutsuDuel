using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal static class SukunaTechniqueVoice
    {
        private static AudioClip dismantle, cleave;

        internal static void Play(Transform caster, AttackKind technique)
        {
            AudioClip clip;
            if (technique == AttackKind.Dismantle)
                clip = dismantle ??= Resources.Load<AudioClip>("TechniqueVoices/SukunaDismantle");
            else if (technique == AttackKind.Cleave)
                clip = cleave ??= Resources.Load<AudioClip>("TechniqueVoices/SukunaCleave");
            else return;
            if (clip == null) return;

            string name = technique == AttackKind.Dismantle ? "Dismantle voice" : "Cleave voice";
            Transform child = caster.Find(name);
            AudioSource voice;
            if (child != null) voice = child.GetComponent<AudioSource>();
            else
            {
                voice = new GameObject(name).AddComponent<AudioSource>();
                voice.transform.SetParent(caster, false);
                voice.transform.localPosition = Vector3.up * 1.6f;
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
                voice.volume = .8f;
                voice.dopplerLevel = 0f;
                voice.rolloffMode = AudioRolloffMode.Linear;
                voice.minDistance = 6f;
                voice.maxDistance = 34f;
            }
            voice.clip = clip;
            voice.Play();
        }
    }
}
