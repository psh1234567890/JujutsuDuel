// Pipeline eval_file body. Create a renderer-free slash and wire the optional Sukuna loadout.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
}
const string path = "Assets/Prefabs/Prototype/DismantleSlash.prefab";
var player = GameObject.Find("Player");
if (player == null || player.GetComponent<JujutsuDuel.Prototype.DismantleAttack>() != null
    || player.transform.Find("Technique Cast Origin") != null || AssetDatabase.LoadMainAssetAtPath(path) != null
    || player.GetComponent<JujutsuDuel.Prototype.Health>() == null
    || player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>() == null)
{
    throw new InvalidOperationException("Dismantle is already configured or the player changed.");
}
string backup = System.IO.Path.GetFullPath("Backups/dismantle-setup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path), System.IO.Path.Combine(backup, "Prototype-before-dismantle.unity"));
var root = new GameObject("Dismantle Slash");
GameObject prefab;
try
{
    var slash = root.AddComponent<JujutsuDuel.Prototype.SpellOrb>();
    var settings = new SerializedObject(slash);
    settings.FindProperty("attackKind").enumValueIndex = (int)JujutsuDuel.Prototype.AttackKind.Dismantle;
    settings.FindProperty("damage").intValue = 30;
    settings.FindProperty("speed").floatValue = 30f;
    settings.FindProperty("maximumDistance").floatValue = 20f;
    settings.FindProperty("radius").floatValue = 0.2f;
    settings.ApplyModifiedPropertiesWithoutUndo();
    prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
}
finally
{
    UnityEngine.Object.DestroyImmediate(root);
}
Undo.IncrementCurrentGroup();
int group = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add Sukuna Dismantle loadout");
var origin = new GameObject("Technique Cast Origin");
Undo.RegisterCreatedObjectUndo(origin, "Add technique cast origin");
origin.transform.SetParent(player.transform, false);
origin.transform.localPosition = new Vector3(0f, 1.4f, 0.65f);
var ability = Undo.AddComponent<JujutsuDuel.Prototype.DismantleAttack>(player);
var abilitySettings = new SerializedObject(ability);
abilitySettings.FindProperty("energy").objectReferenceValue = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
abilitySettings.FindProperty("punchAttack").objectReferenceValue = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
abilitySettings.FindProperty("castOrigin").objectReferenceValue = origin.transform;
abilitySettings.FindProperty("slashPrefab").objectReferenceValue = prefab.GetComponent<JujutsuDuel.Prototype.SpellOrb>();
abilitySettings.ApplyModifiedPropertiesWithoutUndo();
var readerSettings = new SerializedObject(player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>());
readerSettings.FindProperty("dismantleAttack").objectReferenceValue = ability;
readerSettings.ApplyModifiedPropertiesWithoutUndo();
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
{
    throw new InvalidOperationException("Could not save Dismantle references.");
}
Undo.CollapseUndoOperations(group);
return new { backup, path, scene = scene.path, defaultLoadout = "Gojo preserved", sukunaInput = "Q",
    rendererFree = prefab.GetComponentsInChildren<Renderer>(true).Length == 0,
    temporary = new { damage = 30, energyCost = 15, cooldown = 0.6f, speed = 30, range = 20 } };
