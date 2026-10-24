// Pipeline eval_file body. Preserve user character selection and all existing resources.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty || scene.path != "Assets/Scenes/Prototype.unity")
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
var player = GameObject.Find("Player");
if (player == null || player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>() != null
    || player.transform.Find("Amplification Indicator") != null)
    throw new InvalidOperationException("Amplification is already configured or Player is missing.");
var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/Aka.mat");
if (material == null) throw new InvalidOperationException("Existing Aka material is missing.");
string backup = System.IO.Path.GetFullPath("Backups/amplification-setup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid project path.");
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path), System.IO.Path.Combine(backup, "Prototype-before-amplification.unity"));
Undo.IncrementCurrentGroup();
int group = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add Domain Amplification");
var amplification = Undo.AddComponent<JujutsuDuel.Prototype.DomainAmplification>(player);
var visual = new GameObject("Amplification Indicator");
Undo.RegisterCreatedObjectUndo(visual, "Add amplification indicator");
visual.transform.SetParent(player.transform, false);
visual.transform.localPosition = Vector3.up * 1.1f;
var line = visual.AddComponent<LineRenderer>();
line.useWorldSpace = false;
line.loop = true;
line.positionCount = 64;
line.startWidth = line.endWidth = 0.035f;
line.sharedMaterial = material;
line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
line.receiveShadows = false;
for (int i = 0; i < 64; i++)
{
    float angle = i * Mathf.PI * 2f / 64f;
    line.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.65f);
}
line.enabled = false;
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
Reference(amplification, "energy", player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>());
Reference(amplification, "indicator", line);
Reference(player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>(), "domainAmplification", amplification);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save scene.");
Undo.CollapseUndoOperations(group);
return new { backup, scene = scene.path, key = "Sukuna C toggle", costPerTick = 2, tickInterval = 0.2f, range = 1.8f };
