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

namespace JujutsuDuel.EditorTools
{
    public static class PracticeSessionSetup
    {
        private static readonly Color Paper = new Color(0.94f, 0.97f, 1f);
        private static TMP_FontAsset font;

        [MenuItem("Tools/JujutsuDuel/Gameplay/Add practice pause and control guide")]
        public static void Configure()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish importing first.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != GojoSpellHandsSetup.ScenePath)
                throw new InvalidOperationException("Open the saved current Gojo practice scene first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Dirty scene preserved. Save deliberately before setup.");

            var hud = GameObject.Find("Prototype HUD");
            var player = GameObject.Find("Player");
            var canvas = hud != null ? hud.GetComponent<Canvas>() : null;
            var result = hud != null ? hud.GetComponent<DuelResult>() : null;
            var input = player != null ? player.GetComponent<PlayerInputReader>() : null;
            var scaler = hud != null ? hud.GetComponent<UnityEngine.UI.CanvasScaler>() : null;
            if (canvas == null || result == null || input == null || scaler == null
                || scaler.uiScaleMode != UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize)
                throw new InvalidOperationException("Expected existing scaled uGUI, result and player references.");
            if (hud.GetComponent<PracticeSessionControls>() != null)
            {
                Debug.Log("PRACTICE_CONTROLS_ALREADY_CONFIGURED: existing tuning preserved.");
                return;
            }
            font = hud.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).FirstOrDefault(f => f != null);
            var events = UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include,
                FindObjectsSortMode.None).Where(e => e.gameObject.scene == scene).ToArray();
            if (font == null || events.Length > 1 || hud.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null)
                throw new InvalidOperationException("Expected existing TMP font and raycaster, at most one EventSystem.");
            var reader = new SerializedObject(input);
            var ao = reader.FindProperty("aoSpell").objectReferenceValue as HeldSpell;
            var aka = reader.FindProperty("akaSpell").objectReferenceValue as HeldSpell;
            var fusion = reader.FindProperty("murasakiSpell").objectReferenceValue as MurasakiSpell;
            if (ao == null || aka == null || fusion == null) throw new InvalidOperationException("Existing spell references required.");

            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string backup = "Backups/PracticeControls-" + id;
            Directory.CreateDirectory(backup);
            File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            int rootsBefore = scene.rootCount;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Add opt-in practice pause and guide");
            try
            {
                var root = Rect("Practice Controls", hud.transform, Vector2.zero, Vector2.one,
                    new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                root.offsetMin = root.offsetMax = Vector2.zero;
                var help = Button("Help Button", root, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(24f, -24f), new Vector2(248f, 34f), "F1  CONTROLS     |     ESC  PAUSE", 13f);

                var status = Panel("Spell Status", root, new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-24f, 24f), new Vector2(296f, 110f), new Color(0.015f, 0.03f, 0.045f, 0.90f));
                var aoText = Label("Ao State", status, new Vector2(12f, -10f), new Vector2(274f, 22f),
                    "Q  AO        CREATE", 14f, new Color(0.38f, 0.68f, 1f));
                var akaText = Label("Aka State", status, new Vector2(12f, -32f), new Vector2(274f, 22f),
                    "E  AKA       CREATE", 14f, new Color(1f, 0.43f, 0.43f));
                var fusionText = Label("Purple State", status, new Vector2(12f, -54f), new Vector2(274f, 22f),
                    "F  PURPLE   HOLD AO + AKA", 14f, new Color(0.80f, 0.60f, 1f));
                var punchText = Label("Punch Hint", status, new Vector2(12f, -81f), new Vector2(274f, 20f),
                    "LMB  JAB > STRAIGHT   |   SHIFT  POWER", 11f, Paper);

                var overlay = Rect("Pause Overlay", root, Vector2.zero, Vector2.one,
                    new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                overlay.offsetMin = overlay.offsetMax = Vector2.zero;
                var dim = Undo.AddComponent<UnityEngine.UI.Image>(overlay.gameObject);
                dim.color = new Color(0.008f, 0.015f, 0.025f, 0.93f);
                dim.raycastTarget = true;
                var card = Panel("Pause Guide", overlay, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(640f, 500f), new Color(0.035f, 0.055f, 0.08f, 1f));
                Label("Title", card, new Vector2(32f, -28f), new Vector2(576f, 42f), "PAUSED", 32f, Paper);
                Label("Subtitle", card, new Vector2(32f, -76f), new Vector2(576f, 24f),
                    "Practice is frozen. Resume to continue the same moment.", 15f, new Color(0.67f, 0.75f, 0.83f));
                string[] keys = { "W A S D", "MOUSE / WHEEL", "SPACE", "LEFT CLICK", "SHIFT + CLICK", "Q / E", "F", "C" };
                string[] actions = { "Move", "Aim / zoom", "Dash  (10 CE)", "Jab > straight  (click again to chain)",
                    "One empowered jab  (20 CE)", "Create Ao / Aka (25 CE), then press again to fire",
                    "Hold both > combine Purple > press again to fire", "Infinity defense  (10 CE, 2 seconds)" };
                for (int i = 0; i < keys.Length; i++)
                {
                    float y = -122f - i * 29f;
                    Label("Key " + i, card, new Vector2(32f, y), new Vector2(156f, 24f), keys[i], 14f,
                        new Color(0.42f, 0.78f, 1f));
                    Label("Action " + i, card, new Vector2(194f, y), new Vector2(414f, 24f), actions[i], 14f, Paper);
                }
                Label("Held Warning", card, new Vector2(32f, -364f), new Vector2(576f, 24f),
                    "Holding a spell blocks punches. Casting and firing need separate presses.", 13f,
                    new Color(1f, 0.78f, 0.42f));
                var resume = Button("Resume Button", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 56f), new Vector2(240f, 44f), "RESUME   [ ESC / F1 ]", 16f);
                Label("Restart Hint", card, new Vector2(32f, -457f), new Vector2(576f, 22f),
                    "After a match: press R to start again.", 13f, new Color(0.67f, 0.75f, 0.83f));
                overlay.gameObject.SetActive(false);

                if (events.Length == 0)
                {
                    var eventHost = new GameObject("Practice UI EventSystem");
                    Undo.RegisterCreatedObjectUndo(eventHost, "Add practice EventSystem");
                    eventHost.transform.SetParent(hud.transform, false);
                    Undo.AddComponent<EventSystem>(eventHost);
                    var module = Undo.AddComponent<InputSystemUIInputModule>(eventHost);
                    module.AssignDefaultActions();
                }
                var controls = Undo.AddComponent<PracticeSessionControls>(hud);
                var settings = new SerializedObject(controls);
                void Wire(string name, UnityEngine.Object value) { settings.FindProperty(name).objectReferenceValue = value; }
                Wire("duel", result); Wire("pausePanel", overlay.gameObject); Wire("helpButton", help); Wire("resumeButton", resume);
                Wire("ao", ao); Wire("aka", aka); Wire("fusion", fusion);
                Wire("aoStatus", aoText); Wire("akaStatus", akaText); Wire("fusionStatus", fusionText); Wire("punchHint", punchText);
                settings.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save configured scene.");
                Undo.CollapseUndoOperations(group);
                Directory.CreateDirectory("Logs/Gameplay-20261027/PracticeControls");
                File.WriteAllText("Logs/Gameplay-20261027/PracticeControls/setup.json",
                    Newtonsoft.Json.JsonConvert.SerializeObject(new { scene = scene.path, backup,
                        rootsBefore, rootsAfter = scene.rootCount, existingHudPreserved = true,
                        referenceResolution = scaler.referenceResolution.ToString(),
                        font = font.name, eventSystems = events.Length == 0 ? 1 : events.Length,
                        created = "F1/Esc guide, pause overlay, spell-state labels; no new models or combat tuning" },
                        Newtonsoft.Json.Formatting.Indented));
                Debug.Log("PRACTICE_CONTROLS_READY: " + scene.path);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        [MenuItem("Tools/JujutsuDuel/Gameplay/Complete existing pause guide")]
        public static void CompleteGuide()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
                || scene.path != GojoSpellHandsSetup.ScenePath)
                throw new InvalidOperationException("Saved current practice scene in Edit mode required.");
            var hud = GameObject.Find("Prototype HUD");
            var card = hud != null ? hud.transform.Find("Practice Controls/Pause Overlay/Pause Guide") as RectTransform : null;
            if (card == null || card.Find("Action 7") != null) return;
            font = hud.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).First(f => f != null);
            string backup = "Backups/PracticeGuide-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Directory.CreateDirectory(backup); File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            Undo.RecordObject(card, "Complete pause guide");
            card.sizeDelta = new Vector2(card.sizeDelta.x, 500f);
            Label("Key 7", card, new Vector2(32f, -325f), new Vector2(156f, 24f), "C", 14f, new Color(0.42f, 0.78f, 1f));
            Label("Action 7", card, new Vector2(194f, -325f), new Vector2(414f, 24f), "Infinity defense  (10 CE, 2 seconds)", 14f, Paper);
            var warning = card.Find("Held Warning") as RectTransform;
            var restart = card.Find("Restart Hint") as RectTransform;
            Undo.RecordObject(warning, "Move pause guide footer");
            Undo.RecordObject(restart, "Move pause guide footer");
            warning.anchoredPosition = new Vector2(32f, -364f);
            restart.anchoredPosition = new Vector2(32f, -457f);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save completed pause guide.");
            Debug.Log("PRACTICE_GUIDE_COMPLETED: C defense key included; " + backup);
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max,
            Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Add practice UI");
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max; rect.pivot = pivot;
            rect.anchoredPosition = position; rect.sizeDelta = size;
            return rect;
        }

        [MenuItem("Tools/JujutsuDuel/Gameplay/Add practice frame pacing options")]
        public static void AddFrameOptions()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != GojoSpellHandsSetup.ScenePath)
                throw new InvalidOperationException("Open the saved practice scene in Edit mode first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var hud = GameObject.Find("Prototype HUD");
            var card = hud != null ? hud.transform.Find("Practice Controls/Pause Overlay/Pause Guide") as RectTransform : null;
            if (card == null || hud.GetComponent<PracticeSessionControls>() == null)
                throw new InvalidOperationException("Existing practice guide required.");
            if (hud.GetComponent<PracticeFramePacing>() != null)
            {
                Debug.Log("FRAME_OPTIONS_ALREADY_CONFIGURED: existing settings preserved.");
                return;
            }
            if (card.Find("Action 7") == null || card.Find("Frame Mode Button") != null)
                throw new InvalidOperationException("Expected complete guide without a partial frame-options row.");
            font = hud.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).First(f => f != null);
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string backup = "Backups/FrameOptions-" + id;
            Directory.CreateDirectory(backup); File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            Undo.RecordObject(card, "Add frame-pacing options");
            card.sizeDelta = new Vector2(card.sizeDelta.x, 564f);
            var button = Button("Frame Mode Button", card, Vector2.up, Vector2.up,
                new Vector2(32f, -404f), new Vector2(324f, 36f), "FRAME PACING: DISPLAY SYNC", 14f);
            Label("Frame Mode Hint", card, new Vector2(370f, -404f), new Vector2(238f, 36f),
                "Click to cycle: Sync / 60 / 120 / Off", 12f, new Color(0.67f, 0.75f, 0.83f));
            var restart = card.Find("Restart Hint") as RectTransform;
            Undo.RecordObject(restart, "Move guide footer");
            restart.anchoredPosition = new Vector2(32f, -521f);
            var pacing = Undo.AddComponent<PracticeFramePacing>(hud);
            var settings = new SerializedObject(pacing);
            settings.FindProperty("modeButton").objectReferenceValue = button;
            settings.FindProperty("modeLabel").objectReferenceValue = button.GetComponentInChildren<TMP_Text>();
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save frame options.");
            Directory.CreateDirectory("Logs/GameplayLoop2-20261027");
            File.WriteAllText("Logs/GameplayLoop2-20261027/frame-options-setup.json",
                Newtonsoft.Json.JsonConvert.SerializeObject(new { scene = scene.path, backup,
                    defaultMode = "DisplaySync", runtimeOnly = true, playerPrefsWritten = false,
                    projectSettingsEdited = false, combatTuningChanged = false }, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("FRAME_OPTIONS_READY: " + scene.path);
        }

        private static RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, Color color)
        {
            var rect = Rect(name, parent, anchor, anchor, pivot, position, size);
            var image = Undo.AddComponent<UnityEngine.UI.Image>(rect.gameObject);
            image.color = color; image.raycastTarget = false;
            return rect;
        }

        [MenuItem("Tools/JujutsuDuel/Gameplay/Add stationary opponent option")]
        public static void AddOpponentOptions()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != GojoSpellHandsSetup.ScenePath)
                throw new InvalidOperationException("Open the saved current practice scene in Edit mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var hud = GameObject.Find("Prototype HUD");
            var target = GameObject.Find("PracticeOpponent");
            var card = hud != null ? hud.transform.Find("Practice Controls/Pause Overlay/Pause Guide") as RectTransform : null;
            var controls = hud != null ? hud.transform.Find("Practice Controls") as RectTransform : null;
            if (card == null || controls == null || target == null || target.GetComponent<PracticeOpponent>() == null
                || hud.GetComponent<DuelResult>() == null || hud.GetComponent<PracticeFramePacing>() == null)
                throw new InvalidOperationException("Existing practice UI, pacing and opponent references required.");
            if (hud.GetComponent<PracticeOpponentOptions>() != null)
            {
                Debug.Log("OPPONENT_OPTIONS_ALREADY_CONFIGURED: existing settings preserved.");
                return;
            }
            if (card.Find("Opponent Mode Button") != null || controls.Find("Opponent Mode Hint") != null)
                throw new InvalidOperationException("Partial opponent options preserved; inspect before repair.");
            font = hud.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).First(f => f != null);
            string backup = "Backups/OpponentOptions-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup); File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Add stationary practice opponent option");
            try
            {
                Undo.RecordObject(card, "Extend practice guide");
                card.sizeDelta = new Vector2(card.sizeDelta.x, 624f);
                var button = Button("Opponent Mode Button", card, Vector2.up, Vector2.up,
                    new Vector2(32f, -448f), new Vector2(324f, 36f), "OPPONENT: SPARRING", 14f);
                Label("Opponent Mode Description", card, new Vector2(370f, -448f), new Vector2(238f, 36f),
                    "Stationary = no AI attacks", 12f, new Color(0.67f, 0.75f, 0.83f));
                var hint = Label("Opponent Mode Hint", controls, new Vector2(24f, -66f), new Vector2(248f, 22f),
                    "SPARRING: AI ON", 12f, new Color(0.67f, 0.75f, 0.83f));
                var restart = card.Find("Restart Hint") as RectTransform;
                Undo.RecordObject(restart, "Move guide footer");
                restart.anchoredPosition = new Vector2(32f, -581f);
                var options = Undo.AddComponent<PracticeOpponentOptions>(hud);
                var settings = new SerializedObject(options);
                settings.FindProperty("opponent").objectReferenceValue = target.GetComponent<PracticeOpponent>();
                settings.FindProperty("duel").objectReferenceValue = hud.GetComponent<DuelResult>();
                settings.FindProperty("modeButton").objectReferenceValue = button;
                settings.FindProperty("modeLabel").objectReferenceValue = button.GetComponentInChildren<TMP_Text>();
                settings.FindProperty("hudModeLabel").objectReferenceValue = hint;
                settings.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save opponent options.");
                Undo.CollapseUndoOperations(group);
                Directory.CreateDirectory("Logs/GameplayLoop2-20261027");
                File.WriteAllText("Logs/GameplayLoop2-20261027/opponent-options-setup.json",
                    Newtonsoft.Json.JsonConvert.SerializeObject(new { scene = scene.path, backup,
                        defaultMode = "Sparring", healthOrEnergyChanged = false, assetsReplaced = false,
                        persistentPreferencesWritten = false }, Newtonsoft.Json.Formatting.Indented));
                Debug.Log("OPPONENT_OPTIONS_READY: " + scene.path);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        private static TMP_Text Label(string name, Transform parent, Vector2 position, Vector2 size,
            string text, float fontSize, Color color)
        {
            var rect = Rect(name, parent, Vector2.up, Vector2.up, Vector2.up, position, size);
            var label = Undo.AddComponent<TextMeshProUGUI>(rect.gameObject);
            label.font = font; label.text = text; label.fontSize = fontSize;
            label.color = color; label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            return label;
        }

        [MenuItem("Tools/JujutsuDuel/Gameplay/Add paused practice restart button")]
        public static void AddPracticeRestart()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || scene.path != GojoSpellHandsSetup.ScenePath)
                throw new InvalidOperationException("Saved current practice scene in Edit mode required.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene preserved.");
            var hud = GameObject.Find("Prototype HUD");
            var card = hud != null ? hud.transform.Find("Practice Controls/Pause Overlay/Pause Guide") as RectTransform : null;
            var controls = hud != null ? hud.GetComponent<PracticeSessionControls>() : null;
            var resume = card != null ? card.Find("Resume Button") as RectTransform : null;
            if (card == null || controls == null || resume == null || hud.GetComponent<PracticeOpponentOptions>() == null)
                throw new InvalidOperationException("Complete current practice controls required.");
            if (controls.RestartButton != null)
            {
                Debug.Log("PRACTICE_RESTART_ALREADY_CONFIGURED: existing UI preserved.");
                return;
            }
            if (card.Find("Restart Practice Button") != null) throw new InvalidOperationException("Partial restart UI preserved.");
            font = hud.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).First(f => f != null);
            string backup = "Backups/PracticeRestart-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Directory.CreateDirectory(backup); File.Copy(scene.path, backup + "/GojoSpellHandsSparring.unity");
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Add explicit paused round restart");
            try
            {
                Undo.RecordObject(resume, "Align Resume next to restart");
                resume.anchorMin = resume.anchorMax = Vector2.zero;
                resume.pivot = Vector2.zero;
                resume.anchoredPosition = new Vector2(32f, 56f);
                resume.sizeDelta = new Vector2(272f, 44f);
                var resumeLabel = resume.GetComponentInChildren<TMP_Text>();
                Undo.RecordObject(resumeLabel.rectTransform, "Fit Resume label");
                resumeLabel.rectTransform.sizeDelta = new Vector2(256f, 44f);
                var restart = Button("Restart Practice Button", card, new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-32f, 56f), new Vector2(272f, 44f), "RESTART ROUND", 16f);
                restart.GetComponent<UnityEngine.UI.Image>().color = new Color(0.22f, 0.12f, 0.13f, 1f);
                var footer = card.Find("Restart Hint").GetComponent<TMP_Text>();
                Undo.RecordObject(footer, "Explain explicit round reset");
                footer.text = "Restart resets HP + energy. Settings stay. R works after a match.";
                var settings = new SerializedObject(controls);
                settings.FindProperty("restartButton").objectReferenceValue = restart;
                settings.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save practice restart UI.");
                Undo.CollapseUndoOperations(group);
                Debug.Log("PRACTICE_RESTART_READY: explicit round reset; " + backup);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        private static UnityEngine.UI.Button Button(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, string text, float fontSize)
        {
            var rect = Panel(name, parent, anchor, pivot, position, size, new Color(0.08f, 0.18f, 0.25f, 0.96f));
            rect.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            var button = Undo.AddComponent<UnityEngine.UI.Button>(rect.gameObject);
            button.targetGraphic = rect.GetComponent<UnityEngine.UI.Image>();
            var colors = button.colors;
            colors.normalColor = Color.white; colors.highlightedColor = new Color(0.70f, 0.91f, 1f);
            colors.pressedColor = new Color(0.40f, 0.71f, 0.90f); colors.selectedColor = Color.white;
            button.colors = colors;
            var label = Label("Label", rect, new Vector2(8f, 0f), new Vector2(size.x - 16f, size.y), text, fontSize, Paper);
            label.alignment = TextAlignmentOptions.Midline;
            return button;
        }
    }
}
#endif
