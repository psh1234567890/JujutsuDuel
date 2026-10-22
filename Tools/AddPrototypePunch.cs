// Pipeline eval_file body. Run in Edit mode after the runtime scripts compile.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

if (Application.isPlaying || EditorApplication.isCompiling
    || scene.path != "Assets/Scenes/Prototype.unity" || scene.isDirty)
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

var player = GameObject.Find("Player");
var dummy = GameObject.Find("TargetDummy");
var visual = dummy.transform.Find("Visual");

if (player.GetComponent<JujutsuDuel.Prototype.PunchAttack>() != null
    || dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>() != null)
{
    throw new InvalidOperationException("Punch setup already exists; refusing to replace it.");
}

void Reference(Component component, string field, UnityEngine.Object value)
{
    SerializedObject settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedProperties();
}

Transform Fist(string name, float x)
{
    GameObject item = GameObject.CreatePrimitive(PrimitiveType.Sphere);
    Undo.RegisterCreatedObjectUndo(item, "Add prototype punch");
    item.name = name;
    item.transform.SetParent(player.transform, false);
    item.transform.localPosition = new Vector3(x, 1.1f, 0.25f);
    item.transform.localScale = Vector3.one * 0.30f;
    item.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
        "Assets/Materials/Prototype/Facing.mat");
    Undo.DestroyObjectImmediate(item.GetComponent<Collider>());
    return item.transform;
}

Undo.IncrementCurrentGroup();
int undoGroup = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add prototype punch");
var punch = Undo.AddComponent<JujutsuDuel.Prototype.PunchAttack>(player);
Fist("Left Fist", -0.5f);
Reference(punch, "fist", Fist("Right Fist", 0.5f));
Reference(player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>(), "punchAttack", punch);

// Keep collision fixed on the dummy root while only the mesh recoils.
var oldCollider = visual.GetComponent<CapsuleCollider>();
var fixedCollider = Undo.AddComponent<CapsuleCollider>(dummy);
fixedCollider.center = Vector3.up;
fixedCollider.height = 2f;
fixedCollider.radius = 0.45f;
Undo.DestroyObjectImmediate(oldCollider);
var reaction = Undo.AddComponent<JujutsuDuel.Prototype.DummyHitReaction>(dummy);
Reference(reaction, "visual", visual);
Reference(reaction, "bodyRenderer", visual.GetComponent<Renderer>());

EditorUtility.SetDirty(punch);
EditorUtility.SetDirty(fixedCollider);
EditorUtility.SetDirty(reaction);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
Undo.CollapseUndoOperations(undoGroup);
return new { scene = scene.path, input = "Left mouse button", windup = 0.12f, recovery = 0.30f };
