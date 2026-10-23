// Pipeline eval_file body. Configure accepted-hit knockback without replacing existing references.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

string root = System.IO.Path.GetFullPath(".");
if (root.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}

const string path = "Assets/Prefabs/Prototype/AkaOrb.prefab";
var dummy = GameObject.Find("TargetDummy");
var settings = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(path)
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>());
if (dummy == null || dummy.GetComponent<Rigidbody>() == null
    || dummy.GetComponent<JujutsuDuel.Prototype.CombatMotion>() != null
    || settings.FindProperty("knockbackDistance").floatValue != 0f
    || settings.FindProperty("knockbackDuration").floatValue != 0f)
{
    throw new InvalidOperationException("Knockback is already configured or the dummy has changed.");
}

foreach (string name in new[] { "AoOrb", "MurasakiOrb" })
{
    var other = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(
        "Assets/Prefabs/Prototype/" + name + ".prefab").GetComponent<JujutsuDuel.Prototype.SpellOrb>());
    if (other.FindProperty("knockbackDistance").floatValue != 0f
        || other.FindProperty("knockbackDuration").floatValue != 0f)
    {
        throw new InvalidOperationException("Another spell already has knockback configured.");
    }
}

string backup = System.IO.Path.Combine(root, "Backups", "aka-knockback-setup-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(path), System.IO.Path.Combine(backup, "AkaOrb.prefab"));
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path), System.IO.Path.Combine(backup, "Prototype.unity"));
var contents = PrefabUtility.LoadPrefabContents(path);
try
{
    var prefabSettings = new SerializedObject(contents.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
    prefabSettings.FindProperty("knockbackDistance").floatValue = 3f;
    prefabSettings.FindProperty("knockbackDuration").floatValue = 0.2f;
    prefabSettings.ApplyModifiedPropertiesWithoutUndo();
    PrefabUtility.SaveAsPrefabAsset(contents, path);
}
finally
{
    PrefabUtility.UnloadPrefabContents(contents);
}

Undo.AddComponent<JujutsuDuel.Prototype.CombatMotion>(dummy);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
{
    throw new InvalidOperationException("Could not save the configured scene.");
}
return new { prefab = path, scene = scene.path, backup, distanceMetres = 3,
    durationSeconds = 0.2f, extraDamage = false, online = false };
