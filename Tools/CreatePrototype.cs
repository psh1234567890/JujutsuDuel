// Run through Unity Pipeline's eval_file command, outside the compiled Assets tree.
const string scenePath = "Assets/Scenes/Prototype.unity";
const string materialFolder = "Assets/Materials/Prototype";

if (EditorApplication.isPlaying || EditorApplication.isCompiling)
{
    throw new InvalidOperationException("Leave Play mode and finish compilation first.");
}

if (System.IO.File.Exists(scenePath))
{
    throw new InvalidOperationException("Prototype already exists; refusing to replace it.");
}

if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
{
    throw new InvalidOperationException("Save the current scene before creating Prototype.");
}

if (!AssetDatabase.IsValidFolder("Assets/Materials"))
{
    AssetDatabase.CreateFolder("Assets", "Materials");
}

if (!AssetDatabase.IsValidFolder(materialFolder))
{
    AssetDatabase.CreateFolder("Assets/Materials", "Prototype");
}

Material MakeMaterial(string name, Color color, bool unlit = false)
{
    string path = materialFolder + "/" + name + ".mat";

    if (System.IO.File.Exists(path))
    {
        throw new InvalidOperationException("Material already exists: " + path);
    }

    Shader shader = Shader.Find(unlit
        ? "Universal Render Pipeline/Unlit"
        : "Universal Render Pipeline/Lit");

    if (shader == null)
    {
        throw new InvalidOperationException("Required URP shader was not found.");
    }

    Material material = new Material(shader);
    material.name = name;
    material.SetColor("_BaseColor", color);

    if (material.HasProperty("_Smoothness"))
    {
        material.SetFloat("_Smoothness", 0.25f);
    }

    AssetDatabase.CreateAsset(material, path);
    return material;
}

GameObject Primitive(PrimitiveType type, string name, Transform parent,
    Vector3 position, Vector3 scale, Material material, bool collider = true)
{
    GameObject item = GameObject.CreatePrimitive(type);
    item.name = name;
    item.transform.SetParent(parent, false);
    item.transform.localPosition = position;
    item.transform.localScale = scale;
    item.GetComponent<Renderer>().sharedMaterial = material;

    if (!collider)
    {
        UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
        item.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    return item;
}

void Reference(Component component, string field, UnityEngine.Object value)
{
    SerializedObject serialized = new SerializedObject(component);
    serialized.FindProperty(field).objectReferenceValue = value;
    serialized.ApplyModifiedPropertiesWithoutUndo();
}

if (!AssetDatabase.CopyAsset("Assets/Scenes/SampleScene.unity", scenePath))
{
    throw new InvalidOperationException("Could not copy the template scene.");
}

var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
    scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
Material floorMaterial = MakeMaterial("Floor", new Color(0.075f, 0.10f, 0.15f));
Material wallMaterial = MakeMaterial("Walls", new Color(0.16f, 0.22f, 0.31f));
Material gridMaterial = MakeMaterial("Grid", new Color(0.13f, 0.20f, 0.27f), true);
Material playerMaterial = MakeMaterial("Player", new Color(0.10f, 0.75f, 0.92f));
Material dummyMaterial = MakeMaterial("Dummy", new Color(0.94f, 0.26f, 0.29f));
Material whiteMaterial = MakeMaterial("Facing", new Color(0.86f, 0.98f, 1f), true);
Material aimMaterial = MakeMaterial("Aim", new Color(0.9f, 0.98f, 0.40f), true);

GameObject environment = new GameObject("Environment");
Primitive(PrimitiveType.Cube, "Floor", environment.transform,
    new Vector3(0f, -0.2f, 0f), new Vector3(26f, 0.4f, 26f), floorMaterial);
Primitive(PrimitiveType.Cube, "North Wall", environment.transform,
    new Vector3(0f, 0.6f, 13f), new Vector3(26.6f, 1.2f, 0.6f), wallMaterial);
Primitive(PrimitiveType.Cube, "South Wall", environment.transform,
    new Vector3(0f, 0.6f, -13f), new Vector3(26.6f, 1.2f, 0.6f), wallMaterial);
Primitive(PrimitiveType.Cube, "East Wall", environment.transform,
    new Vector3(13f, 0.6f, 0f), new Vector3(0.6f, 1.2f, 26.6f), wallMaterial);
Primitive(PrimitiveType.Cube, "West Wall", environment.transform,
    new Vector3(-13f, 0.6f, 0f), new Vector3(0.6f, 1.2f, 26.6f), wallMaterial);

GameObject grid = new GameObject("Grid");
grid.transform.SetParent(environment.transform, false);

for (int coordinate = -12; coordinate <= 12; coordinate += 2)
{
    Primitive(PrimitiveType.Cube, "Grid X " + coordinate, grid.transform,
        new Vector3(0f, 0.004f, coordinate), new Vector3(25.4f, 0.006f, 0.025f),
        gridMaterial, false);
    Primitive(PrimitiveType.Cube, "Grid Z " + coordinate, grid.transform,
        new Vector3(coordinate, 0.004f, 0f), new Vector3(0.025f, 0.006f, 25.4f),
        gridMaterial, false);
}

GameObject player = new GameObject("Player");
player.transform.position = new Vector3(0f, 0f, -4f);
CharacterController controller = player.AddComponent<CharacterController>();
controller.height = 2f;
controller.radius = 0.45f;
controller.center = Vector3.up;
controller.skinWidth = 0.04f;
controller.stepOffset = 0.25f;
controller.minMoveDistance = 0f;
player.AddComponent<JujutsuDuel.Prototype.PlayerMotor>();
var input = player.AddComponent<JujutsuDuel.Prototype.PlayerInputReader>();
Primitive(PrimitiveType.Capsule, "Visual", player.transform,
    Vector3.up, new Vector3(0.9f, 1f, 0.9f), playerMaterial, false);
Primitive(PrimitiveType.Cube, "Facing Marker", player.transform,
    new Vector3(0f, 0.12f, 0.7f), new Vector3(0.16f, 0.12f, 0.75f), whiteMaterial, false);

GameObject dummy = new GameObject("TargetDummy");
dummy.transform.position = new Vector3(0f, 0f, 4f);
Primitive(PrimitiveType.Capsule, "Visual", dummy.transform,
    Vector3.up, new Vector3(0.9f, 1f, 0.9f), dummyMaterial);
Primitive(PrimitiveType.Cube, "Facing Marker", dummy.transform,
    new Vector3(0f, 0.12f, -0.7f), new Vector3(0.16f, 0.12f, 0.75f), whiteMaterial, false);

GameObject aim = Primitive(PrimitiveType.Cylinder, "AimMarker", null,
    new Vector3(0f, 0.025f, 4f), new Vector3(0.30f, 0.01f, 0.30f), aimMaterial, false);

Camera camera = Camera.main;
camera.fieldOfView = 52f;
camera.nearClipPlane = 0.1f;
camera.farClipPlane = 150f;
camera.clearFlags = CameraClearFlags.SolidColor;
camera.backgroundColor = new Color(0.025f, 0.035f, 0.065f);
camera.transform.position = player.transform.position + new Vector3(0f, 11f, -10f);
camera.transform.LookAt(player.transform.position + Vector3.up * 0.9f);
var follow = camera.gameObject.AddComponent<JujutsuDuel.Prototype.PrototypeCamera>();
Reference(follow, "target", player.transform);
Reference(input, "viewCamera", camera);
Reference(input, "aimMarker", aim.transform);

Light light = GameObject.Find("Directional Light").GetComponent<Light>();
light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
light.intensity = 1.6f;
light.shadows = LightShadows.Soft;
RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
RenderSettings.ambientLight = new Color(0.45f, 0.50f, 0.60f);
Selection.activeGameObject = player;
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
AssetDatabase.SaveAssets();

return new
{
    scene = scene.path,
    player = player.name,
    dummy = dummy.name,
    scripts = new[] { "PlayerInputReader", "PlayerMotor", "PrototypeCamera" },
    camera = "Temporary elevated follow camera",
    controls = "WASD + mouse ground aim"
};
