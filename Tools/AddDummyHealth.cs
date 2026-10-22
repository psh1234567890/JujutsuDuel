// Pipeline eval_file body. Adds health and a non-interactive uGUI HUD in Edit mode.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

if (Application.isPlaying || EditorApplication.isCompiling
    || scene.path != "Assets/Scenes/Prototype.unity" || scene.isDirty)
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

var dummy = GameObject.Find("TargetDummy");

if (dummy == null || dummy.GetComponent<JujutsuDuel.Prototype.Health>() != null
    || GameObject.Find("Prototype HUD") != null)
{
    throw new InvalidOperationException("Health setup already exists or the dummy is missing.");
}

var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(
    "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");

if (font == null)
{
    throw new InvalidOperationException("Import TMP essential resources before creating the HUD.");
}

void Reference(Component component, string field, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedProperties();
}

RectTransform Rect(string name, Transform parent)
{
    var item = new GameObject(name, typeof(RectTransform));
    Undo.RegisterCreatedObjectUndo(item, "Add dummy health");
    item.transform.SetParent(parent, false);
    return item.GetComponent<RectTransform>();
}

UnityEngine.UI.Image Image(RectTransform rect, Color color)
{
    var image = Undo.AddComponent<UnityEngine.UI.Image>(rect.gameObject);
    image.color = color;
    image.raycastTarget = false;
    return image;
}

TMPro.TextMeshProUGUI Text(RectTransform rect, string value, float size,
    TMPro.TextAlignmentOptions alignment)
{
    var text = Undo.AddComponent<TMPro.TextMeshProUGUI>(rect.gameObject);
    text.font = font;
    text.fontSize = size;
    text.text = value;
    text.alignment = alignment;
    text.color = new Color(0.94f, 0.97f, 1f);
    text.raycastTarget = false;
    return text;
}

Undo.IncrementCurrentGroup();
int undoGroup = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add dummy health");
var health = Undo.AddComponent<JujutsuDuel.Prototype.Health>(dummy);
var hud = Rect("Prototype HUD", null);
var canvas = Undo.AddComponent<Canvas>(hud.gameObject);
canvas.renderMode = RenderMode.ScreenSpaceOverlay;
canvas.sortingOrder = 10;
var scaler = Undo.AddComponent<UnityEngine.UI.CanvasScaler>(hud.gameObject);
scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
scaler.referenceResolution = new Vector2(1280f, 720f);
scaler.matchWidthOrHeight = 0.5f;
Undo.AddComponent<UnityEngine.UI.GraphicRaycaster>(hud.gameObject);

var panel = Rect("Dummy Health", hud);
panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
panel.pivot = new Vector2(0.5f, 1f);
panel.anchoredPosition = new Vector2(0f, -24f);
panel.sizeDelta = new Vector2(320f, 82f);
Image(panel, new Color(0.025f, 0.04f, 0.065f, 0.94f));

var title = Rect("Status", panel);
title.anchorMin = new Vector2(0f, 0.5f);
title.anchorMax = Vector2.one;
title.offsetMin = new Vector2(16f, 1f);
title.offsetMax = new Vector2(-125f, -10f);
var status = Text(title, "DUMMY", 19f, TMPro.TextAlignmentOptions.MidlineLeft);
status.fontStyle = TMPro.FontStyles.Bold;

var number = Rect("Health Value", panel);
number.anchorMin = new Vector2(0.5f, 0.5f);
number.anchorMax = Vector2.one;
number.offsetMin = new Vector2(0f, 1f);
number.offsetMax = new Vector2(-16f, -10f);
var label = Text(number, "100 / 100", 19f, TMPro.TextAlignmentOptions.MidlineRight);

var track = Rect("Track", panel);
track.anchorMin = Vector2.zero;
track.anchorMax = new Vector2(1f, 0f);
track.pivot = new Vector2(0.5f, 0f);
track.offsetMin = new Vector2(16f, 16f);
track.offsetMax = new Vector2(-16f, 34f);
Image(track, new Color(0.17f, 0.20f, 0.26f));

var fill = Rect("Fill", track);
fill.anchorMin = Vector2.zero;
fill.anchorMax = Vector2.one;
fill.offsetMin = fill.offsetMax = Vector2.zero;
Image(fill, new Color(0.95f, 0.25f, 0.31f));

var binding = Undo.AddComponent<JujutsuDuel.Prototype.DummyHealthBar>(panel.gameObject);
Reference(binding, "targetHealth", health);
Reference(binding, "fill", fill);
Reference(binding, "healthLabel", label);
Reference(binding, "statusLabel", status);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
Undo.CollapseUndoOperations(undoGroup);
return new { scene = scene.path, health = 100, punchDamage = 20, hud = "uGUI + TMP" };
