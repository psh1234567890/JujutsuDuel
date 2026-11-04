// Run as the first eval_file in a fresh GojoSparringPreview Play session.
if (!Application.isPlaying || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != "Assets/Scenes/GojoSparringPreview.unity")
    throw new InvalidOperationException("Enter Play in GojoSparringPreview first.");
string reportPath = System.IO.Path.GetFullPath("Logs/GojoAnimation-playtest.json");
var checks = new System.Collections.Generic.List<object>();
var host = new GameObject("Verification-only Gojo animation observer");
var driver = host.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
UnityEngine.Object.DontDestroyOnLoad(host);
GameObject player = null, opponent = null;
JujutsuDuel.Prototype.PlayerMotor motor = null;
JujutsuDuel.Prototype.PunchAttack punch = null;
JujutsuDuel.Prototype.PlayerInputReader reader = null;
JujutsuDuel.Prototype.GojoMotionPresenter motion = null;
JujutsuDuel.Prototype.Health hp = null, opponentHp = null;
JujutsuDuel.Prototype.CursedEnergy energy = null;
int damageEvents = 0, reloads = 0, errors = 0;
void Check(string name, bool passed, object evidence) { checks.Add(new { name, passed, evidence }); }
object Vec(Vector3 value) { return new { x = value.x, y = value.y, z = value.z }; }
void OnDamage(JujutsuDuel.Prototype.DamageResult result) { damageEvents++; }
void OnLog(string message, string stack, LogType type)
{
    if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
}
void Refresh()
{
    player = GameObject.Find("Player"); opponent = GameObject.Find("PracticeOpponent");
    motor = player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>();
    punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
    reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
    reader.enabled = false;
    opponent.GetComponent<JujutsuDuel.Prototype.PracticeOpponent>().enabled = false;
    hp = player.GetComponent<JujutsuDuel.Prototype.Health>();
    opponentHp = opponent.GetComponent<JujutsuDuel.Prototype.Health>();
    energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
    motion = player.GetComponentInChildren<JujutsuDuel.Prototype.GojoMotionPresenter>();
    opponentHp.Damaged += OnDamage;
}
void Place(GameObject actor, Vector3 position, Vector3 forward)
{
    var controller = actor.GetComponent<CharacterController>();
    controller.enabled = false;
    actor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
    controller.enabled = true;
    Physics.SyncTransforms();
}
void CloseActors()
{
    Place(player, new Vector3(0, 0, -0.6f), Vector3.forward);
    Place(opponent, new Vector3(0, 0, 0.6f), Vector3.back);
}
JujutsuDuel.Prototype.DuelResult Result()
{
    return GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>();
}
UnityEngine.Events.UnityAction<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode> loaded = (scene, mode) =>
{
    if (scene.path != "Assets/Scenes/GojoSparringPreview.unity") return;
    reloads++;
    Refresh();
};
Refresh();
Application.logMessageReceived += OnLog;
UnityEngine.SceneManagement.SceneManager.sceneLoaded += loaded;

System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int firstFrame = Time.frameCount;
    try
    {
        Check("New scene uses the existing restored player energy", energy.MaximumEnergy == 1000, energy.MaximumEnergy);
        Check("Scene alone selects Gojo", new SerializedObject(reader).FindProperty("character").enumValueIndex == 0, "Gojo test scene only");
        Check("Avatar and graph are valid", motion != null && motion.GraphReady && motion.Animator.avatar.isHuman && motion.Animator.avatar.isValid, "Humanoid + manual presentation graph");
        Check("Root motion remains off", !motion.Animator.applyRootMotion, motion.Animator.applyRootMotion);
        Check("No extra model colliders", motion.GetComponentsInChildren<Collider>().Length == 0, motion.GetComponentsInChildren<Collider>().Length);
        Check("Original CharacterController remains", player.GetComponents<CharacterController>().Length == 1, player.GetComponents<CharacterController>().Length);
        Check("Approved preview punch timing is saved", Mathf.Approximately(punch.WindupDuration, 0.18f) && Mathf.Approximately(punch.RecoveryDuration, 0.45f), new { punch.WindupDuration, punch.RecoveryDuration });
        var presentationSettings = new SerializedObject(motion);
        Check("Approved walk reference is saved", Mathf.Approximately(presentationSettings.FindProperty("referenceWalkSpeed").floatValue, 5.5f), presentationSettings.FindProperty("referenceWalkSpeed").floatValue);
        Check("Approved blend time is saved", Mathf.Approximately(presentationSettings.FindProperty("blendSeconds").floatValue, 0.15f), presentationSettings.FindProperty("blendSeconds").floatValue);
        Place(player, new Vector3(0, 0, -4), Vector3.forward);
        Place(opponent, new Vector3(6, 0, 6), Vector3.back);
        yield return null;
        Vector3 rest = player.transform.position;
        yield return new WaitForSeconds(0.8f);
        Check("Idle does not move the actor", Vector3.ProjectOnPlane(player.transform.position - rest, Vector3.up).magnitude < 0.001f, Vec(player.transform.position - rest));
        Check("Idle selected at rest", motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Idle, motion.CurrentMotion.ToString());
        var knee = motion.Animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Vector3 kneeBefore = knee.position - player.transform.position;
        float start = Time.time;
        bool walking = false;
        while (Time.time - start < 0.4f)
        {
            motor.Tick(Vector3.forward, player.transform.position + Vector3.forward * 5, Time.deltaTime);
            yield return null;
            walking |= motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Walk;
        }
        Vector3 travel = player.transform.position - rest;
        float kneeDelta = Vector3.Distance(kneeBefore, knee.position - player.transform.position);
        Check("Motor movement selects Walk", walking && travel.z > 1, new { walking, travel = Vec(travel) });
        Check("Walk changes the actual knee pose", kneeDelta > 0.001f, kneeDelta);
        yield return new WaitForSeconds(0.2f);
        Check("Walk returns to Idle", motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Idle, motion.CurrentMotion.ToString());

        CloseActors();
        yield return new WaitForSeconds(0.15f);
        int energyBefore = energy.CurrentEnergy;
        int enemyBefore = opponentHp.CurrentHealth;
        int eventsBefore = damageEvents;
        bool accepted = punch.TryPunch();
        yield return new WaitForSeconds(punch.WindupDuration + 0.03f);
        Check("Accepted normal punch selects Punch", accepted && motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Punch, new { accepted, action = motion.CurrentMotion.ToString() });
        Check("One source strike, not the whole combo", motion.PunchSourceTime >= 0.86f && motion.PunchSourceTime <= 1.067f, motion.PunchSourceTime);
        Check("Normal punch retains one 20 damage hit", opponentHp.CurrentHealth == enemyBefore - 20 && damageEvents == eventsBefore + 1, new { before = enemyBefore, after = opponentHp.CurrentHealth, events = damageEvents - eventsBefore });
        Check("Normal punch still costs no energy", energy.CurrentEnergy == energyBefore, new { before = energyBefore, after = energy.CurrentEnergy });
        Check("Normal punch has no empowered marker", !motion.EmpoweredFistVisible, motion.EmpoweredFistVisible);
        ScreenCapture.CaptureScreenshot("Logs/GojoAnimation/normal-punch-game.png");
        yield return new WaitForSeconds(punch.RecoveryDuration + 0.15f);
        Check("Punch returns to Idle", !punch.IsAttacking && motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Idle, motion.CurrentMotion.ToString());
        yield return new WaitForSeconds(2.3f);
        Check("Unused combo strikes cause no extra damage", opponentHp.CurrentHealth == enemyBefore - 20 && damageEvents == eventsBefore + 1, new { hp = opponentHp.CurrentHealth, events = damageEvents - eventsBefore });

        energyBefore = energy.CurrentEnergy;
        enemyBefore = opponentHp.CurrentHealth;
        accepted = punch.TryPunch(true);
        yield return new WaitForSeconds(punch.WindupDuration + 0.03f);
        Check("Empowered punch uses the same presentation", accepted && punch.IsEmpowered && motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Punch, new { accepted, punch.IsEmpowered });
        Check("Empowered marker follows the real rigged hand", motion.EmpoweredFistVisible, motion.EmpoweredFistVisible);
        Check("Empowered cost and damage unchanged", energy.CurrentEnergy == energyBefore - 20 && opponentHp.CurrentHealth == enemyBefore - 35, new { energyBefore, afterEnergy = energy.CurrentEnergy, enemyBefore, afterHp = opponentHp.CurrentHealth });
        ScreenCapture.CaptureScreenshot("Logs/GojoAnimation/empowered-punch-game.png");
        yield return new WaitForSeconds(punch.RecoveryDuration + 0.15f);
        Check("Empowered marker clears after recovery", !motion.EmpoweredFistVisible, motion.EmpoweredFistVisible);

        Place(opponent, new Vector3(6, 0, 6), Vector3.back);
        energyBefore = energy.CurrentEnergy;
        Vector3 dashBefore = player.transform.position;
        accepted = motor.TryDash(Vector3.right);
        start = Time.time;
        while (Time.time - start < 0.22f)
        {
            motor.Tick(Vector3.zero, player.transform.position + Vector3.forward * 5, Time.deltaTime);
            yield return null;
        }
        Check("Animation does not replace the original dash", accepted && (player.transform.position - dashBefore).x > 2.8f && energy.CurrentEnergy == energyBefore - 10, new { accepted, displacement = Vec(player.transform.position - dashBefore), energyBefore, afterEnergy = energy.CurrentEnergy });
        var ao = new SerializedObject(reader).FindProperty("aoSpell").objectReferenceValue as JujutsuDuel.Prototype.HeldSpell;
        accepted = ao.TryToggle(player.transform.position + Vector3.forward * 10);
        bool punchWhileHolding = punch.TryPunch();
        yield return null;
        Check("Held Ao still blocks punch start", accepted && !punchWhileHolding && motion.CurrentMotion != JujutsuDuel.Prototype.GojoMotion.Punch, new { accepted, punchWhileHolding });
        ao.TryToggle(player.transform.position + Vector3.forward * 15);
        yield return new WaitForSeconds(0.2f);
        motion.enabled = false;
        Check("Disabling presentation releases its graph", !motion.GraphReady, motion.GraphReady);
        motion.enabled = true;
        yield return null;
        Check("Re-enabling rebuilds its graph", motion.GraphReady, motion.GraphReady);
        ScreenCapture.CaptureScreenshot("Logs/GojoAnimation/sparring-game.png");
        yield return new WaitForSeconds(0.15f);

        hp.ApplyDamage(9999);
        yield return null;
        yield return null;
        Vector3 handAtStop = motion.Animator.GetBoneTransform(HumanBodyBones.RightHand).position;
        yield return new WaitForSeconds(0.3f);
        Check("Defeat freezes presentation", motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Stopped && Vector3.Distance(handAtStop, motion.Animator.GetBoneTransform(HumanBodyBones.RightHand).position) < 0.0001f, motion.CurrentMotion.ToString());
        Check("Defeat clears the empowered marker", !motion.EmpoweredFistVisible, motion.EmpoweredFistVisible);
        Check("Existing defeat result remains", Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Defeat, Result().Outcome.ToString());
        accepted = Result().TryRestart();
        float deadline = Time.realtimeSinceStartup + 8;
        while (reloads < 1 && Time.realtimeSinceStartup < deadline) yield return null;
        yield return null;
        Check("Test scene supports existing restart", accepted && reloads == 1 && hp.CurrentHealth == 100 && energy.CurrentEnergy == 1000, new { accepted, reloads, hp.CurrentHealth, energy.CurrentEnergy });
        Check("Reload creates exactly one valid presenter", UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.GojoMotionPresenter>(FindObjectsSortMode.None).Length == 1 && motion.GraphReady, "one presenter after scene reload");
        opponentHp.ApplyDamage(9999);
        yield return null;
        yield return null;
        Check("Winning also stops the living Gojo pose", !hp.IsDefeated && motion.CurrentMotion == JujutsuDuel.Prototype.GojoMotion.Stopped && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory, new { hp.IsDefeated, state = motion.CurrentMotion.ToString(), outcome = Result().Outcome.ToString() });
        Check("Play loop advanced", Time.frameCount > firstFrame + 10, Time.frameCount - firstFrame);
        Check("No new runtime errors", errors == 0, errors);
        completed = true;
    }
    finally
    {
        Application.logMessageReceived -= OnLog;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= loaded;
        if (opponentHp != null) opponentHp.Damaged -= OnDamage;
        var report = new { completed, checks, errors, frameCount = Time.frameCount, note = "Automated real Play-mode component checks, not a human play-feel review or a frame-rate benchmark" };
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented));
        UnityEngine.Object.Destroy(host);
    }
}
driver.StartCoroutine(Verify());
return new { started = true, reportPath };
