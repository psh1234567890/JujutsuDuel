// Pipeline eval_file body. Preserve the user's saved character and energy settings.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty || scene.path != "Assets/Scenes/Prototype.unity")
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
var player = GameObject.Find("Player");
if (player == null || player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>() != null
    || player.transform.Find("Infinity Indicator") != null)
    throw new InvalidOperationException("Infinity is already configured or Player is missing.");
string backup = System.IO.Path.GetFullPath("Backups/infinity-setup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid project path.");
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path), System.IO.Path.Combine(backup, "Prototype-before-infinity.unity"));
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
int selectedCharacter = new SerializedObject(reader).FindProperty("character").enumValueIndex;
Undo.IncrementCurrentGroup();
int group = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add temporary Infinity defense");
var defense = Undo.AddComponent<JujutsuDuel.Prototype.InfinityDefense>(player);
var visual = new GameObject("Infinity Indicator");
Undo.RegisterCreatedObjectUndo(visual, "Add Infinity indicator");
visual.transform.SetParent(player.transform, false);
visual.transform.localPosition = Vector3.up * 1.1f;
var line = visual.AddComponent<LineRenderer>();
line.useWorldSpace = false;
line.loop = true;
line.positionCount = 64;
line.startWidth = line.endWidth = 0.035f;
line.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/Ao.mat");
if (line.sharedMaterial == null) throw new InvalidOperationException("Existing Ao material is missing.");
line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
line.receiveShadows = false;
for (int i = 0; i < 64; i++)
{
    float angle = i * Mathf.PI * 2f / 64f;
    line.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.75f);
}
line.enabled = false;
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
Reference(defense, "energy", player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>());
Reference(defense, "indicator", line);
Reference(reader, "infinityDefense", defense);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save scene.");
Undo.CollapseUndoOperations(group);
return new { backup, scene = scene.path, selectedCharacter, temporaryKey = "Gojo C", cost = 10, duration = 2f, cooldown = 5f };
