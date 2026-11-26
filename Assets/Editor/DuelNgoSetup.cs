#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JujutsuDuel.NgoPrototype;
using JujutsuDuel.Prototype;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    /// <summary>
    /// Generates independent NGO host scene + network prefabs from ORIGINAL playable
    /// Gojo/Sukuna scene actors. Originals and published LAN v8 are untouched.
    /// Only output paths in this file are generated or overwritten.
    /// </summary>
    public static class DuelNgoSetup
    {
        public const string ScenePath = "Assets/Scenes/NgoPrototype/NgoFriendsArena.unity";
        private const string GojoSource = "Assets/Scenes/LocalDuelGojo.unity";
        private const string SukunaSource = "Assets/Scenes/LocalDuelSukuna.unity";
        private const string GojoPrefab = "Assets/Prefabs/NgoPrototype/GojoNetwork.prefab";
        private const string SukunaPrefab = "Assets/Prefabs/NgoPrototype/SukunaNetwork.prefab";
        private const string BuildPath = "Build/NgoPrototype/JujutsuDuelNGO.exe";

        [MenuItem("Tools/JujutsuDuel/NGO/Create friends arena and prefabs")]
        public static void Generate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Stop Play/compilation before generating NGO assets.");

            for (int i = 0; i < SceneManager.sceneCount; ++i)
            {
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save your own scene edits first. No scene data is discarded.");
            }

            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                Directory.CreateDirectory("Assets/Prefabs/NgoPrototype");
                Directory.CreateDirectory("Assets/Scenes/NgoPrototype");
                AssetDatabase.Refresh();

                GameObject gojo = ExtractPlayablePlayer(GojoSource, GojoPrefab, true);
                GameObject sukuna = ExtractPlayablePlayer(SukunaSource, SukunaPrefab, false);
                if (gojo == null || sukuna == null)
                    throw new InvalidOperationException("Could not build the two player prefabs.");

                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                MakeArena();
                MakeCamera();
                MakeLight();
                CityArenaSetup.ConnectNgo(scene);

                var root = new GameObject("Friends NGO NetworkManager");
                var manager = root.AddComponent<NetworkManager>();
                var transport = root.AddComponent<UnityTransport>();
                var lobby = root.AddComponent<DuelNgoLobby>();
                lobby.GojoPlayerPrefab = gojo;
                lobby.SukunaPlayerPrefab = sukuna;
                lobby.UiFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Korean/NotoSansKR-Regular.ttf");

                // Gameplay prefabs must not be auto-spawned without the slot allocator.
                manager.NetworkConfig.PlayerPrefab = null;
                manager.NetworkConfig.NetworkTransport = transport;
                manager.NetworkConfig.TickRate = 30;
                manager.NetworkConfig.EnableSceneManagement = false;

                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.SaveAssets();
                Debug.Log("[NGO LAN] Generated isolated multiplayer test scene at " + ScenePath);
            }
            finally
            {
                if (previous.Any(entry => entry.isLoaded && entry.isActive))
                {
                    EditorSceneManager.RestoreSceneManagerSetup(previous);
                }
            }
        }

        private static GameObject ExtractPlayablePlayer(string sourceScene, string output, bool gojo)
        {
            var scene = EditorSceneManager.OpenScene(sourceScene, OpenSceneMode.Single);
            var readers = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<PlayerInputReader>(true))
                .Where(reader => reader.enabled && reader.gameObject.name == "Player")
                .ToArray();
            if (readers.Length != 1)
                throw new InvalidOperationException(sourceScene + " expected one enabled playable PlayerInputReader, got " + readers.Length);

            var copy = Object.Instantiate(readers[0].gameObject);
            copy.name = gojo ? "Gojo Network Player" : "Sukuna Network Player";
            copy.transform.SetParent(null);
            copy.transform.position = Vector3.zero;
            copy.transform.rotation = Quaternion.identity;

            var reader = copy.GetComponent<PlayerInputReader>();
            if (reader == null) throw new InvalidOperationException("Playable player missing PlayerInputReader.");
            reader.enabled = false;

            var fighter = copy.AddComponent<DuelNgoFighter>();
            CopyDomainSettings(scene, copy);
            CopyPunchAudioSettings(scene, fighter);
            fighter.Gojo = gojo;
            fighter.Motor = copy.GetComponent<PlayerMotor>();
            fighter.Health = copy.GetComponent<Health>();
            fighter.Energy = copy.GetComponent<CursedEnergy>();
            var serializedReader = new SerializedObject(reader);
            fighter.Ao = serializedReader.FindProperty("aoSpell").objectReferenceValue as HeldSpell;
            fighter.Aka = serializedReader.FindProperty("akaSpell").objectReferenceValue as HeldSpell;
            fighter.Fusion = serializedReader.FindProperty("murasakiSpell").objectReferenceValue as MurasakiSpell;
            fighter.Punch = serializedReader.FindProperty("punchAttack").objectReferenceValue as PunchAttack;
            fighter.Dismantle = serializedReader.FindProperty("dismantleAttack").objectReferenceValue as DismantleAttack;
            fighter.Cleave = serializedReader.FindProperty("cleaveAttack").objectReferenceValue as CleaveAttack;
            fighter.Infinity = serializedReader.FindProperty("infinityDefense").objectReferenceValue as InfinityDefense;
            fighter.Amplification = serializedReader.FindProperty("domainAmplification").objectReferenceValue as DomainAmplification;
            fighter.AoVisualSource = OriginalOrbPrefab(fighter.Ao);
            fighter.AkaVisualSource = OriginalOrbPrefab(fighter.Aka);
            if (fighter.Fusion != null)
            {
                fighter.PurpleVisualSource = new SerializedObject(fighter.Fusion)
                    .FindProperty("orbPrefab").objectReferenceValue as SpellOrb;
            }

            if (fighter.Motor == null || fighter.Health == null || fighter.Energy == null ||
                fighter.Punch == null || (gojo && (fighter.Ao == null || fighter.Aka == null)) ||
                (!gojo && (fighter.Cleave == null || fighter.Dismantle == null)))
                throw new InvalidOperationException(sourceScene + " lacked required combat dependencies.");

            if (gojo && (fighter.AoVisualSource == null || fighter.AkaVisualSource == null ||
                fighter.PurpleVisualSource == null))
                throw new InvalidOperationException(sourceScene + " lacks original orb visual prefabs.");

            // RequireComponent on DuelNgoFighter auto-adds these networking components.
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(copy, output, out bool ok);
            Object.DestroyImmediate(copy);
            if (!ok || prefab == null) throw new InvalidOperationException("Prefab creation failed: " + output);
            Debug.Log("[NGO LAN] Exported " + output);
            return prefab;
        }

        internal static void CopyDomainSettings(Scene source, GameObject target)
        {
            var domain = source.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<DuelDomain>(true)).Single();
            if (!target.TryGetComponent(out DuelDomain copy)) copy = target.AddComponent<DuelDomain>();
            EditorUtility.CopySerialized(domain, copy);
            var properties = new SerializedObject(copy);
            properties.FindProperty("status").objectReferenceValue = null;
            properties.FindProperty("scenery").arraySize = 0;
            properties.ApplyModifiedPropertiesWithoutUndo();
            var flash = source.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<BlackFlashHud>(true)).FirstOrDefault();
            if (flash != null && target.TryGetComponent(out DuelNgoFighter fighter))
            {
                fighter.BlackFlashContour = flash.blackMaterial;
                fighter.BlackFlashCore = flash.redMaterial;
            }
        }

        internal static void CopyPunchAudioSettings(Scene source, DuelNgoFighter fighter)
        {
            var impact = source.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<GojoImpactFeedback>(true)).FirstOrDefault();
            if (impact == null) return;
            fighter.BasicImpactClip = impact.basicImpactClip;
            fighter.EmpoweredImpactClip = impact.empoweredImpactClip;
            fighter.PunchImpactGain = impact.importedImpactGain;
        }

        private static SpellOrb OriginalOrbPrefab(HeldSpell spell)
        {
            return spell == null ? null : new SerializedObject(spell)
                .FindProperty("orbPrefab").objectReferenceValue as SpellOrb;
        }

        private static GameObject MakeBox(string name, Vector3 position, Vector3 scale, Color tint)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.position = position;
            obj.transform.localScale = scale;
            var renderer = obj.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader != null)
                {
                    var material = new Material(shader);
                    material.color = tint;
                    renderer.sharedMaterial = material;
                }
            }
            return obj;
        }

        private static void MakeArena()
        {
            MakeBox("Arena Floor", new Vector3(0f, -.35f, 0f), new Vector3(31f, .7f, 31f),
                new Color(.24f, .27f, .32f));
            var wallColor = new Color(.12f, .19f, .25f);
            MakeBox("North Boundary", new Vector3(0f, 2f, 15.5f), new Vector3(32f, 4f, 1f), wallColor);
            MakeBox("South Boundary", new Vector3(0f, 2f, -15.5f), new Vector3(32f, 4f, 1f), wallColor);
            MakeBox("West Boundary", new Vector3(-15.5f, 2f, 0f), new Vector3(1f, 4f, 32f), wallColor);
            MakeBox("East Boundary", new Vector3(15.5f, 2f, 0f), new Vector3(1f, 4f, 32f), wallColor);
        }

        private static void MakeCamera()
        {
            var obj = new GameObject("Local Follow Camera");
            obj.tag = "MainCamera";
            var camera = obj.AddComponent<Camera>();
            camera.fieldOfView = 65;
            camera.nearClipPlane = .15f;
            camera.farClipPlane = 200f;
            obj.AddComponent<AudioListener>();
            obj.AddComponent<DuelNgoCamera>();
            obj.transform.position = new Vector3(-12f, 8f, -12f);
            obj.transform.LookAt(Vector3.up);
        }

        private static void MakeLight()
        {
            var obj = new GameObject("Directional Light");
            var light = obj.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            obj.transform.rotation = Quaternion.Euler(52f, -28f, 0f);
            RenderSettings.ambientLight = new Color(.4f, .42f, .48f);
        }

        [MenuItem("Tools/JujutsuDuel/NGO/Build isolated Windows test client")]
        public static void BuildFromCommandLine()
        {
            Generate();
            BuildSavedArena(BuildPath);
        }

        public static void BuildSavedArenaFromCommandLine()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int output = Array.IndexOf(arguments, "-ngo-build-output");
            if (output < 0 || output + 1 >= arguments.Length || string.IsNullOrWhiteSpace(arguments[output + 1]))
                throw new ArgumentException("Supply -ngo-build-output with a standalone player path.");
            string path = Path.GetFullPath(arguments[output + 1]);
            if (!string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Supply a Windows .exe path for -ngo-build-output.");
            var buildOptions = Array.IndexOf(arguments, "-ngo-development") >= 0
                ? BuildOptions.Development : BuildOptions.None;
            if (Array.IndexOf(arguments, "-club-configure-menu") >= 0) ConnectClubMenuAssets();
            BuildSavedArena(path, buildOptions, Array.IndexOf(arguments, "-club-combined") >= 0);
        }

        private static void ConnectClubMenuAssets()
        {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
            var menu = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LocalDuelMenu>()).Single();
            var data = new SerializedObject(menu);
            const string gojo = "Assets/Art/Characters/GojoV10/";
            const string sukuna = "Assets/Art/Characters/SukunaV22/";
            void Assign(string property, Object asset)
            {
                if (asset == null) throw new InvalidOperationException("Club menu asset missing: " + property);
                data.FindProperty(property).objectReferenceValue = asset;
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long fileId))
                    Debug.Log("[Club Menu] " + property + " → " + asset.name + " (" + fileId + ")");
            }
            Assign("nightArena", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/DuelMenu/NightArena.png"));
            Assign("gojoPortrait", AssetDatabase.LoadAssetAtPath<GameObject>(gojo + "GojoV10.fbx"));
            Assign("sukunaPortrait", AssetDatabase.LoadAssetAtPath<GameObject>(sukuna + "SukunaV22.fbx"));
            Assign("gojoPortraitMaterial", AssetDatabase.LoadAssetAtPath<Material>(gojo + "GojoV10_Lit.mat"));
            Assign("gojoIdle", AssetDatabase.LoadAllAssetsAtPath(gojo + "Motions/GojoV10_MixamoIdle.fbx")
                .OfType<AnimationClip>().Single(clip => clip.name == "GojoV10_MixamoIdle"));
            Assign("sukunaIdle", AssetDatabase.LoadAllAssetsAtPath(sukuna + "Motions/SukunaV22_MixamoIdle.fbx")
                .OfType<AnimationClip>().Single(clip => clip.name == "SukunaV22_MixamoIdle"));
            data.ApplyModifiedProperties();
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save club menu asset references.");
            if (previous.Any(entry => entry.isActive)) EditorSceneManager.RestoreSceneManagerSetup(previous);
        }

        private static void BuildSavedArena(string path, BuildOptions buildOptions = BuildOptions.None, bool combined = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var options = new BuildPlayerOptions
            {
                scenes = combined
                    ? new[] { LocalDuelMenu.SelectionScene, LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene, ScenePath }
                    : new[] { ScenePath },
                target = BuildTarget.StandaloneWindows64,
                locationPathName = path,
                options = buildOptions
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("NGO test build failed: " + report.summary.result);
            Debug.Log("[NGO LAN] Windows test build succeeded: " + path);
        }
    }
}
#endif
