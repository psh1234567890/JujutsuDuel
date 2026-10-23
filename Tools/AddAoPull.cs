// Pipeline eval_file body. Configure only Ao attraction and a movable training dummy.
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

const string prefabPath = "Assets/Prefabs/Prototype/AoOrb.prefab";
var dummy = GameObject.Find("TargetDummy");
var capsule = dummy == null ? null : dummy.GetComponent<CapsuleCollider>();
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
var prefabSettings = new SerializedObject(prefab.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
if (dummy == null || capsule == null || dummy.GetComponent<Rigidbody>() != null
    || prefabSettings.FindProperty("pullRadius").floatValue != 0f
    || prefabSettings.FindProperty("pullSpeed").floatValue != 0f)
{
    throw new InvalidOperationException("Ao pull is already configured or the dummy has changed.");
}

foreach (string other in new[] { "AkaOrb", "MurasakiOrb" })
{
    var otherSettings = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(
        "Assets/Prefabs/Prototype/" + other + ".prefab")
        .GetComponent<JujutsuDuel.Prototype.SpellOrb>());
    if (otherSettings.FindProperty("pullRadius").floatValue != 0f
        || otherSettings.FindProperty("pullSpeed").floatValue != 0f)
    {
        throw new InvalidOperationException("Another spell already has attraction configured.");
    }
}

string backup = System.IO.Path.Combine(root, "Backups", "ao-pull-setup-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(prefabPath),
    System.IO.Path.Combine(backup, "AoOrb-before-pull.prefab"));
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path),
    System.IO.Path.Combine(backup, "Prototype-before-pull.unity"));

var contents = PrefabUtility.LoadPrefabContents(prefabPath);
try
{
    var settings = new SerializedObject(contents.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
    settings.FindProperty("pullRadius").floatValue = 3f;
    settings.FindProperty("pullSpeed").floatValue = 3f;
    settings.ApplyModifiedPropertiesWithoutUndo();
    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
}
finally
{
    PrefabUtility.UnloadPrefabContents(contents);
}

var body = Undo.AddComponent<Rigidbody>(dummy);
body.isKinematic = true;
body.useGravity = false;
body.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
EditorUtility.SetDirty(body);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
{
    throw new InvalidOperationException("Could not save the configured scene.");
}

return new { prefab = prefabPath, scene = scene.path, backup,
    radiusMetres = 3, speedMetresPerSecond = 3, durationSeconds = 3,
    extraDamage = false, playerPull = false, online = false };
