#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JujutsuDuel.EditorTools
{
    public static class LocalDuelSetup
    {
        private const string Source = "Assets/Scenes/GojoSpellHandsSparring.unity";
        private const string SukunaModel = "Assets/Art/Characters/SukunaMixamoTrial/Sukuna_Mixamo_NeutralIdle.fbx";
        private static TMP_FontAsset font;
        private static readonly Color Ink = new Color(0.025f, 0.04f, 0.065f);
        private static readonly Color Paper = new Color(0.94f, 0.97f, 1f);

        [MenuItem("Tools/JujutsuDuel/Local Duel/1 Build game scenes")]
        public static void BuildScenes()
        {
            Guard();
            string[] paths = { LocalDuelMenu.SelectionScene, LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene };
            if (paths.Any(File.Exists)) throw new IOException("Local Duel scenes already exist; no scene was overwritten.");
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SukunaModel) == null)
                throw new FileNotFoundException("Prepared Sukuna model missing.");
            Directory.CreateDirectory("Logs/LocalDuel-20261102");
            File.Copy("ProjectSettings/EditorBuildSettings.asset", "Logs/LocalDuel-20261102/build-settings-before.asset", false);
            var source = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);
            font = UnityEngine.Object.FindAnyObjectByType<Canvas>().GetComponentsInChildren<TMP_Text>(true)
                .Select(t => t.font).First(f => f != null);
            MakeBattle(source, LocalDuelMenu.GojoScene, CombatCharacter.Gojo);
            source = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);
            MakeBattle(source, LocalDuelMenu.SukunaScene, CombatCharacter.Sukuna);
            MakeSelection();
            var scenes = EditorBuildSettings.scenes.ToList();
            foreach (string path in paths)
                if (!scenes.Any(s => s.path == path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("LOCAL_DUEL_SCENES_READY: selection and both character scenes saved; original combat scene preserved.");
        }

        [MenuItem("Tools/JujutsuDuel/Local Duel/4 Fit opponent HUD labels")]
        public static void FitHudLabels()
        {
            Guard();
            foreach (string path in new[] { LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var player = GameObject.Find("Player").GetComponent<Health>();
                foreach (var bar in UnityEngine.Object.FindObjectsByType<DummyHealthBar>())
                {
                    bool isPlayer = Get<Health>(bar, "targetHealth") == player;
                    bool isGojo = path == LocalDuelMenu.GojoScene ? isPlayer : !isPlayer;
                    Set(bar, "aliveLabel", isGojo ? "GOJO" : "SUKUNA");
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save HUD labels.");
            }
            EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
        }

        private static void Guard()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish compiling/importing first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene preserved.");
        }

        private static void MakeBattle(Scene source, string path, CombatCharacter character)
        {
            if (!EditorSceneManager.SaveScene(source, path, true)) throw new IOException("Could not copy combat scene.");
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var player = GameObject.Find("Player");
            var enemy = GameObject.Find("PracticeOpponent");
            var hud = GameObject.Find("Prototype HUD");
            if (player == null || enemy == null || hud == null) throw new InvalidOperationException("Combat source incomplete.");
            var oldMotion = player.GetComponentInChildren<GojoTwoHitMotion>();
            var combo = player.GetComponent<GojoTwoHitCombo>();
            if (oldMotion == null || combo == null) throw new InvalidOperationException("Approved combat motion missing.");
            var input = player.GetComponent<PlayerInputReader>();
            Set(input, "character", (int)character);
            Set(player.GetComponent<PlayerMotor>(), "moveSpeed", 16f);
            Set(enemy.GetComponent<PlayerMotor>(), "moveSpeed", 6f);
            var duel = hud.GetComponent<DuelResult>();
            var controls = hud.GetComponent<PracticeSessionControls>();
            string playerName = character == CombatCharacter.Gojo ? "GOJO" : "SUKUNA";
            string enemyName = character == CombatCharacter.Gojo ? "SUKUNA" : "GOJO";
            Set(duel, "playerName", playerName);
            Set(duel, "opponentName", enemyName);
            Set(controls, "character", (int)character);
            foreach (var bar in hud.GetComponentsInChildren<DummyHealthBar>(true))
            {
                var target = Get<Health>(bar, "targetHealth");
                Set(bar, "aliveLabel", target == player.GetComponent<Health>() ? playerName : enemyName);
            }

            // Opponent rules stay the existing approach-and-punch AI. Only its
            // capsule presentation is replaced by a prepared humanoid model.
            foreach (var renderer in enemy.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            var enemyVisual = CreateModel(scene, enemy.transform, character == CombatCharacter.Gojo);
            var enemyMotion = enemyVisual.AddComponent<GojoMotionPresenter>();
            Set(enemyMotion, "animator", enemyVisual.GetComponent<Animator>());
            Set(enemyMotion, "actor", enemy.transform);
            Set(enemyMotion, "motor", enemy.GetComponent<PlayerMotor>());
            Set(enemyMotion, "punch", enemy.GetComponent<PunchAttack>());
            Set(enemyMotion, "health", enemy.GetComponent<Health>());
            Set(enemyMotion, "life", enemy.GetComponent<CombatantDefeat>());
            Set(enemyMotion, "idleClip", character == CombatCharacter.Gojo ? GojoAnimationSetup.Clip(SukunaModel) : oldMotion.idle);
            Set(enemyMotion, "walkClip", oldMotion.walk);
            Set(enemyMotion, "punchClip", combo.jab);
            Set(enemyMotion, "punchWindow", new Vector3(0f, combo.jab.length * combo.jabContact, combo.jab.length));
            Set(enemyMotion, "referenceWalkSpeed", 5.5f);
            var reaction = enemy.GetComponent<DummyHitReaction>();
            if (reaction != null)
            {
                Set(reaction, "visual", enemyVisual.transform);
                Set(reaction, "bodyRenderer", enemyVisual.GetComponentInChildren<Renderer>());
            }

            if (character == CombatCharacter.Sukuna)
            {
                var model = CreateModel(scene, player.transform, true);
                var motion = model.AddComponent<GojoTwoHitMotion>();
                EditorUtility.CopySerialized(oldMotion, motion);
                motion.animator = model.GetComponent<Animator>();
                motion.corrections = null;
                motion.leftEmpoweredFist = motion.rightEmpoweredFist = null;
                motion.idle = GojoAnimationSetup.Clip(SukunaModel);
                oldMotion.gameObject.SetActive(false);
                foreach (var spell in player.GetComponents<HeldSpell>()) spell.enabled = false;
                foreach (var fusion in player.GetComponents<MurasakiSpell>()) fusion.enabled = false;
                foreach (var infinity in player.GetComponents<InfinityDefense>()) infinity.enabled = false;
                var dismantle = player.GetComponent<DismantleAttack>() ?? player.AddComponent<DismantleAttack>();
                var cleave = player.GetComponent<CleaveAttack>() ?? player.AddComponent<CleaveAttack>();
                var amplification = player.GetComponent<DomainAmplification>() ?? player.AddComponent<DomainAmplification>();
                dismantle.enabled = cleave.enabled = amplification.enabled = true;
                var energy = player.GetComponent<CursedEnergy>();
                var punch = player.GetComponent<PunchAttack>();
                var cast = player.transform.Find("Technique Cast Origin");
                if (cast == null) throw new InvalidOperationException("Existing cast origin missing.");
                Set(dismantle, "energy", energy); Set(dismantle, "punchAttack", punch);
                Set(dismantle, "cleaveAttack", cleave); Set(dismantle, "castOrigin", cast);
                Set(dismantle, "slashPrefab", AssetDatabase.LoadAssetAtPath<SpellOrb>("Assets/Prefabs/Prototype/DismantleSlash.prefab"));
                Set(cleave, "energy", energy); Set(cleave, "punchAttack", punch);
                Set(amplification, "energy", energy);
                Set(input, "dismantleAttack", dismantle); Set(input, "cleaveAttack", cleave);
                Set(input, "domainAmplification", amplification);
                Set(controls, "amplification", amplification);
                Set(punch, "cleaveAttack", cleave);
                foreach (string field in new[] { "aoSpell", "akaSpell", "murasakiSpell", "infinityDefense" }) Set(input, field, null);
                foreach (string field in new[] { "aoSpell", "akaSpell", "murasakiSpell" }) Set(punch, field, null);
                var guide = controls.PausePanel.transform;
                Text(guide, "Action 5", "Dismantle (Q, 15 CE) / Cleave (E, 25 CE, close range)");
                Text(guide, "Action 6", "Unassigned in this prototype");
                Text(guide, "Action 7", "Toggle Domain Amplification; techniques blocked while active");
                Text(guide, "Held Warning", "Dismantle is invisible in flight. F has no assigned technique.");
            }
            Text(controls.PausePanel.transform, "Action 4", "One empowered right punch (20 CE)");
            Text(controls.PausePanel.transform, "Subtitle", playerName + " vs " + enemyName + " / basic approach-and-punch AI");
            Text(controls.PausePanel.transform, "Restart Hint", "Restart recreates HP, energy, spells and all queued attacks.");
            var nav = hud.AddComponent<LocalDuelNavigation>();
            nav.duel = duel; nav.controls = controls;
            nav.player = player.GetComponent<Health>(); nav.opponent = enemy.GetComponent<Health>();
            nav.pauseReturnButton = Button("Character Select", controls.PausePanel.transform,
                new Vector2(0.5f, 0f), new Vector2(0f, 48f), new Vector2(280f, 38f), "CHARACTER SELECT", Ink);
            var result = Get<GameObject>(duel, "resultPanel").GetComponent<RectTransform>();
            result.sizeDelta = new Vector2(560f, 350f);
            Place(Get<TMP_Text>(duel, "outcomeLabel").rectTransform, new Vector2(0f, 112f), new Vector2(520f, 65f));
            Place(Get<TMP_Text>(duel, "detailLabel").rectTransform, new Vector2(0f, 58f), new Vector2(520f, 35f));
            Place(Get<TMP_Text>(duel, "restartLabel").rectTransform, new Vector2(0f, 18f), new Vector2(520f, 30f));
            nav.rematchButton = Button("Rematch", result, Vector2.one * 0.5f,
                new Vector2(0f, -46f), new Vector2(300f, 44f), "REMATCH  /  R", new Color(0.12f, 0.28f, 0.4f));
            nav.resultReturnButton = Button("Character Select", result, Vector2.one * 0.5f,
                new Vector2(0f, -105f), new Vector2(300f, 44f), "CHARACTER SELECT", Ink);
            Label("Match Name", hud.transform, new Vector2(0.5f, 1f), new Vector2(0f, -25f),
                new Vector2(410f, 26f), playerName + "  vs  " + enemyName + "   /   LOCAL DUEL", 16f, Paper);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save duel scene.");
        }

        private static GameObject CreateModel(Scene scene, Transform parent, bool sukuna)
        {
            if (!sukuna) return GojoAnimationSetup.CreateCharacter(scene, parent);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SukunaModel), scene);
            model.name = "Sukuna Combat Visual";
            model.transform.SetParent(parent, false);
            var renderers = model.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            model.transform.localScale *= 1.88f / bounds.size.y;
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            model.transform.position -= new Vector3(bounds.center.x - parent.position.x,
                bounds.min.y - parent.position.y, bounds.center.z - parent.position.z);
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Characters/SukunaTrial/Sukuna_Review_Lit.mat");
            if (material == null) throw new InvalidOperationException("Prepared Sukuna material missing.");
            foreach (var renderer in renderers) renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
            model.GetComponent<Animator>().applyRootMotion = false;
            model.GetComponent<Animator>().runtimeAnimatorController = null;
            return model;
        }

        private static void MakeSelection()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Ink;
            var canvas = new GameObject("Local Duel Selection", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f); scaler.matchWidthOrHeight = 0.5f;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Label("Eyebrow", canvas.transform, Vector2.one * 0.5f, new Vector2(0f, 245f), new Vector2(1000f, 28f),
                "LOCAL DUEL   /   VS BASIC AI", 17f, new Color(0.55f, 0.65f, 0.76f));
            Label("Title", canvas.transform, Vector2.one * 0.5f, new Vector2(0f, 190f), new Vector2(1000f, 80f), "JUJUTSU DUEL", 58f, Paper);
            Label("Subtitle", canvas.transform, Vector2.one * 0.5f, new Vector2(0f, 125f), new Vector2(1000f, 30f),
                "Choose your fighter", 22f, Paper);
            var menu = canvas.gameObject.AddComponent<LocalDuelMenu>();
            menu.gojoButton = Button("Choose Gojo", canvas.transform, Vector2.one * 0.5f,
                new Vector2(-260f, 12f), new Vector2(470f, 95f), "PLAY AS GOJO", new Color(0.10f, 0.27f, 0.40f));
            menu.sukunaButton = Button("Choose Sukuna", canvas.transform, Vector2.one * 0.5f,
                new Vector2(260f, 12f), new Vector2(470f, 95f), "PLAY AS SUKUNA", new Color(0.40f, 0.13f, 0.19f));
            Label("Gojo Kit", canvas.transform, Vector2.one * 0.5f, new Vector2(-260f, -90f), new Vector2(470f, 80f),
                "Q / E   Ao / Aka: hold, then fire\nF   Combine Purple     C   Infinity", 18f, new Color(0.58f, 0.79f, 1f));
            Label("Sukuna Kit", canvas.transform, Vector2.one * 0.5f, new Vector2(260f, -90f), new Vector2(470f, 80f),
                "Q   Dismantle     E   Cleave\nC   Domain Amplification     F   Unassigned", 18f, new Color(1f, 0.62f, 0.67f));
            Label("Controls", canvas.transform, Vector2.one * 0.5f, new Vector2(0f, -185f), new Vector2(1120f, 60f),
                "WASD  Move     MOUSE  Aim     LMB  Punch     SHIFT + LMB  Power     SPACE  Dash\nESC / F1  Pause and controls     R  Rematch after result", 17f, Paper);
            menu.status = Label("Status", canvas.transform, Vector2.one * 0.5f, new Vector2(0f, -262f), new Vector2(1120f, 35f),
                "Prototype: 100 HP / 1000 CE. Opponent uses approach + basic punches.", 15f, new Color(0.55f, 0.65f, 0.76f));
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, LocalDuelMenu.SelectionScene)) throw new IOException("Could not save selection.");
        }

        private static void Set(UnityEngine.Object target, string name, object value)
        {
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(name) ?? throw new MissingFieldException(target.GetType().Name, name);
            if (value == null || value is UnityEngine.Object) property.objectReferenceValue = value as UnityEngine.Object;
            else if (value is string text) property.stringValue = text;
            else if (value is int number) property.intValue = number;
            else if (value is float scalar) property.floatValue = scalar;
            else if (value is Vector3 vector) property.vector3Value = vector;
            else throw new ArgumentException("Unsupported field value.");
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static T Get<T>(UnityEngine.Object target, string name) where T : UnityEngine.Object
        {
            return new SerializedObject(target).FindProperty(name).objectReferenceValue as T;
        }

        private static void Text(Transform root, string name, string text)
        {
            var label = root.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.name == name);
            if (label != null) label.text = text;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = Vector2.one * 0.5f; rect.anchoredPosition = position; rect.sizeDelta = size;
            return rect;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }

        private static TMP_Text Label(string name, Transform parent, Vector2 anchor, Vector2 position,
            Vector2 size, string text, float fontSize, Color color)
        {
            var label = Rect(name, parent, anchor, position, size).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font; label.fontSize = fontSize; label.color = color; label.text = text;
            label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
            return label;
        }

        private static Button Button(string name, Transform parent, Vector2 anchor, Vector2 position,
            Vector2 size, string text, Color color)
        {
            var rect = Rect(name, parent, anchor, position, size);
            rect.gameObject.AddComponent<Image>().color = color;
            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors; colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f); button.colors = colors;
            Label("Label", rect, Vector2.one * 0.5f, Vector2.zero, size - new Vector2(20f, 6f), text, 20f, Paper);
            return button;
        }
    }
}
#endif
