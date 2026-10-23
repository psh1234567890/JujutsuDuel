// Pipeline eval_file body. Change only the saved Ao prefab's flight-impact lifetime.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

const string path = "Assets/Prefabs/Prototype/AoOrb.prefab";
string root = System.IO.Path.GetFullPath(".");
if (root.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}

foreach (string other in new[] { "AkaOrb", "MurasakiOrb" })
{
    var otherOrb = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/" + other + ".prefab")
        .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
    if (new SerializedObject(otherOrb).FindProperty("persistenceDuration").floatValue != 0f)
    {
        throw new InvalidOperationException("Another spell already has a field lifetime; inspect it first.");
    }
}

var contents = PrefabUtility.LoadPrefabContents(path);
string backup;
try
{
    var orb = contents.GetComponent<JujutsuDuel.Prototype.SpellOrb>();
    var settings = new SerializedObject(orb);
    var duration = settings.FindProperty("persistenceDuration");
    if (duration == null || duration.floatValue != 0f)
    {
        throw new InvalidOperationException("Ao is already configured or the script has not compiled.");
    }

    backup = System.IO.Path.Combine(root, "Backups", "ao-persistence-"
        + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"), "AoOrb-before-persistence.prefab");
    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(backup));
    System.IO.File.Copy(System.IO.Path.GetFullPath(path), backup, false);
    duration.floatValue = 3f;
    settings.ApplyModifiedPropertiesWithoutUndo();
    PrefabUtility.SaveAsPrefabAsset(contents, path);
}
finally
{
    PrefabUtility.UnloadPrefabContents(contents);
}

return new { prefab = path, backup, persistenceSeconds = 3,
    damageTicks = false, pull = false, remoteFusion = false };
