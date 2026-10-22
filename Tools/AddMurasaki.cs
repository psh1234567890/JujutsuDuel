// Pipeline eval_file body. Add in-hand fusion to the existing saved prototype.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
var player = GameObject.Find("Player");
const string prefabPath = "Assets/Prefabs/Prototype/MurasakiOrb.prefab";
const string materialPath = "Assets/Materials/Prototype/Murasaki.mat";

if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity" || player == null)
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var readerSettings = new SerializedObject(reader);
var ao = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("aoSpell").objectReferenceValue;
var aka = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("akaSpell").objectReferenceValue;
if (ao == null || aka == null || ao == aka
    || player.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>() != null
    || GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(player) != 0
    || player.transform.Find("Murasaki Hand Anchor") != null
    || System.IO.File.Exists(prefabPath) || System.IO.File.Exists(materialPath))
{
    throw new InvalidOperationException("Fusion exists or the two-hand setup needs attention.");
}

string backup = System.IO.Path.GetFullPath("Backups/murasaki-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "/Prototype-before-murasaki.unity");
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid backup location.");
}
System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(backup));
System.IO.File.Copy(scene.path, backup, false);

void Reference(Component component, string field, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedProperties();
}

var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
material.name = "Murasaki";
material.SetColor("_BaseColor", new Color(0.58f, 0.06f, 1f));
AssetDatabase.CreateAsset(material, materialPath);
var template = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Prototype/AoOrb.prefab");
GameObject prefab;
try
{
    template.name = "MurasakiOrb";
    var visual = template.transform.Find("Visual");
    visual.localScale = Vector3.one * 0.76f;
    visual.GetComponent<Renderer>().sharedMaterial = material;
    var orbSettings = new SerializedObject(template.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
    orbSettings.FindProperty("damage").intValue = 80;
    orbSettings.FindProperty("radius").floatValue = 0.38f;
    orbSettings.ApplyModifiedPropertiesWithoutUndo();
    prefab = PrefabUtility.SaveAsPrefabAsset(template, prefabPath);
}
finally
{
    PrefabUtility.UnloadPrefabContents(template);
}

Undo.IncrementCurrentGroup();
int undoGroup = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add held Murasaki fusion and separate launch");
var anchor = new GameObject("Murasaki Hand Anchor");
Undo.RegisterCreatedObjectUndo(anchor, "Add Murasaki hand anchor");
anchor.transform.SetParent(player.transform, false);
anchor.transform.localPosition = new Vector3(0f, 1.4f, 1f);
var fusion = Undo.AddComponent<JujutsuDuel.Prototype.MurasakiSpell>(player);
Reference(fusion, "aoSpell", ao);
Reference(fusion, "akaSpell", aka);
Reference(fusion, "punchAttack", punch);
Reference(fusion, "handAnchor", anchor.transform);
Reference(fusion, "orbPrefab", prefab.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
Reference(ao, "fusionSpell", fusion);
Reference(aka, "fusionSpell", fusion);
Reference(reader, "murasakiSpell", fusion);
Reference(punch, "murasakiSpell", fusion);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
AssetDatabase.SaveAssets();
Undo.CollapseUndoOperations(undoGroup);
return new { scene = scene.path, backup, prefab = prefabPath, fusionExtraCost = 0,
    damage = 80, speed = 12, range = 20, input = "F: fuse, release and F again: launch" };
