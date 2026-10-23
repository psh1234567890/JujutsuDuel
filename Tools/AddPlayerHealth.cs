// Pipeline eval_file body: extend the saved scene with player damage reception and a second HUD.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
}
var player = GameObject.Find("Player");
var hud = GameObject.Find("Prototype HUD");
var template = GameObject.Find("Prototype HUD/Dummy Health");
var visual = player == null ? null : player.transform.Find("Visual");
var renderer = visual == null ? null : visual.GetComponent<Renderer>();
if (player == null || hud == null || template == null || renderer == null
    || player.GetComponent<JujutsuDuel.Prototype.Health>() != null
    || player.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>() != null
    || player.GetComponent<JujutsuDuel.Prototype.CombatMotion>() != null
    || GameObject.Find("Prototype HUD/Player Health") != null
    || template.GetComponent<JujutsuDuel.Prototype.DummyHealthBar>() == null
    || template.transform.Find("Track/Fill") == null
    || template.transform.Find("Health Value") == null || template.transform.Find("Status") == null)
{
    throw new InvalidOperationException("Player health is already configured or required references changed.");
}
string backup = System.IO.Path.GetFullPath("Backups/player-health-setup-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path),
    System.IO.Path.Combine(backup, "Prototype-before-player-health.unity"));
void Reference(Component component, string field, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
Undo.IncrementCurrentGroup();
int undoGroup = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add player health and HUD");
var health = Undo.AddComponent<JujutsuDuel.Prototype.Health>(player);
Undo.AddComponent<JujutsuDuel.Prototype.CombatMotion>(player);
var reaction = Undo.AddComponent<JujutsuDuel.Prototype.DummyHitReaction>(player);
Reference(reaction, "visual", visual);
Reference(reaction, "bodyRenderer", renderer);
var panel = UnityEngine.Object.Instantiate(template, hud.transform, false);
panel.name = "Player Health";
Undo.RegisterCreatedObjectUndo(panel, "Add player health HUD");
var rect = panel.GetComponent<RectTransform>();
rect.anchorMin = rect.anchorMax = Vector2.zero;
rect.pivot = Vector2.zero;
rect.anchoredPosition = new Vector2(24f, 24f);
var binding = panel.GetComponent<JujutsuDuel.Prototype.DummyHealthBar>();
Reference(binding, "targetHealth", health);
Reference(binding, "fill", panel.transform.Find("Track/Fill"));
Reference(binding, "healthLabel", panel.transform.Find("Health Value").GetComponent<TMPro.TMP_Text>());
Reference(binding, "statusLabel", panel.transform.Find("Status").GetComponent<TMPro.TMP_Text>());
var bindingSettings = new SerializedObject(binding);
bindingSettings.FindProperty("aliveLabel").stringValue = "PLAYER";
bindingSettings.ApplyModifiedPropertiesWithoutUndo();
panel.transform.Find("Status").GetComponent<TMPro.TMP_Text>().text = "PLAYER";
panel.transform.Find("Track/Fill").GetComponent<UnityEngine.UI.Image>().color = new Color(0.12f, 0.82f, 0.58f);
EditorUtility.SetDirty(binding);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
{
    throw new InvalidOperationException("Could not save the player health scene.");
}
Undo.CollapseUndoOperations(undoGroup);
return new { scene = scene.path, backup, playerHealth = 100, existingDummyHudPreserved = true,
    defeatControls = false, matchResult = false, runtimeRestart = false };
