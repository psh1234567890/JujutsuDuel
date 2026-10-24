// Pipeline eval_file body. Add a non-interactive result banner to the existing Canvas.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
}
var hud = GameObject.Find("Prototype HUD");
var player = GameObject.Find("Player");
var dummy = GameObject.Find("TargetDummy");
var template = GameObject.Find("Prototype HUD/Dummy Health/Status");
if (hud == null || hud.GetComponent<Canvas>() == null || player == null || dummy == null
    || player.GetComponent<JujutsuDuel.Prototype.Health>() == null
    || dummy.GetComponent<JujutsuDuel.Prototype.Health>() == null || template == null
    || hud.GetComponent<JujutsuDuel.Prototype.DuelResult>() != null
    || hud.transform.Find("Duel Result") != null)
{
    throw new InvalidOperationException("Result UI is already configured or required references changed.");
}
var font = template.GetComponent<TMPro.TMP_Text>().font;
if (font == null)
{
    throw new InvalidOperationException("The existing HUD font is missing.");
}
string backup = System.IO.Path.GetFullPath("Backups/duel-result-setup-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path),
    System.IO.Path.Combine(backup, "Prototype-before-duel-result.unity"));
RectTransform Rect(string name, Transform parent)
{
    var item = new GameObject(name, typeof(RectTransform));
    Undo.RegisterCreatedObjectUndo(item, "Add duel result");
    item.transform.SetParent(parent, false);
    return item.GetComponent<RectTransform>();
}
TMPro.TMP_Text Text(RectTransform rect, float size)
{
    var text = Undo.AddComponent<TMPro.TextMeshProUGUI>(rect.gameObject);
    text.font = font;
    text.fontSize = size;
    text.alignment = TMPro.TextAlignmentOptions.Center;
    text.color = new Color(0.94f, 0.97f, 1f);
    text.raycastTarget = false;
    text.text = string.Empty;
    return text;
}
void Reference(Component component, string field, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
Undo.IncrementCurrentGroup();
int group = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add duel result banner");
var panel = Rect("Duel Result", hud.transform);
panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
panel.pivot = new Vector2(0.5f, 0.5f);
panel.anchoredPosition = new Vector2(0f, 65f);
panel.sizeDelta = new Vector2(360f, 112f);
var background = Undo.AddComponent<UnityEngine.UI.Image>(panel.gameObject);
background.color = new Color(0.025f, 0.04f, 0.065f, 0.96f);
background.raycastTarget = false;
var title = Rect("Outcome", panel);
title.anchorMin = new Vector2(0f, 0.35f);
title.anchorMax = Vector2.one;
title.offsetMin = new Vector2(12f, 0f);
title.offsetMax = new Vector2(-12f, -8f);
var titleText = Text(title, 34f);
titleText.fontStyle = TMPro.FontStyles.Bold;
var detail = Rect("Detail", panel);
detail.anchorMin = Vector2.zero;
detail.anchorMax = new Vector2(1f, 0.35f);
detail.offsetMin = new Vector2(12f, 10f);
detail.offsetMax = new Vector2(-12f, 0f);
var detailText = Text(detail, 18f);
panel.gameObject.SetActive(false);
var result = Undo.AddComponent<JujutsuDuel.Prototype.DuelResult>(hud);
Reference(result, "playerHealth", player.GetComponent<JujutsuDuel.Prototype.Health>());
Reference(result, "opponentHealth", dummy.GetComponent<JujutsuDuel.Prototype.Health>());
Reference(result, "resultPanel", panel.gameObject);
Reference(result, "outcomeLabel", titleText);
Reference(result, "detailLabel", detailText);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
{
    throw new InvalidOperationException("Could not save the scene.");
}
Undo.CollapseUndoOperations(group);
return new { backup, scene = scene.path, resultRule = "First LateUpdate with KO; both KO means draw",
    globalCombatStop = false, runtimeRestart = false };
