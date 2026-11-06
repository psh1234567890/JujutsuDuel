#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JujutsuDuel.Online;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;
namespace JujutsuDuel.EditorTools
{
public static class OnlineDuelSetup
{
    static TMP_FontAsset font;
    static readonly Color Ink = new Color(.035f, .055f, .08f), Paper = new Color(.92f, .95f, .98f);
    [MenuItem("Tools/JujutsuDuel/Online/Create movement scene")]
    public static void CreateScene()
    {
        if (Application.isPlaying || EditorApplication.isCompiling)
            throw new InvalidOperationException("Stop Play and wait for compilation.");
        for (int i = 0; i < SceneManager.sceneCount; ++i)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Unsaved scene preserved.");
        if (File.Exists(OnlineDuelClient.ScenePath))
            return; // Never rebuild over user scene edits.
        var setup = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BlackFlashKoreanSetup.FontPath);
            var online = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Online Movement");
            var client = root.AddComponent<OnlineDuelClient>();
            client.gojo =
                CopyActor(online, LocalDuelMenu.GojoScene, "P1 Gojo", new Vector3(-4, 0, 0), out var environment);
            client.sukuna = CopyActor(online, LocalDuelMenu.SukunaScene, "P2 Sukuna", new Vector3(4, 0, 0), out _);
            foreach (var collider in environment.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            // Walls are visual in this phase. Authoritative center bounds account for radius.
            foreach (string name in new[] { "North Wall", "South Wall", "East Wall", "West Wall" })
            {
                var wall = environment.transform.Find(name);
                if (wall == null)
                    continue;
                var p = wall.localPosition;
                bool x = Mathf.Abs(p.x) > Mathf.Abs(p.z);
                if (x)
                    p.x = Mathf.Sign(p.x) * (OnlineRules.ArenaHalf + wall.localScale.x / 2f);
                else
                    p.z = Mathf.Sign(p.z) * (OnlineRules.ArenaHalf + wall.localScale.z / 2f);
                wall.localPosition = p;
                    // A low boundary rail keeps the reused chase camera from
                    // hiding its actor when it follows outside the playfield.
                    var scale = wall.localScale;
                    scale.y = .18f;
                    wall.localScale = scale;
                    p.y = .09f;
                    wall.localPosition = p;
            }
            var light = new GameObject("Online Sun", typeof(Light)).GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.transform.rotation = Quaternion.Euler(48, -30, 0);
            client.gojoCamera = CameraFor("Gojo View", client.gojo, client.sukuna);
            client.sukunaCamera = CameraFor("Sukuna View", client.sukuna, client.gojo);
            client.sukunaCamera.gameObject.SetActive(false);
            client.viewCamera = client.gojoCamera.GetComponent<Camera>();
            var canvas = new GameObject("Online HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                                        typeof(GraphicRaycaster))
                             .GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var panel = Rect("Connection Panel", canvas.transform, new Vector2(0, 1), new Vector2(20, -18),
                             new Vector2(640, 190));
            panel.gameObject.AddComponent<Image>().color = new Color(Ink.r, Ink.g, Ink.b, .92f);
            Label("Title", panel, new Vector2(18, -12), new Vector2(600, 30), "JUJUTSU DUEL / 온라인 이동 테스트", 22);
            client.addressField =
                Field("Address", panel, new Vector2(18, -53), new Vector2(225, 36), "127.0.0.1", false);
            client.portField = Field("Port", panel, new Vector2(253, -53), new Vector2(90, 36), "27888", true);
            client.connectButton = Button("Connect", panel, new Vector2(354, -53), new Vector2(112, 36), "접속");
            client.disconnectButton =
                Button("Disconnect", panel, new Vector2(476, -53), new Vector2(145, 36), "접속 종료");
            client.statusLabel =
                Label("Status", panel, new Vector2(18, -101), new Vector2(605, 60), "서버 접속 대기", 17);
            var lower = Rect("Information Panel", canvas.transform, new Vector2(0, 0), new Vector2(20, 175),
                             new Vector2(630, 155));
            lower.gameObject.AddComponent<Image>().color = new Color(Ink.r, Ink.g, Ink.b, .9f);
            client.playersLabel = Label("Players", lower, new Vector2(18, -12), new Vector2(600, 130), "", 17);
            client.returnButton = Button("Return", canvas.transform, new Vector2(1000, -20), new Vector2(255, 44),
                                         "로컬 캐릭터 선택으로");
            if (!EditorSceneManager.SaveScene(online, OnlineDuelClient.ScenePath))
                throw new IOException("Could not save online scene.");
        }
        finally
        {
            EditorSceneManager.RestoreSceneManagerSetup(setup);
        }
    }
    static Transform CopyActor(Scene online, string path, string name, Vector3 position, out GameObject environment)
    {
        var source = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var nav = source.GetRootGameObjects()
                          .SelectMany(o => o.GetComponentsInChildren<LocalDuelNavigation>(true))
                          .Single();
            // Sukuna's saved scene also preserves an inactive Gojo visual.
            // Select the actual active loadout, never the first hidden component.
            var sourceMotion = nav.player.GetComponentsInChildren<GojoTwoHitMotion>(true)
                .Single(m => m.isActiveAndEnabled && m.animator != null);
            if (sourceMotion == null || sourceMotion.animator == null)
                throw new InvalidOperationException("Saved local character presentation missing.");
            var actor = new GameObject(name);
            SceneManager.MoveGameObjectToScene(actor, online);
            actor.transform.position = position;
            var visual = Object.Instantiate(sourceMotion.animator.gameObject, actor.transform, false);
            // Only copy the prepared appearance. No input, motor, AI, attack, defence or summon behaviour.
            foreach (var script in visual.GetComponentsInChildren<MonoBehaviour>(true))
                Object.DestroyImmediate(script);
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            var animator = visual.GetComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            var motion = visual.AddComponent<GojoMotionPresenter>();
            Ref(motion, "animator", animator);
            Ref(motion, "actor", actor.transform);
            Ref(motion, "idleClip", sourceMotion.idle);
            Ref(motion, "walkClip", sourceMotion.walk);
            Ref(motion, "punchClip", sourceMotion.combo.jab);
            var settings = new SerializedObject(motion);
            settings.FindProperty("referenceWalkSpeed").floatValue = OnlineRules.Speed;
            settings.ApplyModifiedPropertiesWithoutUndo();
            environment = null;
            if (name.StartsWith("P1", StringComparison.Ordinal))
            {
                environment = Object.Instantiate(source.GetRootGameObjects().Single(o => o.name == "Environment"));
                SceneManager.MoveGameObjectToScene(environment, online);
                environment.name = "Online Environment";
            }
            return actor.transform;
        }
        finally
        {
            EditorSceneManager.CloseScene(source, true);
        }
    }
    static PrototypeCamera CameraFor(string name, Transform target, Transform other)
    {
        var go = new GameObject(name, typeof(Camera), typeof(AudioListener));
        go.tag = "MainCamera";
        var camera = go.GetComponent<Camera>();
        camera.backgroundColor = Ink;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 250;
        var rig = go.AddComponent<PrototypeCamera>();
        Ref(rig, "target", target);
        Ref(rig, "secondaryTarget", other);
        var fields = new SerializedObject(rig);
        fields.FindProperty("offset").vector3Value = new Vector3(0, 7, -10);
        fields.FindProperty("allowZoom").boolValue = true;
        fields.FindProperty("minimumDistance").floatValue = 8;
        fields.FindProperty("maximumDistance").floatValue = 78;
        fields.ApplyModifiedPropertiesWithoutUndo();
        return rig;
    }
    static void Ref(Object target, string field, Object value)
    {
        var s = new SerializedObject(target);
        s.FindProperty(field).objectReferenceValue = value;
        s.ApplyModifiedPropertiesWithoutUndo();
    }
    static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = new Vector2(0, 1);
        r.anchoredPosition = position;
        r.sizeDelta = size;
        return r;
    }
    static TMP_Text Label(string name, Transform parent, Vector2 position, Vector2 size, string value, float points)
    {
        var t = Rect(name, parent, new Vector2(0, 1), position, size).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = value;
        t.fontSize = points;
        t.color = Paper;
        t.raycastTarget = false;
        return t;
    }
    static Button Button(string name, Transform parent, Vector2 position, Vector2 size, string label)
    {
        var r = Rect(name, parent, new Vector2(0, 1), position, size);
        r.gameObject.AddComponent<Image>().color = new Color(.12f, .25f, .33f);
        var b = r.gameObject.AddComponent<Button>();
        var t = Label("Label", r, Vector2.zero, size, label, 18);
        t.alignment = TextAlignmentOptions.Center;
        return b;
    }
    static TMP_InputField Field(string name, Transform parent, Vector2 position, Vector2 size, string value,
                                bool numeric)
    {
        var r = Rect(name, parent, new Vector2(0, 1), position, size);
        r.gameObject.AddComponent<Image>().color = new Color(.13f, .16f, .19f);
        var field = r.gameObject.AddComponent<TMP_InputField>();
        var text = (TextMeshProUGUI)Label("Value", r, new Vector2(8, -4), size - new Vector2(16, 8), value, 19);
        field.textViewport = r;
        field.textComponent = text;
        field.text = value;
        field.characterLimit = numeric ? 5 : 64;
        if (numeric)
            field.contentType = TMP_InputField.ContentType.IntegerNumber;
        return field;
    }
    [MenuItem("Tools/JujutsuDuel/Online/Build Windows client")]
    public static void Build()
    {
        Directory.CreateDirectory("Logs/OnlinePhase12");
        CreateScene();
        var plugin = AssetImporter.GetAtPath("Assets/Plugins/x86_64/JujutsuNet.dll") as PluginImporter;
        if (plugin == null)
            throw new FileNotFoundException("BuildOnlineServer.ps1 must succeed first.");
        plugin.SetCompatibleWithAnyPlatform(false);
        plugin.SetCompatibleWithEditor(true);
        plugin.SetEditorData("CPU", "x86_64");
        plugin.SetEditorData("OS", "Windows");
        plugin.SetCompatibleWithPlatform(BuildTarget.StandaloneWindows64, true);
        plugin.SetPlatformData(BuildTarget.StandaloneWindows64, "CPU", "x86_64");
        plugin.SaveAndReimport();
        string folder = "Build/OnlinePhase12-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var result = BuildPipeline.BuildPlayer(
            new BuildPlayerOptions { scenes = new[] { LocalDuelMenu.SelectionScene, LocalDuelMenu.GojoScene,
                                                      LocalDuelMenu.SukunaScene, OnlineDuelClient.ScenePath },
                                     locationPathName = folder + "/JujutsuDuel.exe",
                                     target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
        File.WriteAllText("Logs/OnlinePhase12/build.json",
                          JsonUtility.ToJson(
                              new Record { result = result.summary.result.ToString(),
                                           errors = result.summary.totalErrors, warnings = result.summary.totalWarnings,
                                           executable = Path.GetFullPath(folder + "/JujutsuDuel.exe") },
                              true));
        if (result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Online client build failed.");
        // Bundle the app-local C++ runtime with the player; do not install a
        // system redistributable on a second PC just to run the client.
        foreach (string dll in Directory.GetFiles("Server/build/Release", "*.dll"))
            if (Path.GetFileName(dll) != "JujutsuNet.dll")
                File.Copy(dll, Path.Combine(folder, Path.GetFileName(dll)), true);
        string notices = Path.Combine(folder, "ThirdPartyNotices");
        Directory.CreateDirectory(notices);
        foreach (string file in Directory.GetFiles("Server/ThirdPartyNotices", "*.txt"))
            File.Copy(file, Path.Combine(notices, Path.GetFileName(file)), true);
    }
    [Serializable]
    sealed class Record
    {
        public string result, executable;
        public int errors, warnings;
    }
}
}
#endif
