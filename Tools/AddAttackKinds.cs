// Pipeline eval_file body. Label existing spell prefabs without changing combat values or the scene.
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

var kinds = new[] { JujutsuDuel.Prototype.AttackKind.Ao, JujutsuDuel.Prototype.AttackKind.Aka,
    JujutsuDuel.Prototype.AttackKind.Murasaki };
foreach (var kind in kinds)
{
    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/" + kind + "Orb.prefab");
    var setting = new SerializedObject(prefab.GetComponent<JujutsuDuel.Prototype.SpellOrb>())
        .FindProperty("attackKind");
    if (setting == null || setting.intValue != (int)JujutsuDuel.Prototype.AttackKind.Unknown)
    {
        throw new InvalidOperationException("A spell kind is already configured or not compiled; inspect first.");
    }
}

string backup = System.IO.Path.Combine(root, "Backups", "attack-kinds-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
System.IO.Directory.CreateDirectory(backup);
foreach (var kind in kinds)
{
    string path = "Assets/Prefabs/Prototype/" + kind + "Orb.prefab";
    System.IO.File.Copy(System.IO.Path.GetFullPath(path), System.IO.Path.Combine(backup, kind + "Orb.prefab"), false);
    var contents = PrefabUtility.LoadPrefabContents(path);
    try
    {
        var settings = new SerializedObject(contents.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
        settings.FindProperty("attackKind").intValue = (int)kind;
        settings.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(contents, path);
    }
    finally
    {
        PrefabUtility.UnloadPrefabContents(contents);
    }
}

return new { scene = scene.path, backup, spellKinds = new[] { "Ao", "Aka", "Murasaki" } };
