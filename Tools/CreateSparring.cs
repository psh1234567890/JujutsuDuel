// Pipeline eval_file body. New scene only; preserve the user's saved Prototype and source defaults.
const string path = "Assets/Scenes/Sparring.unity";
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty || scene.path != "Assets/Scenes/Prototype.unity"
    || AssetDatabase.LoadMainAssetAtPath(path) != null || System.IO.File.Exists(path))
    throw new InvalidOperationException("Use the saved Prototype scene and a new Sparring path.");
string backup = System.IO.Path.GetFullPath("Backups/sparring-setup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid project path.");
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path), System.IO.Path.Combine(backup, "Prototype-before-sparring.unity"));
System.IO.File.Copy(System.IO.Path.GetFullPath("ProjectSettings/EditorBuildSettings.asset"), System.IO.Path.Combine(backup, "EditorBuildSettings-before-sparring.asset"));
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path, true)) throw new InvalidOperationException("Could not copy scene.");
scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
var player = GameObject.Find("Player");
var dummy = GameObject.Find("TargetDummy");
if (player == null || dummy == null) throw new InvalidOperationException("Expected Prototype actors.");
var opponent = UnityEngine.Object.Instantiate(player);
opponent.name = "PracticeOpponent";
opponent.transform.SetPositionAndRotation(dummy.transform.position, Quaternion.LookRotation(Vector3.back));
var input = opponent.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
input.enabled = false;
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
Reference(input, "viewCamera", null);
Reference(input, "aimMarker", null);
var body = opponent.transform.Find("Visual").GetComponent<Renderer>();
body.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/Dummy.mat");
if (body.sharedMaterial == null) throw new InvalidOperationException("Existing opponent material is missing.");
var ai = opponent.AddComponent<JujutsuDuel.Prototype.PracticeOpponent>();
Reference(ai, "target", player.transform);
Reference(ai, "motor", opponent.GetComponent<JujutsuDuel.Prototype.PlayerMotor>());
Reference(ai, "punch", opponent.GetComponent<JujutsuDuel.Prototype.PunchAttack>());
var motor = new SerializedObject(opponent.GetComponent<JujutsuDuel.Prototype.PlayerMotor>());
motor.FindProperty("moveSpeed").floatValue = 3f;
motor.ApplyModifiedPropertiesWithoutUndo();
var oldHealth = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var newHealth = opponent.GetComponent<JujutsuDuel.Prototype.Health>();
int bars = 0;
foreach (var bar in UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.DummyHealthBar>())
{
    var settings = new SerializedObject(bar);
    if (settings.FindProperty("targetHealth").objectReferenceValue != oldHealth) continue;
    settings.FindProperty("targetHealth").objectReferenceValue = newHealth;
    settings.FindProperty("aliveLabel").stringValue = "OPPONENT";
    settings.ApplyModifiedPropertiesWithoutUndo();
    bars++;
}
if (bars != 1) throw new InvalidOperationException("Expected one opponent HP bar.");
var result = GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>();
Reference(result, "opponentHealth", newHealth);
var resultSettings = new SerializedObject(result);
resultSettings.FindProperty("opponentName").stringValue = "OPPONENT";
resultSettings.ApplyModifiedPropertiesWithoutUndo();
UnityEngine.Object.DestroyImmediate(dummy);
var buildScenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
if (!buildScenes.Exists(item => item.path == path)) buildScenes.Add(new EditorBuildSettingsScene(path, true));
EditorBuildSettings.scenes = buildScenes.ToArray();
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save Sparring.");
AssetDatabase.SaveAssets();
return new { backup, scene = scene.path, roots = scene.rootCount, opponent = opponent.name,
    temporary = new { speed = 3f, stopDistance = 1.35f, attackDistance = 1.6f, interval = 0.85f, openingDelay = 1f } };
