using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // V8 Blender keyframes baked in V10 bone space. The humanoid import
    // changes the wrist rotation and the cross between the two fingers.
    internal sealed class GojoV10DomainPose
    {
        private static string[] boneNames;
        private static Vector3[] hipPositions;
        private static Quaternion[,] rotations;

        private readonly Transform[] bones;
        private float progress;

        private GojoV10DomainPose(Transform[] bones) => this.bones = bones;

        internal static GojoV10DomainPose Bind(Transform model)
        {
            Transform hips = model.Find("Gojo_Rodin_Rig/mixamorig:Hips");
            if (hips == null) return null;

            if (boneNames == null)
            {
                var asset = Resources.Load<TextAsset>("DuelCombat/GojoV10DomainPose");
                if (asset == null) return null;
                LoadKeyframes(asset.bytes);
            }
            var hierarchy = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var bone in hips.GetComponentsInChildren<Transform>(true))
                hierarchy.Add(bone.name, bone);
            var boundBones = new Transform[boneNames.Length];
            for (int i = 0; i < boundBones.Length; i++)
                if (!hierarchy.TryGetValue(boneNames[i], out boundBones[i]))
                    return null;
            return new GojoV10DomainPose(boundBones);
        }

        private static void LoadKeyframes(byte[] keyframes)
        {
            using var reader = new BinaryReader(new MemoryStream(keyframes, false));
            int boneCount = reader.ReadInt32();
            int frameCount = reader.ReadInt32();
            boneNames = new string[boneCount];
            for (int i = 0; i < boneCount; i++) boneNames[i] = reader.ReadString();
            hipPositions = new Vector3[frameCount];
            rotations = new Quaternion[frameCount, boneCount];
            for (int frame = 0; frame < frameCount; frame++)
            {
                hipPositions[frame] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                for (int bone = 0; bone < boneCount; bone++)
                    rotations[frame, bone] = new Quaternion(reader.ReadSingle(), reader.ReadSingle(),
                        reader.ReadSingle(), reader.ReadSingle());
            }
        }

        internal void Apply(float castProgress, float weight)
        {
            // During fade-out keep the last casting frame.
            if (castProgress >= 0f) progress = Mathf.Clamp01(castProgress);
            int lastFrame = hipPositions.Length - 1;
            float frame = progress * lastFrame;
            int first = Mathf.FloorToInt(frame);
            int next = Mathf.Min(first + 1, lastFrame);
            float fraction = frame - first;
            var hipPosition = Vector3.Lerp(hipPositions[first], hipPositions[next], fraction);
            bones[0].localPosition = Vector3.Lerp(bones[0].localPosition, hipPosition, weight);
            for (int bone = 0; bone < bones.Length; bone++)
            {
                var rotation = Quaternion.Slerp(rotations[first, bone], rotations[next, bone], fraction);
                bones[bone].localRotation = Quaternion.Slerp(bones[bone].localRotation, rotation, weight);
            }
        }
    }
}
