// Pipeline eval_file body. Add per-actor KO cleanup without a global match/result rule.
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
if (Application.isPlaying || EditorApplication.isCompiling || scene.isDirty
    || scene.path != "Assets/Scenes/Prototype.unity")
{
    throw new InvalidOperationException("Use the saved Prototype scene in Edit mode.");
}
var player = GameObject.Find("Player");
var dummy = GameObject.Find("TargetDummy");
foreach (var actor in new[] { player, dummy })
{
    if (actor == null || actor.GetComponent<JujutsuDuel.Prototype.Health>() == null
        || actor.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>() != null)
    {
        throw new InvalidOperationException("Required actor changed or KO handling is already configured.");
    }
}
string backup = System.IO.Path.GetFullPath("Backups/defeat-stop-setup-"
    + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
if (backup.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid project location.");
}
System.IO.Directory.CreateDirectory(backup);
System.IO.File.Copy(System.IO.Path.GetFullPath(scene.path),
    System.IO.Path.Combine(backup, "Prototype-before-defeat-stop.unity"));
Undo.IncrementCurrentGroup();
int group = Undo.GetCurrentGroup();
Undo.SetCurrentGroupName("Add per-actor KO handling");
Undo.AddComponent<JujutsuDuel.Prototype.CombatantDefeat>(player);
Undo.AddComponent<JujutsuDuel.Prototype.CombatantDefeat>(dummy);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
{
    throw new InvalidOperationException("Could not save the scene.");
}
Undo.CollapseUndoOperations(group);
return new { backup, scene = scene.path, actors = 2, matchResult = false, runtimeRestart = false };
