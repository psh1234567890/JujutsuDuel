using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // These Mixamo clips use the V10 finger hierarchy. Keep their local rotations
    // because Humanoid retargeting changes finger axes and limits on this rig.
    internal sealed class GojoV10FingerMotion
    {
        private const int FingerCount = 30;
        private static Dictionary<string, FingerClip> clips;

        private readonly Transform[] fingers;
        private readonly Quaternion[] pose = new Quaternion[FingerCount];
        private float totalWeight;

        private sealed class FingerClip
        {
            internal string[] Bones;
            internal Quaternion[,] Rotations;
            internal float Duration;
        }

        private GojoV10FingerMotion(Transform[] fingers) => this.fingers = fingers;

        internal static GojoV10FingerMotion Bind(Transform model, AnimationClip idle)
        {
            const string LegacyIdle = "GojoV10_Idle";
            if (idle == null || (idle.name != LegacyIdle && idle.name != "GojoV10_MixamoIdle")) return null;
            var hips = model.Find("Gojo_Rodin_Rig/mixamorig:Hips");
            if (hips == null) return null;
            if (clips == null)
            {
                var keyframes = Resources.Load<TextAsset>("DuelCombat/GojoV10FingerKeyframes");
                if (keyframes == null) return null;
                clips = Load(keyframes.bytes);
            }
            var hierarchy = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var bone in hips.GetComponentsInChildren<Transform>(true))
                hierarchy[bone.name] = bone;

            var fingers = new Transform[FingerCount];
            var names = clips[LegacyIdle].Bones;
            for (int index = 0; index < FingerCount; index++)
                if (!hierarchy.TryGetValue(names[index], out fingers[index])) return null;
            return new GojoV10FingerMotion(fingers);
        }

        internal void Add(AnimationClip clip, float time, float weight)
        {
            if (weight <= 0f || clip == null || !clips.TryGetValue(clip.name, out var keyframes)) return;

            int lastFrame = keyframes.Rotations.GetLength(0) - 1;
            float frame = Mathf.Clamp01(time / keyframes.Duration) * lastFrame;
            int first = Mathf.FloorToInt(frame);
            int next = Mathf.Min(first + 1, lastFrame);
            float blend = weight / (totalWeight + weight);
            for (int finger = 0; finger < FingerCount; finger++)
            {
                var rotation = Quaternion.Slerp(keyframes.Rotations[first, finger], keyframes.Rotations[next, finger], frame - first);
                pose[finger] = totalWeight == 0f ? rotation : Quaternion.Slerp(pose[finger], rotation, blend);
            }
            totalWeight += weight;
        }

        internal void Apply()
        {
            if (totalWeight <= 0f) return;
            for (int index = 0; index < FingerCount; index++)
                fingers[index].localRotation = Quaternion.Slerp(fingers[index].localRotation, pose[index], totalWeight);
            totalWeight = 0f;
        }

        private static Dictionary<string, FingerClip> Load(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            int count = reader.ReadInt32();
            var result = new Dictionary<string, FingerClip>(count, StringComparer.Ordinal);
            for (int clip = 0; clip < count; clip++)
            {
                string name = reader.ReadString();
                float duration = reader.ReadSingle();
                int frames = reader.ReadInt32();
                var names = new string[FingerCount];
                for (int bone = 0; bone < FingerCount; bone++) names[bone] = reader.ReadString();
                var rotations = new Quaternion[frames, FingerCount];
                for (int frame = 0; frame < frames; frame++)
                    for (int bone = 0; bone < FingerCount; bone++)
                        rotations[frame, bone] = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                result.Add(name, new FingerClip { Bones = names, Duration = duration, Rotations = rotations });
            }
            return result;
        }
    }
}
