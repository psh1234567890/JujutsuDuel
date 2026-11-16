using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    internal static class MixamoRigPoseSetup
    {
        private const string ImportFolder = "Assets/MixamoTemporaryImport";
        private const string Hips = "mixamorig:Hips";

        [MenuItem("Tools/Jujutsu Duel/Bake Gojo V10 Mixamo Poses")]
        public static void BakeGojo() => Bake("GojoV10", "Gojo_Rodin_Rig");

        [MenuItem("Tools/Jujutsu Duel/Bake Sukuna V22 Mixamo Poses")]
        public static void BakeSukuna() => Bake("SukunaV22", "Armature");

        [MenuItem("Tools/Jujutsu Duel/Bake Gojo V10 Running Pose")]
        public static void BakeGojoRun() => Bake("GojoV10", "Gojo_Rodin_Rig", true);

        [MenuItem("Tools/Jujutsu Duel/Bake Sukuna V22 Running Pose")]
        public static void BakeSukunaRun() => Bake("SukunaV22", "Armature", true);

        private static void Bake(string rig, string armature, bool runOnly = false)
        {
            if (AssetDatabase.IsValidFolder(ImportFolder))
                throw new InvalidOperationException($"Temporary import folder already exists: {ImportFolder}");

            string folder = "Assets/Art/Characters/" + rig;
            string runName = rig + "_MixamoRun";
            string keyframes = runOnly ? $"{folder}/Resources/{rig}RunPoses.bytes"
                : $"Assets/Resources/DuelCombat/{rig}MixamoPoses.bytes";
            GameObject target = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{rig}.fbx"));
            try
            {
                string[] paths = Directory.GetFiles(folder + "/Motions", rig + "_Mixamo*.fbx")
                    .Where(path => (Path.GetFileNameWithoutExtension(path) == runName) == runOnly)
                    .Select(path => path.Replace('\\', '/')).OrderBy(path => path, StringComparer.Ordinal).ToArray();
                if (paths.Length == 0) throw new InvalidOperationException($"No {rig} Mixamo FBXs were found.");
                Transform targetHips = target.transform.Find(armature + "/" + Hips);
                Transform[] targetBones = targetHips.GetComponentsInChildren<Transform>(true);
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(ImportFolder));
                using var stream = new MemoryStream();
                using var writer = new BinaryWriter(stream);
                writer.Write(targetBones.Length);
                foreach (Transform bone in targetBones) writer.Write(bone.name);
                writer.Write(paths.Length);
                foreach (string path in paths) BakeClip(path, rig + "_MixamoIdle", runOnly, targetBones, writer);
                if (runOnly && !AssetDatabase.IsValidFolder(folder + "/Resources"))
                    AssetDatabase.CreateFolder(folder, "Resources");
                File.WriteAllBytes(keyframes, stream.ToArray());
                AssetDatabase.ImportAsset(keyframes);
            }
            finally
            {
                AssetDatabase.DeleteAsset(ImportFolder);
                Object.DestroyImmediate(target);
            }
        }

        private static void BakeClip(string path, string idleName, bool running, Transform[] targetBones, BinaryWriter writer)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string rawPath = $"{ImportFolder}/{name}.fbx";
            if (!AssetDatabase.CopyAsset(path, rawPath)) throw new IOException($"Could not copy {path}.");
            var rawImporter = (ModelImporter)AssetImporter.GetAtPath(rawPath);
            rawImporter.animationType = ModelImporterAnimationType.Generic;
            rawImporter.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            rawImporter.animationCompression = ModelImporterAnimationCompression.Off;
            rawImporter.clipAnimations = Array.Empty<ModelImporterClipAnimation>();
            rawImporter.SaveAndReimport();

            AnimationClip source = LoadClip(rawPath);
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            ModelImporterClipAnimation take = importer.defaultClipAnimations.Single();
            take.name = name;
            take.loopTime = name == idleName || running;
            take.mirror = false;
            importer.clipAnimations = new[] { take };
            importer.SaveAndReimport();

            AnimationClip clip = LoadClip(path);
            if (!clip.humanMotion || Mathf.Abs(source.length - clip.length) > 0.0001f)
                throw new InvalidDataException($"{path} does not preserve its full take.");

            GameObject donor = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(rawPath));
            try
            {
                var byName = donor.GetComponentsInChildren<Transform>(true)
                    .ToDictionary(bone => bone.name, StringComparer.Ordinal);
                Transform[] sourceBones = targetBones.Select(bone => byName[bone.name]).ToArray();
                Transform targetHips = targetBones[0];
                Transform sourceHips = sourceBones[0];
                Quaternion basis = Quaternion.Inverse(targetHips.parent.rotation) * sourceHips.parent.rotation;
                float scale = sourceHips.parent.lossyScale.x / targetHips.parent.lossyScale.x;
                int frameCount = Mathf.RoundToInt(source.length * source.frameRate) + 1;
                Vector3 initialOffset = Vector3.zero, travel = Vector3.zero;
                if (running)
                {
                    Vector3 up = targetHips.parent.InverseTransformDirection(Vector3.up);
                    source.SampleAnimation(donor, 0);
                    Vector3 first = basis * (sourceHips.localPosition * scale);
                    source.SampleAnimation(donor, source.length);
                    Vector3 last = basis * (sourceHips.localPosition * scale);
                    initialOffset = Vector3.ProjectOnPlane(first - targetHips.localPosition, up);
                    travel = Vector3.ProjectOnPlane(last - first, up);
                    Debug.Log($"[Mixamo] {name} removed {travel.magnitude * targetHips.parent.lossyScale.x:F3}m of root travel");
                }
                writer.Write(name);
                writer.Write(source.length);
                writer.Write(frameCount);
                for (int frame = 0; frame < frameCount; frame++)
                {
                    float progress = frame / (float)(frameCount - 1);
                    source.SampleAnimation(donor, source.length * progress);
                    for (int index = 0; index < sourceBones.Length; index++)
                    {
                        Transform bone = sourceBones[index];
                        Vector3 position = bone.localPosition * scale;
                        Quaternion rotation = bone.localRotation;
                        if (index == 0)
                        {
                            position = basis * position - initialOffset - travel * progress;
                            rotation = basis * rotation;
                        }
                        writer.Write(position.x);
                        writer.Write(position.y);
                        writer.Write(position.z);
                        writer.Write(rotation.x);
                        writer.Write(rotation.y);
                        writer.Write(rotation.z);
                        writer.Write(rotation.w);
                    }
                }
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid, out long id);
                Debug.Log($"[Mixamo] {name} {guid} {id} {frameCount} frames at {source.frameRate} fps; {sourceBones.Length} bones");
            }
            finally
            {
                Object.DestroyImmediate(donor);
            }
        }

        private static AnimationClip LoadClip(string path) => AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<AnimationClip>().Single(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal));
    }
}
