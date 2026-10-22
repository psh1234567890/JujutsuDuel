// Pipeline eval_file body. Extend the saved scene; preserve Ao and existing HUDs.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
var player = GameObject.Find("Player");
const string prefabPath = "Assets/Prefabs/Prototype/AkaOrb.prefab";
const string materialPath = "Assets/Materials/Prototype/Aka.mat";

if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity" || player == null)
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var readerSettings = new SerializedObject(reader);
var ao = readerSettings.FindProperty("aoSpell").objectReferenceValue;

if (ao == null || player.GetComponents<JujutsuDuel.Prototype.HeldSpell>().Length != 1
    || GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(player) != 0
    || readerSettings.FindProperty("akaSpell").objectReferenceValue != null
    || player.transform.Find("Aka Hand Anchor") != null
    || System.IO.File.Exists(prefabPath) || System.IO.File.Exists(materialPath))
{
    throw new InvalidOperationException("Aka exists or the existing Ao setup needs attention.");
}

string backup = System.IO.Path.GetFullPath("Backups/aka-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "/Prototype-before-aka.unity");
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
material.name = "Aka";
material.SetColor("_BaseColor", new Color(1f, 0.035f, 0.07f));
AssetDatabase.CreateAsset(material, materialPath);
var template = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Prototype/AoOrb.prefab");
GameObject prefab;
try
{
    template.name = "AkaOrb";
    template.transform.Find("Visual").GetComponent<Renderer>().sharedMaterial = material;
    prefab = PrefabUtility.SaveAsPrefabAsset(template, prefabPath);
}
finally
{
    PrefabUtility.UnloadPrefabContents(template);
}

Undo.IncrementCurrentGroup();
int undoGroup = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add independent Aka holding and launch");
var anchor = new GameObject("Aka Hand Anchor");
Undo.RegisterCreatedObjectUndo(anchor, "Add Aka hand anchor");
anchor.transform.SetParent(player.transform, false);
anchor.transform.localPosition = new Vector3(0.65f, 1.4f, 0.45f);
var spell = Undo.AddComponent<JujutsuDuel.Prototype.HeldSpell>(player);
Reference(spell, "energy", player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>());
Reference(spell, "punchAttack", punch);
Reference(spell, "handAnchor", anchor.transform);
Reference(spell, "orbPrefab", prefab.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
Reference(reader, "akaSpell", spell);
Reference(punch, "akaSpell", spell);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
AssetDatabase.SaveAssets();
Undo.CollapseUndoOperations(undoGroup);
return new { scene = scene.path, backup, prefab = prefabPath, creationCost = 25,
    damage = 40, speed = 12, range = 20, input = "E: create, release and E again: launch",
    aoPreserved = new SerializedObject(reader).FindProperty("aoSpell").objectReferenceValue == ao };
