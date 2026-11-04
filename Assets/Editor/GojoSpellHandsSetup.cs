#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class GojoSpellHandsSetup
    {
        public const string ScenePath = "Assets/Scenes/GojoSpellHandsSparring.unity";

        [MenuItem("Tools/JujutsuDuel/SpellHands/1 Build separate hand-linked spell trial")]
        public static void Build()
        {
            if (Application.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Stop Play and finish compiling.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved; save deliberately before running setup.");
            if (File.Exists(ScenePath)) { EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); return; }
            var source = EditorSceneManager.OpenScene(GojoTwoHitSetup.ScenePath, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(source, ScenePath, true)) throw new IOException("Could not copy the saved two-hit trial.");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var player = GameObject.Find("Player");
            var motion = player.GetComponentInChildren<GojoTwoHitMotion>();
            var reader = new SerializedObject(player.GetComponent<PlayerInputReader>());
            var ao = reader.FindProperty("aoSpell").objectReferenceValue as HeldSpell;
            var aka = reader.FindProperty("akaSpell").objectReferenceValue as HeldSpell;
            var fusion = reader.FindProperty("murasakiSpell").objectReferenceValue as MurasakiSpell;
            var hands = motion.gameObject.AddComponent<GojoSpellHands>();
            hands.animator = motion.animator;
            hands.actor = player.transform;
            hands.motion = motion;
            hands.aimMarker = reader.FindProperty("aimMarker").objectReferenceValue as Transform;
            hands.ao = ao; hands.aka = aka; hands.murasaki = fusion;
            hands.aoSocket = Socket(ao); hands.akaSocket = Socket(aka); hands.fusionSocket = Socket(fusion);
            var leftHand = Bone(motion.animator, "LeftHand");
            var rightHand = Bone(motion.animator, "RightHand");
            hands.aoSocket.position = leftHand.position + player.transform.forward * hands.orbOffset.z + Vector3.up * hands.orbOffset.y;
            hands.akaSocket.position = rightHand.position + player.transform.forward * hands.orbOffset.z + Vector3.up * hands.orbOffset.y;
            hands.fusionSocket.position = (leftHand.position + rightHand.position) * 0.5f + player.transform.forward * hands.fusionForwardOffset + Vector3.up * hands.orbOffset.y;
            var directions = new GameObject("Held spell aim arrows - presentation only");
            directions.transform.SetParent(player.transform, false);
            hands.aoAim = AimLine(directions.transform, "Ao aim", OrbMaterial(ao));
            hands.akaAim = AimLine(directions.transform, "Aka aim", OrbMaterial(aka));
            hands.fusionAim = AimLine(directions.transform, "Murasaki aim", OrbMaterial(fusion));
            var buildScenes = EditorBuildSettings.scenes.ToList();
            if (!buildScenes.Any(item => item.path == ScenePath)) buildScenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save spell-hand trial.");
            Directory.CreateDirectory("Logs/GojoSpellHands");
            File.WriteAllText("Logs/GojoSpellHands/setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                scene = ScenePath, source = GojoTwoHitSetup.ScenePath,
                sockets = "Ao left hand / Aka right hand / Murasaki midpoint; root-owned unit scale",
                presentation = "Procedural temporary hold pose and short aim arrows; no new animation clips",
                gameplayScriptsChanged = false, originalScenesOverwritten = false,
                aoCost = new SerializedObject(ao).FindProperty("creationCost").intValue,
                akaCost = new SerializedObject(aka).FindProperty("creationCost").intValue
            }, Newtonsoft.Json.Formatting.Indented));
            Selection.activeGameObject = hands.gameObject;
            Debug.Log("GOJO_SPELL_HANDS_READY: " + ScenePath);
        }

        private static Transform Bone(Animator animator, string name)
        {
            return animator.GetComponentsInChildren<Transform>().First(item => item.name == name || item.name.EndsWith(":" + name, StringComparison.Ordinal));
        }

        private static Transform Socket(Component spell)
        {
            var socket = new SerializedObject(spell).FindProperty("handAnchor").objectReferenceValue as Transform;
            if (socket == null || socket.lossyScale != Vector3.one) throw new InvalidOperationException("Expected the existing root-owned unit-scale socket.");
            return socket;
        }

        private static Material OrbMaterial(Component spell)
        {
            var prefab = new SerializedObject(spell).FindProperty("orbPrefab").objectReferenceValue as SpellOrb;
            return prefab.GetComponentInChildren<Renderer>().sharedMaterial;
        }

        private static LineRenderer AimLine(Transform parent, string name, Material material)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = true; line.positionCount = 5;
            line.startWidth = 0.018f; line.endWidth = 0.012f;
            line.numCornerVertices = 2; line.numCapVertices = 2;
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false; line.enabled = false;
            return line;
        }
    }
}
#endif
