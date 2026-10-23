// Pipeline eval_file body. Wire the existing motor to the existing resource pool.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
var player = GameObject.Find("Player");
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity" || player == null)
{
    throw new InvalidOperationException("Open the saved Prototype scene in Edit mode first.");
}

var motor = player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var settings = new SerializedObject(motor);
if (energy == null || settings.FindProperty("energy").objectReferenceValue != null)
{
    throw new InvalidOperationException("Dash is already wired or the energy component is missing.");
}

string backup = System.IO.Path.GetFullPath("Backups/dash-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "/Prototype-before-dash.unity");
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid backup location.");
}
System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(backup));
System.IO.File.Copy(scene.path, backup, false);
Undo.RecordObject(motor, "Connect dash resource");
settings.FindProperty("energy").objectReferenceValue = energy;
settings.ApplyModifiedProperties();
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
return new { scene = scene.path, backup, distance = 3, duration = 0.18,
    cooldown = 0.8, cost = 10, input = "Space: dash in movement direction, or facing when idle" };
