// Pipeline eval_file body. Wire the restart hint and register the scene without replacing existing entries.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
}
var hud = GameObject.Find("Prototype HUD");
var result = hud == null ? null : hud.GetComponent<JujutsuDuel.Prototype.DuelResult>();
var panel = hud == null ? null : hud.transform.Find("Duel Result") as RectTransform;
var title = panel == null ? null : panel.Find("Outcome") as RectTransform;
var detail = panel == null ? null : panel.Find("Detail") as RectTransform;
if (result == null || title == null || detail == null || panel.Find("Restart Hint") != null
    || new SerializedObject(result).FindProperty("restartLabel").objectReferenceValue != null)
{
    throw new InvalidOperationException("Restart is already configured or existing result UI changed.");
}
var font = detail.GetComponent<TMPro.TMP_Text>().font;
if (font == null)
{
    throw new InvalidOperationException("Existing result font is missing.");
}
string backup = System.IO.Path.GetFullPath("Backups/duel-restart-setup-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path),
    System.IO.Path.Combine(backup, "Prototype-before-restart.unity"));
System.IO.File.Copy(System.IO.Path.GetFullPath("ProjectSettings/EditorBuildSettings.asset"),
    System.IO.Path.Combine(backup, "EditorBuildSettings-before-restart.asset"));
var buildScenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
bool registered = false;
foreach (var entry in buildScenes)
{
    if (entry.path == scene.path)
    {
        if (!entry.enabled) throw new InvalidOperationException("The existing Prototype build entry is disabled.");
        registered = true;
    }
}
if (!registered)
{
    buildScenes.Add(new EditorBuildSettingsScene(scene.path, true));
    EditorBuildSettings.scenes = buildScenes.ToArray();
}
Undo.IncrementCurrentGroup();
int group = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add in-game restart hint");
Undo.RecordObject(panel, "Resize result panel");
Undo.RecordObject(title, "Move result title");
Undo.RecordObject(detail, "Move result detail");
panel.sizeDelta = new Vector2(panel.sizeDelta.x, 128f);
title.anchorMin = new Vector2(0f, 0.45f);
detail.anchorMin = new Vector2(0f, 0.22f);
detail.anchorMax = new Vector2(1f, 0.45f);
detail.offsetMin = new Vector2(12f, 0f);
var hint = new GameObject("Restart Hint", typeof(RectTransform));
Undo.RegisterCreatedObjectUndo(hint, "Add restart hint");
hint.transform.SetParent(panel, false);
var rect = hint.GetComponent<RectTransform>();
rect.anchorMin = Vector2.zero;
rect.anchorMax = new Vector2(1f, 0.22f);
rect.offsetMin = new Vector2(12f, 8f);
rect.offsetMax = new Vector2(-12f, 0f);
var text = Undo.AddComponent<TMPro.TextMeshProUGUI>(hint);
text.font = font;
text.fontSize = 15f;
text.alignment = TMPro.TextAlignmentOptions.Center;
text.color = new Color(0.75f, 0.83f, 0.9f);
text.raycastTarget = false;
text.text = string.Empty;
var settings = new SerializedObject(result);
settings.FindProperty("restartLabel").objectReferenceValue = text;
settings.ApplyModifiedPropertiesWithoutUndo();
EditorUtility.SetDirty(result);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
{
    throw new InvalidOperationException("Could not save the scene.");
}
Undo.CollapseUndoOperations(group);
return new { backup, scene = scene.path, restartKey = "R", registeredForReload = true,
    existingBuildEntriesPreserved = true, builtPlayerTested = false };
