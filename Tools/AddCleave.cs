// Pipeline eval_file body. Wire melee Cleave without changing the default Gojo loadout.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty || scene.path != "Assets/Scenes/Prototype.unity")
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
var player = GameObject.Find("Player");
if (player == null || player.GetComponent<JujutsuDuel.Prototype.CleaveAttack>() != null
    || player.GetComponent<JujutsuDuel.Prototype.DismantleAttack>() == null)
    throw new InvalidOperationException("Cleave is already configured or Dismantle setup is missing.");
string backup = System.IO.Path.GetFullPath("Backups/cleave-setup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid project path.");
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path), System.IO.Path.Combine(backup, "Prototype-before-cleave.unity"));
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
Undo.IncrementCurrentGroup();
int group = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add Sukuna Cleave");
var cleave = Undo.AddComponent<JujutsuDuel.Prototype.CleaveAttack>(player);
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
Reference(cleave, "energy", player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>());
Reference(cleave, "punchAttack", punch);
Reference(punch, "cleaveAttack", cleave);
Reference(player.GetComponent<JujutsuDuel.Prototype.DismantleAttack>(), "cleaveAttack", cleave);
Reference(player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>(), "cleaveAttack", cleave);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save scene.");
Undo.CollapseUndoOperations(group);
return new { backup, scene = scene.path, defaultLoadout = "Gojo preserved", sukunaInput = "E",
    temporary = new { damage = 55, cost = 25, windup = 0.18f, recovery = 0.45f, cooldown = 1f, reach = 1.8f } };
