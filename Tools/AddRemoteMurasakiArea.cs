// Pipeline eval_file body. Create an isolated area-attack prefab; do not wire field fusion yet.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
const string path = "Assets/Prefabs/Prototype/RemoteMurasaki.prefab";
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity" || System.IO.File.Exists(path))
{
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode; prefab must be new.");
}
if (System.IO.Path.GetFullPath(path).IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid output location.");
}
var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/Murasaki.mat");
if (material == null)
{
    throw new InvalidOperationException("Existing Murasaki material is missing.");
}
var root = new GameObject("Remote Murasaki");
try
{
    var effect = root.AddComponent<JujutsuDuel.Prototype.RemoteMurasaki>();
    var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
    core.name = "Core";
    core.transform.SetParent(root.transform, false);
    core.transform.localScale = Vector3.one * 0.5f;
    UnityEngine.Object.DestroyImmediate(core.GetComponent<Collider>());
    core.GetComponent<Renderer>().sharedMaterial = material;
    var ringObject = new GameObject("Warning Range");
    ringObject.transform.SetParent(root.transform, false);
    var ring = ringObject.AddComponent<LineRenderer>();
    ring.useWorldSpace = false;
    ring.loop = true;
    ring.widthMultiplier = 0.05f;
    ring.sharedMaterial = material;
    ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    ring.receiveShadows = false;
    var settings = new SerializedObject(effect);
    settings.FindProperty("rangeLine").objectReferenceValue = ring;
    settings.FindProperty("coreRenderer").objectReferenceValue = core.GetComponent<Renderer>();
    settings.ApplyModifiedPropertiesWithoutUndo();
    if (PrefabUtility.SaveAsPrefabAsset(root, path) == null)
    {
        throw new InvalidOperationException("Could not save the area-attack prefab.");
    }
}
finally
{
    UnityEngine.Object.DestroyImmediate(root);
}
return new { prefab = path, damage = 80, radius = 3, warningSeconds = 0.35f,
    wiredToFusion = false, sceneUnchanged = !scene.isDirty };
