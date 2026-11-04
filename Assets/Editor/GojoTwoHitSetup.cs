#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class GojoTwoHitSetup
    {
        public const string ScenePath = "Assets/Scenes/GojoTwoHitSparring.unity";
        private const string Folder = "Assets/Art/Characters/Gojo/Punches";

        [MenuItem("Tools/JujutsuDuel/TwoHit/2 Build separate sparring trial")]
        public static void Build()
        {
            if (Application.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Stop Play and finish compilation.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("An open scene is dirty; nothing was discarded.");
            if (File.Exists(ScenePath))
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                return;
            }
            var accepted = UnityEngine.Object.FindFirstObjectByType<GojoPunchReview>();
            bool jabCorrection = accepted == null || accepted.jabArmCorrection;
            float jabStrength = accepted != null ? accepted.jabCorrectionStrength : 1f;
            bool straightCorrection = accepted == null || accepted.rightStraightGuardCorrection;
            float straightStrength = accepted != null ? accepted.rightStraightGuardStrength : 1f;
            var timing = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Logs/GojoTwoHit/analysis.json"));
            var first = timing["clips"][0];
            var second = timing["clips"][1];
            bool mirrorJab = (float)first["rightReach"] > (float)first["leftReach"] + 0.05f;
            float jabContact = (float)first[mirrorJab ? "otherPeakNormalized" : "peakNormalized"];
            float straightContact = (float)second["peakNormalized"];
            var source = EditorSceneManager.OpenScene(GojoAnimationSetup.SparringPath, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(source, ScenePath, true)) throw new IOException("Could not copy the saved preview scene.");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var player = GameObject.Find("Player");
            var oldMotion = player.GetComponentInChildren<GojoMotionPresenter>();
            var animator = oldMotion.Animator;
            // Animator is a serialized reference before Play; the getter is safe in Edit mode.
            if (animator == null) animator = oldMotion.GetComponent<Animator>();
            var oldSettings = new SerializedObject(oldMotion);
            var rightMarker = oldSettings.FindProperty("empoweredFistVisual").objectReferenceValue as GameObject;
            oldMotion.enabled = false;
            var combo = player.AddComponent<GojoTwoHitCombo>();
            combo.jab = GojoAnimationSetup.Clip(Folder + "/02_LeftJab.fbx");
            combo.straight = GojoAnimationSetup.Clip(Folder + "/04_RightStraight.fbx");
            combo.playbackSpeed = 1.25f;
            combo.jabContact = Mathf.Clamp(jabContact, 0.05f, 0.95f);
            combo.straightContact = Mathf.Clamp(straightContact, 0.05f, 0.95f);
            string controllerPath = Folder + "/Gojo_TwoHitJab.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
                var state = controller.layers[0].stateMachine.AddState("Jab");
                state.motion = combo.jab;
                state.mirror = mirrorJab;
                state.speed = 1f;
                controller.layers[0].stateMachine.defaultState = state;
            }
            var correction = animator.gameObject.AddComponent<GojoPunchReview>();
            correction.animator = animator;
            correction.externalPoseOnly = true;
            correction.externalJabMirrored = mirrorJab;
            correction.jabArmCorrection = jabCorrection;
            correction.jabCorrectionStrength = jabStrength;
            correction.rightStraightGuardCorrection = straightCorrection;
            correction.rightStraightGuardStrength = straightStrength;
            var motion = animator.gameObject.AddComponent<GojoTwoHitMotion>();
            motion.animator = animator;
            motion.actor = player.transform;
            motion.combo = combo;
            motion.motor = player.GetComponent<PlayerMotor>();
            motion.health = player.GetComponent<Health>();
            motion.life = player.GetComponent<CombatantDefeat>();
            motion.corrections = correction;
            motion.idle = GojoAnimationSetup.Clip(GojoAnimationSetup.ModelPath);
            motion.walk = GojoAnimationSetup.Clip(GojoAnimationSetup.Folder + "/Gojo_Walk.fbx");
            motion.jabController = controller;
            motion.rightEmpoweredFist = rightMarker;
            if (rightMarker != null)
            {
                var leftHand = animator.GetComponentsInChildren<Transform>().First(item => item.name.EndsWith(":LeftHand", StringComparison.Ordinal) || item.name == "LeftHand");
                var leftMarker = UnityEngine.Object.Instantiate(rightMarker, leftHand, false);
                leftMarker.name = "Empowered Left Fist Visual";
                leftMarker.transform.localPosition = Vector3.zero;
                leftMarker.SetActive(false);
                motion.leftEmpoweredFist = leftMarker;
            }
            var opponent = GameObject.Find("PracticeOpponent");
            var camera = UnityEngine.Object.FindFirstObjectByType<PrototypeCamera>().GetComponent<Camera>();
            var feedback = camera.gameObject.AddComponent<GojoImpactFeedback>();
            feedback.attacker = player.transform;
            feedback.target = opponent.GetComponent<Health>();
            feedback.viewCamera = camera;
            feedback.impactSource = camera.gameObject.AddComponent<AudioSource>();
            feedback.impactSource.playOnAwake = false;
            feedback.impactSource.spatialBlend = 0f;
            feedback.impactSource.volume = 0.6f;
            var buildScenes = EditorBuildSettings.scenes.ToList();
            if (!buildScenes.Any(item => item.path == ScenePath)) buildScenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the separate two-hit scene.");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs/GojoTwoHit");
            File.WriteAllText("Logs/GojoTwoHit/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                scene = ScenePath, mirrorJab, jabContact, straightContact,
                playbackSpeed = combo.playbackSpeed,
                rule = "Full source clips; at most one normal follow-up; existing damage/cost/range/gates; empowered remains single-hit.",
                originalScenesOverwritten = false
            }, Newtonsoft.Json.Formatting.Indented));
            Selection.activeGameObject = player;
            Debug.Log("GOJO_TWO_HIT_SCENE_READY: " + ScenePath);
        }
    }
}
#endif
