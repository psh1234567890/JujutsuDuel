using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // Same-rig Mixamo poses avoid Humanoid retargeting of the hips, limbs and fingers.
    internal sealed class MixamoRigMotion
    {
        private sealed class Clip
        {
            internal float Duration;
            internal Vector3[,] Positions;
            internal Quaternion[,] Rotations;

            internal void LocateFrame(float time, out int first, out int next, out float fraction)
            {
                int lastFrame = Rotations.GetLength(0) - 1;
                float frame = Mathf.Clamp01(time / Duration) * lastFrame;
                first = Mathf.FloorToInt(frame);
                next = Mathf.Min(first + 1, lastFrame);
                fraction = frame - first;
            }
        }

        private sealed class RigPoses
        {
            internal string[] Bones;
            internal Dictionary<string, Clip> Clips;
        }

        private static readonly Dictionary<string, RigPoses> loadedRigs = new(StringComparer.Ordinal);
        private readonly Transform[] bones;
        private readonly Dictionary<string, Clip> clips;

        private MixamoRigMotion(Transform[] bones, Dictionary<string, Clip> clips)
        {
            this.bones = bones;
            this.clips = clips;
        }

        internal static MixamoRigMotion Bind(Transform model, AnimationClip idle)
        {
            string rig = idle?.name switch
            {
                "GojoV10_MixamoIdle" => "GojoV10",
                "SukunaV22_MixamoIdle" => "SukunaV22",
                _ => null
            };
            if (rig == null) return null;
            string armature = rig == "GojoV10" ? "Gojo_Rodin_Rig" : "Armature";
            return Bind(model, armature, "DuelCombat/" + rig + "MixamoPoses");
        }

        internal static MixamoRigMotion BindRun(Transform model, AnimationClip movement) => movement?.name switch
        {
            "GojoV10_MixamoRun" => Bind(model, "Gojo_Rodin_Rig", "GojoV10RunPoses"),
            "SukunaV22_MixamoRun" => Bind(model, "Armature", "SukunaV22RunPoses"),
            _ => null
        };

        private static MixamoRigMotion Bind(Transform model, string armature, string resource)
        {
            Transform hips = model.Find(armature + "/mixamorig:Hips");
            if (hips == null)
            {
                Debug.LogError($"Mixamo armature {armature} could not be found.", model);
                return null;
            }
            if (!loadedRigs.TryGetValue(resource, out RigPoses poses))
            {
                var asset = Resources.Load<TextAsset>(resource);
                if (asset == null)
                {
                    Debug.LogError($"Mixamo poses {resource} have not been baked.", model);
                    return null;
                }
                poses = Load(asset.bytes);
                loadedRigs.Add(resource, poses);
            }
            var hierarchy = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform bone in hips.GetComponentsInChildren<Transform>(true))
                hierarchy.Add(bone.name, bone);
            var bones = new Transform[poses.Bones.Length];
            for (int index = 0; index < bones.Length; index++)
                if (!hierarchy.TryGetValue(poses.Bones[index], out bones[index]))
                {
                    Debug.LogError($"Mixamo poses {resource} require bone {poses.Bones[index]}.", model);
                    return null;
                }
            return new MixamoRigMotion(bones, poses.Clips);
        }

        internal void Apply(AnimationClip clip, float time, float weight)
        {
            if (weight <= 0f || clip == null || !clips.TryGetValue(clip.name, out Clip source)) return;

            source.LocateFrame(time, out int first, out int next, out float fraction);
            for (int index = 0; index < bones.Length; index++)
            {
                Transform bone = bones[index];
                var position = Vector3.Lerp(source.Positions[first, index], source.Positions[next, index], fraction);
                var rotation = Quaternion.Slerp(source.Rotations[first, index], source.Rotations[next, index], fraction);
                bone.SetLocalPositionAndRotation(Vector3.Lerp(bone.localPosition, position, weight),
                    Quaternion.Slerp(bone.localRotation, rotation, weight));
            }
        }

        internal bool TrySampleFoot(AnimationClip clip, float time, Transform ankle, Transform toes,
            out Vector3 heel, out Vector3 tip)
        {
            heel = tip = default;
            if (clip == null || ankle == null || !clips.TryGetValue(clip.name, out Clip source)) return false;
            source.LocateFrame(time, out int first, out int next, out float fraction);
            heel = SamplePosition(ankle, source, first, next, fraction);
            tip = toes != null ? SamplePosition(toes, source, first, next, fraction) : heel;
            return true;
        }

        private Vector3 SamplePosition(Transform bone, Clip source, int first, int next, float fraction)
        {
            // Rebuild the sampled chain without changing the live animator or its clock.
            Vector3 point = Vector3.zero;
            while (bone != null)
            {
                int index = Array.IndexOf(bones, bone);
                if (index < 0) return bone.TransformPoint(point);
                var position = Vector3.Lerp(source.Positions[first, index], source.Positions[next, index], fraction);
                var rotation = Quaternion.Slerp(source.Rotations[first, index], source.Rotations[next, index], fraction);
                point = position + rotation * Vector3.Scale(bone.localScale, point);
                bone = bone.parent;
            }
            return point;
        }

        private static RigPoses Load(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            var boneNames = new string[reader.ReadInt32()];
            for (int index = 0; index < boneNames.Length; index++) boneNames[index] = reader.ReadString();

            int count = reader.ReadInt32();
            var clips = new Dictionary<string, Clip>(count, StringComparer.Ordinal);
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
            return new RigPoses { Bones = boneNames, Clips = clips };
        }
    }
}
