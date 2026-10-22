// Pipeline eval_file body. Extends the existing HUD without rebuilding it.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

if (Application.isPlaying || EditorApplication.isCompiling
    || scene.path != "Assets/Scenes/Prototype.unity" || scene.isDirty)
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

var player = GameObject.Find("Player");
var hud = GameObject.Find("Prototype HUD");
var sourcePanel = GameObject.Find("Prototype HUD/Dummy Health");

if (player == null || hud == null || sourcePanel == null
    || player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>() != null
    || GameObject.Find("Prototype HUD/Cursed Energy") != null)
{
    throw new InvalidOperationException("Energy setup exists or the prototype objects are missing.");
}

void Reference(Component component, string field, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedProperties();
}

Undo.IncrementCurrentGroup();
int undoGroup = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add cursed energy and empowered punch");
var energy = Undo.AddComponent<JujutsuDuel.Prototype.CursedEnergy>(player);
Reference(player.GetComponent<JujutsuDuel.Prototype.PunchAttack>(), "energy", energy);

var panel = UnityEngine.Object.Instantiate(sourcePanel, hud.transform);
panel.name = "Cursed Energy";
Undo.RegisterCreatedObjectUndo(panel, "Add cursed energy and empowered punch");
Undo.DestroyObjectImmediate(panel.GetComponent<JujutsuDuel.Prototype.DummyHealthBar>());
var rect = panel.GetComponent<RectTransform>();
rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
rect.pivot = new Vector2(0.5f, 0f);
rect.anchoredPosition = new Vector2(0f, 24f);
var fill = panel.transform.Find("Track/Fill").GetComponent<RectTransform>();
fill.anchorMax = Vector2.one;
fill.GetComponent<UnityEngine.UI.Image>().color = new Color(0.10f, 0.75f, 0.92f);
var value = panel.transform.Find("Health Value").GetComponent<TMPro.TMP_Text>();
value.name = "Energy Value";
value.text = "100 / 100";
var status = panel.transform.Find("Status").GetComponent<TMPro.TMP_Text>();
status.text = "CURSED ENERGY";
status.fontSize = 18f;
var binding = Undo.AddComponent<JujutsuDuel.Prototype.CursedEnergyBar>(panel);
Reference(binding, "energy", energy);
Reference(binding, "fill", fill);
Reference(binding, "valueLabel", value);
Reference(binding, "statusLabel", status);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
Undo.CollapseUndoOperations(undoGroup);
return new { scene = scene.path, energy = 100, cost = 20, damage = 35, input = "Shift + LMB" };
