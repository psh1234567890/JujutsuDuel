// Pipeline eval_file body. Add same-owner field fusion without changing the scene or hand fusion.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
}
const string aoPath = "Assets/Prefabs/Prototype/AoOrb.prefab";
const string akaPath = "Assets/Prefabs/Prototype/AkaOrb.prefab";
var area = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/RemoteMurasaki.prefab")
    .GetComponent<JujutsuDuel.Prototype.RemoteMurasaki>();
var aoSettings = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(aoPath)
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>());
var akaSettings = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(akaPath)
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>());
if (area == null || aoSettings.FindProperty("fusionContactRadius").floatValue != 0f
    || akaSettings.FindProperty("remoteFusionPrefab").objectReferenceValue != null)
{
    throw new InvalidOperationException("Fusion is already configured or the area prefab is missing.");
}
string backup = System.IO.Path.GetFullPath("Backups/remote-fusion-setup-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}
System.IO.Directory.CreateDirectory(backup);
foreach (string path in new[] { aoPath, akaPath })
{
    System.IO.File.Copy(System.IO.Path.GetFullPath(path), System.IO.Path.Combine(backup,
        System.IO.Path.GetFileName(path)));
    var contents = PrefabUtility.LoadPrefabContents(path);
    try
    {
        var settings = new SerializedObject(contents.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
        if (path == aoPath)
        {
            settings.FindProperty("fusionContactRadius").floatValue = 0.6f;
            var ringObject = new GameObject("Fusion Contact Range");
            ringObject.transform.SetParent(contents.transform, false);
            var ring = ringObject.AddComponent<LineRenderer>();
            ring.useWorldSpace = true;
            ring.loop = true;
            ring.widthMultiplier = 0.025f;
            ring.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/Ao.mat");
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.enabled = false;
            settings.FindProperty("fusionRange").objectReferenceValue = ring;
        }
        else
        {
            settings.FindProperty("remoteFusionPrefab").objectReferenceValue = area;
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(contents, path);
    }
    finally
    {
        PrefabUtility.UnloadPrefabContents(contents);
    }
}
return new { backup, contactRadius = 0.6f, sameOwnerOnly = true, persistentOnly = true,
    handFusionUnchanged = true, sceneUnchanged = !scene.isDirty };
