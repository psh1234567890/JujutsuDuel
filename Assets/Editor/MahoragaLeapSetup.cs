#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    public static class MahoragaLeapSetup
    {
        private const string Folder = "Assets/Art/Characters/MahoragaCombat/";
        private static readonly float[] Times = { 0f, .12f, .32f, .57f, .75f, 1.03f, 1.32f };

        [MenuItem("Tools/JujutsuDuel/Mahoraga/Bake leap motion")]
        public static void Bake()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "MahoragaCombat.controller");
            var machine = controller.layers[0].stateMachine;
            var idle = (AnimationClip)machine.states.Single(entry => entry.state.name == "04_Idle").state.motion;
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Mahoraga.prefab");
            var instance = Object.Instantiate(source);
            try
            {
                Animator rig = instance.GetComponentInChildren<Animator>();
                idle.SampleAnimation(rig.gameObject, 0f);
                var clip = new AnimationClip { name = "Mahoraga_CombatLeap", frameRate = 30f };
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(idle))
                {
                    float value = AnimationUtility.GetEditorCurve(idle, binding).Evaluate(0f);
                    AnimationUtility.SetEditorCurve(clip, binding,
                        AnimationCurve.Constant(0f, Times[Times.Length - 1], value));
                }

                Pose("Spine", 15f, 28f, 12f, 2f, 12f, 6f, 12f);
                Pose("LeftUpLeg", -23f, -45f, -51f, -32f, -16f, -11f, -20f);
                Pose("RightUpLeg", -17f, -27f, -27f, -24f, -13f, -8f, -16f);
                Pose("LeftLeg", 38f, 66f, 79f, 54f, 34f, 17f, 37f);
                Pose("RightLeg", 30f, 46f, 58f, 45f, 30f, 14f, 30f);
                Pose("LeftArm", 18f, 28f, -26f, -33f, -20f, -10f, 12f);
                Pose("RightArm", 20f, 35f, 8f, -50f, -70f, -15f, 15f);
                Pose("RightForeArm", 22f, 32f, 38f, 45f, 4f, 18f, 25f);

                clip.EnsureQuaternionContinuity();
                string path = Folder + "Mahoraga_CombatLeap.anim";
                var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (saved == null)
                {
                    AssetDatabase.CreateAsset(clip, path);
                    saved = clip;
                }
                else
                {
                    EditorUtility.CopySerialized(clip, saved);
                    Object.DestroyImmediate(clip);
                }

                var state = machine.states.FirstOrDefault(entry => entry.state.name == "CombatLeap").state
                    ?? machine.AddState("CombatLeap");
                state.motion = saved;
                EditorUtility.SetDirty(saved);
                EditorUtility.SetDirty(state);
                EditorUtility.SetDirty(machine);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                Debug.Log("[Mahoraga] Baked CombatLeap: " + saved.length + " seconds");

                void Pose(string name, params float[] degrees)
                {
                    Transform bone = rig.GetComponentsInChildren<Transform>(true)
                        .Single(item => item.name == "mixamorig:" + name);
                    Vector3 axis = bone.parent.InverseTransformDirection(instance.transform.right);
                    string relativePath = AnimationUtility.CalculateTransformPath(bone, rig.transform);
                    string[] channels = { "x", "y", "z", "w" };
                    Quaternion[] rotations = degrees.Select(degree => Quaternion.AngleAxis(degree, axis) * bone.localRotation).ToArray();
                    for (int channel = 0; channel < 4; channel++)
                    {
                        var keys = new Keyframe[Times.Length];
                        for (int key = 0; key < keys.Length; key++)
                            keys[key] = new Keyframe(Times[key], rotations[key][channel]);
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(relativePath,
                            typeof(Transform), "m_LocalRotation." + channels[channel]), new AnimationCurve(keys));
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
#endif
