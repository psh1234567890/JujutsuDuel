using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // Same-rig Mixamo poses avoid Humanoid retargeting of the hips, limbs and fingers.
    internal sealed class GojoV10MixamoMotion
    {
        private sealed class Clip
        {
            internal float Duration;
            internal Vector3[,] Positions;
            internal Quaternion[,] Rotations;
        }

        private const string IdleName = "GojoV10_MixamoIdle";
        private static string[] boneNames;
        private static Dictionary<string, Clip> clips;

        private readonly Transform[] bones;

        private GojoV10MixamoMotion(Transform[] bones) => this.bones = bones;

        internal static GojoV10MixamoMotion Bind(Transform model, AnimationClip idle)
        {
            if (idle == null || idle.name != IdleName) return null;
            Transform hips = model.Find("Gojo_Rodin_Rig/mixamorig:Hips");
            if (hips == null) return null;
            if (clips == null)
            {
                var asset = Resources.Load<TextAsset>("DuelCombat/GojoV10MixamoPoses");
                if (asset == null)
                {
                    Debug.LogError("Gojo V10 Mixamo poses have not been baked.", model);
                    return null;
                }
                Load(asset.bytes);
            }
            var hierarchy = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform bone in hips.GetComponentsInChildren<Transform>(true))
                hierarchy.Add(bone.name, bone);
            var bones = new Transform[boneNames.Length];
            for (int index = 0; index < bones.Length; index++)
                if (!hierarchy.TryGetValue(boneNames[index], out bones[index])) return null;
            return new GojoV10MixamoMotion(bones);
        }

        internal void Apply(AnimationClip clip, float time, float weight)
        {
            if (weight <= 0f || clip == null || !clips.TryGetValue(clip.name, out Clip source)) return;

            int lastFrame = source.Rotations.GetLength(0) - 1;
            float frame = Mathf.Clamp01(time / source.Duration) * lastFrame;
            int first = Mathf.FloorToInt(frame);
            int next = Mathf.Min(first + 1, lastFrame);
            float fraction = frame - first;
            for (int index = 0; index < bones.Length; index++)
            {
                Transform bone = bones[index];
                var position = Vector3.Lerp(source.Positions[first, index], source.Positions[next, index], fraction);
                var rotation = Quaternion.Slerp(source.Rotations[first, index], source.Rotations[next, index], fraction);
                bone.SetLocalPositionAndRotation(Vector3.Lerp(bone.localPosition, position, weight),
                    Quaternion.Slerp(bone.localRotation, rotation, weight));
            }
        }

        private static void Load(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            boneNames = new string[reader.ReadInt32()];
            for (int index = 0; index < boneNames.Length; index++) boneNames[index] = reader.ReadString();

            int count = reader.ReadInt32();
            clips = new Dictionary<string, Clip>(count, StringComparer.Ordinal);
            for (int index = 0; index < count; index++)
            {
                string name = reader.ReadString();
                float duration = reader.ReadSingle();
                int frames = reader.ReadInt32();
                var positions = new Vector3[frames, boneNames.Length];
                var rotations = new Quaternion[frames, boneNames.Length];
                for (int frame = 0; frame < frames; frame++)
                {
                    for (int bone = 0; bone < boneNames.Length; bone++)
                    {
                        positions[frame, bone] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                        rotations[frame, bone] = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    }
                }
                clips.Add(name, new Clip { Duration = duration, Positions = positions, Rotations = rotations });
            }
        }
    }
}
