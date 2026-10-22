// Pipeline eval_file body. Creates a local primitive prefab and attaches the Ao flow.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

var player = GameObject.Find("Player");
const string prefabPath = "Assets/Prefabs/Prototype/AoOrb.prefab";
const string materialPath = "Assets/Materials/Prototype/Ao.mat";

if (player == null || player.GetComponent<JujutsuDuel.Prototype.HeldSpell>() != null
    || System.IO.File.Exists(prefabPath) || System.IO.File.Exists(materialPath))
{
    throw new InvalidOperationException("Ao setup exists or the player is missing.");
}

if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
{
    AssetDatabase.CreateFolder("Assets", "Prefabs");
}

if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Prototype"))
{
    AssetDatabase.CreateFolder("Assets/Prefabs", "Prototype");
}

void Reference(Component component, string field, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedProperties();
}

var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
material.name = "Ao";
material.SetColor("_BaseColor", new Color(0.02f, 0.32f, 1f));
AssetDatabase.CreateAsset(material, materialPath);
var template = new GameObject("Ao Orb");
template.AddComponent<JujutsuDuel.Prototype.SpellOrb>();
var visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
visual.name = "Visual";
visual.transform.SetParent(template.transform, false);
visual.transform.localScale = Vector3.one * 0.48f;
UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
var renderer = visual.GetComponent<Renderer>();
renderer.sharedMaterial = material;
renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
var prefab = PrefabUtility.SaveAsPrefabAsset(template, prefabPath);
UnityEngine.Object.DestroyImmediate(template);

Undo.IncrementCurrentGroup();
int undoGroup = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add Ao creation, hold and launch");
var anchor = new GameObject("Ao Hand Anchor");
Undo.RegisterCreatedObjectUndo(anchor, "Add Ao hand anchor");
anchor.transform.SetParent(player.transform, false);
anchor.transform.localPosition = new Vector3(-0.65f, 1.4f, 0.45f);
var spell = Undo.AddComponent<JujutsuDuel.Prototype.HeldSpell>(player);
Reference(spell, "energy", player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>());
Reference(spell, "punchAttack", player.GetComponent<JujutsuDuel.Prototype.PunchAttack>());
Reference(spell, "handAnchor", anchor.transform);
Reference(spell, "orbPrefab", prefab.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
Reference(player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>(), "aoSpell", spell);
Reference(player.GetComponent<JujutsuDuel.Prototype.PunchAttack>(), "aoSpell", spell);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
AssetDatabase.SaveAssets();
Undo.CollapseUndoOperations(undoGroup);
return new { scene = scene.path, prefab = prefabPath, creationCost = 25,
    damage = 40, speed = 12, range = 20, input = "Q: create, Q again: launch" };
