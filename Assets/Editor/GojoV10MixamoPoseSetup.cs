using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    internal static class GojoV10MixamoPoseSetup
    {
        private const string Model = "Assets/Art/Characters/GojoV10/GojoV10.fbx";
        private const string Motions = "Assets/Art/Characters/GojoV10/Motions";
        private const string Keyframes = "Assets/Resources/DuelCombat/GojoV10MixamoPoses.bytes";
        private const string ImportFolder = "Assets/GojoMixamoTemporaryImport";
        private const string Hips = "mixamorig:Hips";

        [MenuItem("Tools/Jujutsu Duel/Bake Gojo V10 Mixamo Poses")]
        public static void Bake()
        {
            if (AssetDatabase.IsValidFolder(ImportFolder))
                throw new InvalidOperationException($"Temporary import folder already exists: {ImportFolder}");

            GameObject target = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            try
            {
                string[] paths = Directory.GetFiles(Motions, "GojoV10_Mixamo*.fbx")
                    .Select(path => path.Replace('\\', '/')).OrderBy(path => path, StringComparer.Ordinal).ToArray();
                if (paths.Length == 0) throw new InvalidOperationException("No Gojo V10 Mixamo FBXs were found.");
                Transform targetHips = target.transform.Find("Gojo_Rodin_Rig/" + Hips);
                Transform[] targetBones = targetHips.GetComponentsInChildren<Transform>(true);
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(ImportFolder));
                using var stream = new MemoryStream();
                using var writer = new BinaryWriter(stream);
                writer.Write(targetBones.Length);
                foreach (Transform bone in targetBones) writer.Write(bone.name);
                writer.Write(paths.Length);
                foreach (string path in paths) BakeClip(path, targetBones, writer);
                File.WriteAllBytes(Keyframes, stream.ToArray());
                AssetDatabase.ImportAsset(Keyframes);
            }
            finally
            {
                AssetDatabase.DeleteAsset(ImportFolder);
                Object.DestroyImmediate(target);
            }
        }

        private static void BakeClip(string path, Transform[] targetBones, BinaryWriter writer)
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
            take.loopTime = name == "GojoV10_MixamoIdle";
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
                writer.Write(name);
                writer.Write(source.length);
                writer.Write(frameCount);
                for (int frame = 0; frame < frameCount; frame++)
                {
                    source.SampleAnimation(donor, source.length * frame / (frameCount - 1));
                    for (int index = 0; index < sourceBones.Length; index++)
                    {
                        Transform bone = sourceBones[index];
                        Vector3 position = bone.localPosition * scale;
                        Quaternion rotation = bone.localRotation;
                        if (index == 0)
                        {
                            position = basis * position;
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
                Debug.Log($"[Gojo Mixamo] {name} {guid} {id} {frameCount} frames at {source.frameRate} fps; {sourceBones.Length} bones");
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
