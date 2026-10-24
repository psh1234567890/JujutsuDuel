// Fresh Play first eval_file in Sparring. Real AI updates, physics and player input across actual scene reloads.
if (!Application.isPlaying || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != "Assets/Scenes/Sparring.unity")
    throw new InvalidOperationException("Enter Play in the saved Sparring scene.");
string reportPath = System.IO.Path.GetFullPath("Logs/PracticeOpponent-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid output path.");
var checks = new System.Collections.Generic.List<object>();
var hits = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var host = new GameObject("Verification-only sparring observer");
var driver = host.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
UnityEngine.Object.DontDestroyOnLoad(host);
int reloads = 0;
bool aiEnabledOnLoad = false;
GameObject player = null, opponent = null;
JujutsuDuel.Prototype.PracticeOpponent ai = null;
JujutsuDuel.Prototype.PlayerInputReader reader = null;
JujutsuDuel.Prototype.Health playerHealth = null, opponentHealth = null;
int savedCharacter = new SerializedObject(GameObject.Find("Player").GetComponent<JujutsuDuel.Prototype.PlayerInputReader>())
    .FindProperty("character").enumValueIndex;
// The user can change serialized capacity without changing combat costs.
int savedPlayerEnergy = GameObject.Find("Player").GetComponent<JujutsuDuel.Prototype.CursedEnergy>().MaximumEnergy;
int savedOpponentEnergy = GameObject.Find("PracticeOpponent").GetComponent<JujutsuDuel.Prototype.CursedEnergy>().MaximumEnergy;
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
void Check(string name, bool passed, object evidence) { checks.Add(new { name, passed, evidence }); }
void Record(JujutsuDuel.Prototype.DamageResult result) { hits.Add(result); }
JujutsuDuel.Prototype.DuelResult Result() { return GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>(); }
void Refresh()
{
    player = GameObject.Find("Player"); opponent = GameObject.Find("PracticeOpponent");
    ai = opponent.GetComponent<JujutsuDuel.Prototype.PracticeOpponent>();
    reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
    playerHealth = player.GetComponent<JujutsuDuel.Prototype.Health>();
    opponentHealth = opponent.GetComponent<JujutsuDuel.Prototype.Health>();
}
UnityEngine.Events.UnityAction<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode> loaded = (scene, mode) =>
{
    if (scene.path != "Assets/Scenes/Sparring.unity") return;
    reloads++;
    Refresh();
    aiEnabledOnLoad = ai.enabled;
    ai.enabled = false;
    reader.enabled = false;
};
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
void Place(GameObject actor, Vector3 position, Vector3 facing)
{
    var controller = actor.GetComponent<CharacterController>();
    controller.enabled = false;
    actor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
    controller.enabled = true;
    Physics.SyncTransforms();
}
void Close()
{
    Place(player, new Vector3(0f, 0f, -0.675f), Vector3.forward);
    Place(opponent, new Vector3(0f, 0f, 0.675f), Vector3.back);
}
void AllowNextAttack()
{
    typeof(JujutsuDuel.Prototype.PracticeOpponent).GetField("nextPunchAt", flags).SetValue(ai, 0f);
}
System.Collections.IEnumerator WaitOutcome(JujutsuDuel.Prototype.DuelOutcome expected)
{
    float deadline = Time.realtimeSinceStartup + 2f;
    while (Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && Time.realtimeSinceStartup < deadline) yield return null;
    if (Result().Outcome != expected) throw new InvalidOperationException("Unexpected sparring outcome.");
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    float began = Time.realtimeSinceStartup;
    GameObject wall = null;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent(); mouse.MakeCurrent();
    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }
    void Mouse(bool down)
    {
        Vector3 point = Camera.main.WorldToScreenPoint(opponent.transform.position);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(point.x, point.y) }
                .WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down));
    }
    System.Collections.IEnumerator Restart(int expected)
    {
        var oldPlayer = player; var oldOpponent = opponent; var oldResult = Result();
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.R);
        float deadline = Time.realtimeSinceStartup + 10f;
        while ((reloads < expected || oldResult != null) && Time.realtimeSinceStartup < deadline) yield return null;
        if (reloads != expected || oldResult != null) throw new InvalidOperationException("Sparring R did not load exactly once.");
        Keys(); yield return null;
        Check("restart_" + expected + "_creates_fresh_actors_and_ai", oldPlayer == null && oldOpponent == null && aiEnabledOnLoad
            && playerHealth.CurrentHealth == 100 && opponentHealth.CurrentHealth == 100
            && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting
            && !player.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
            && !opponent.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped,
            "Actual Sparring scene reload; verifier pauses new AI only after observing its enabled state.");
    }
    UnityEngine.SceneManagement.SceneManager.sceneLoaded += loaded;
    try
    {
        Refresh(); ai.enabled = false; reader.enabled = false;
        Check("real_scene_has_one_ai_and_no_dummy_input", UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.PracticeOpponent>().Length == 1
            && !opponent.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled
            && opponent.GetComponent<CharacterController>() != null && opponent.GetComponent<Rigidbody>() == null
            && GameObject.Find("TargetDummy") == null,
            "Independent actor uses production motor, punch, health and collision.");
        var aiSettings = new SerializedObject(ai);
        Check("ai_and_hud_result_references_are_wired", aiSettings.FindProperty("target").objectReferenceValue == player.transform
            && aiSettings.FindProperty("motor").objectReferenceValue == opponent.GetComponent<JujutsuDuel.Prototype.PlayerMotor>()
            && aiSettings.FindProperty("punch").objectReferenceValue == opponent.GetComponent<JujutsuDuel.Prototype.PunchAttack>()
            && new SerializedObject(Result()).FindProperty("opponentHealth").objectReferenceValue == opponentHealth,
            "Saved scene connections are real, not verifier-created AI.");
        // Start from a controlled fresh reload even if live AI acted before the first eval arrived.
        if (Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting)
        {
            playerHealth.ApplyDamage(999); opponentHealth.ApplyDamage(999);
            yield return WaitOutcome(JujutsuDuel.Prototype.DuelOutcome.Draw);
        }
        yield return Restart(1);
        Check("saved_character_and_resources_survive_sparring_restart", new SerializedObject(reader).FindProperty("character").enumValueIndex == savedCharacter
            && player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedPlayerEnergy
            && opponent.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedOpponentEnergy,
            new { savedCharacter, savedPlayerEnergy, savedOpponentEnergy });
        playerHealth.Damaged += Record;
        Vector3 spawn = opponent.transform.position;
        ai.enabled = true;
        yield return new WaitForSeconds(0.3f);
        Check("opening_delay_gives_time_before_approach", Vector3.Distance(spawn, opponent.transform.position) < 0.02f
            && playerHealth.CurrentHealth == 100 && hits.Count == 0, "New scene's one-second grace interval is respected.");
        float deadline = Time.time + 5f;
        while (hits.Count == 0 && Time.time < deadline) yield return null;
        ai.enabled = false;
        Check("ai_approaches_and_lands_real_basic_punch", hits.Count == 1 && playerHealth.CurrentHealth == 80
            && hits[0].Attack.Attacker == opponent.transform && hits[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.BasicPunch
            && hits[0].ActualDamage == 20 && Vector3.Distance(player.transform.position, opponent.transform.position) < 1.7f,
            new { playerHealth.CurrentHealth, distance = Vector3.Distance(player.transform.position, opponent.transform.position) });
        Check("ai_uses_free_punch_without_touching_player_input", opponent.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedOpponentEnergy
            && player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedPlayerEnergy && !reader.enabled,
            "AI has its own controller; no synthetic player attack caused this hit.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/PracticeOpponent-hit.png"));
        yield return new WaitForSeconds(0.5f);
        foreach (string reason in new[] { "missing-target", "self-target", "target-health-disabled", "own-health-disabled", "motor-disabled" })
        {
            Close();
            if (reason == "missing-target") Reference(ai, "target", null);
            if (reason == "self-target") Reference(ai, "target", opponent.transform);
            if (reason == "target-health-disabled") playerHealth.enabled = false;
            if (reason == "own-health-disabled") opponentHealth.enabled = false;
            if (reason == "motor-disabled") opponent.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().enabled = false;
            Vector3 before = opponent.transform.position;
            ai.enabled = true; AllowNextAttack();
            yield return new WaitForSeconds(0.15f);
            Check(reason + "_does_not_move_or_attack", Vector3.Distance(before, opponent.transform.position) < 0.02f
                && !opponent.GetComponent<JujutsuDuel.Prototype.PunchAttack>().IsAttacking && playerHealth.CurrentHealth == 80,
                "Invalid/stopped target or actor produces no free damage.");
            ai.enabled = false;
            Reference(ai, "target", player.transform);
            playerHealth.enabled = true; opponentHealth.enabled = true;
            opponent.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().enabled = true;
        }
        Close(); AllowNextAttack(); ai.enabled = true;
        yield return null;
        ai.enabled = false;
        Check("ai_attack_has_normal_windup", opponent.GetComponent<JujutsuDuel.Prototype.PunchAttack>().IsAttacking
            && playerHealth.CurrentHealth == 80, "Starting an attack does not directly change HP.");
        var playerMotor = player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>();
        bool dashed = playerMotor.TryDash(Vector3.right);
        float dodgeUntil = Time.time + 0.25f;
        while (Time.time < dodgeUntil)
        {
            playerMotor.Tick(Vector3.zero, opponent.transform.position, Time.deltaTime);
            yield return null;
        }
        yield return new WaitForSeconds(0.25f);
        Check("real_player_dash_can_dodge_ai_windup", dashed && playerHealth.CurrentHealth == 80 && hits.Count == 1
            && player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedPlayerEnergy - 10,
            "The existing swept/collision movement and melee geometry permit a miss.");
        Place(player, new Vector3(0f, 0f, -2f), Vector3.forward);
        Place(opponent, new Vector3(0f, 0f, 2f), Vector3.back);
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only practice wall";
        wall.transform.position = new Vector3(0f, 1.5f, 0f);
        wall.transform.localScale = new Vector3(6f, 3f, 0.1f);
        Physics.SyncTransforms();
        AllowNextAttack(); ai.enabled = true;
        yield return new WaitForSeconds(1.5f);
        ai.enabled = false;
        Check("ai_movement_respects_wall_collision", opponent.transform.position.z > 0.45f
            && playerHealth.CurrentHealth == 80, "Simple direct approach stops at the wall; it does not teleport or pathfind around it.");
        Close(); AllowNextAttack(); ai.enabled = true;
        yield return new WaitForSeconds(1f);
        ai.enabled = false;
        Check("ai_punch_does_not_damage_through_wall", playerHealth.CurrentHealth == 80 && hits.Count == 1,
            "Normal PunchAttack line-of-sight remains authoritative.");
        wall.SetActive(false); UnityEngine.Object.Destroy(wall); wall = null;
        yield return new WaitForSeconds(0.5f);
        var profile = new SerializedObject(reader);
        profile.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Gojo;
        profile.ApplyModifiedPropertiesWithoutUndo();
        Close(); Mouse(false); reader.enabled = true;
        Keys(UnityEngine.InputSystem.Key.C); yield return null;
        Keys(); reader.enabled = false;
        var infinity = player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
        Check("real_gojo_c_activates_against_practice_opponent", infinity.IsActive
            && player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedPlayerEnergy - 20, "Runtime Gojo probe preserves saved character selection.");
        AllowNextAttack(); ai.enabled = true;
        yield return new WaitForSeconds(1.2f);
        ai.enabled = false;
        Check("normal_ai_punches_respect_active_infinity", playerHealth.CurrentHealth == 80 && hits.Count == 1 && infinity.IsActive,
            "First practice AI has no Domain Amplification or special defense bypass.");
        yield return new WaitForSeconds(0.5f);
        reader.enabled = true; Mouse(false); yield return null;
        for (int i = 0; i < 5; i++)
        {
            Mouse(true); yield return new WaitForSeconds(0.5f);
            Mouse(false); yield return new WaitForSeconds(0.05f);
        }
        yield return WaitOutcome(JujutsuDuel.Prototype.DuelOutcome.Victory);
        Check("real_player_input_can_defeat_practice_opponent", opponentHealth.IsDefeated && playerHealth.CurrentHealth == 80
            && player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedPlayerEnergy - 20,
            "Five real click attacks dealt 20 each; basic punches remain free.");
        Check("victory_stops_ai_and_freezes_both_sides", !ai.enabled && playerHealth.IsDamageStopped && opponentHealth.IsDamageStopped
            && player.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
            && opponent.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped, "Both actors retain HUD and collision after result.");
        Vector3 stopped = opponent.transform.position;
        ai.enabled = true;
        yield return new WaitForSeconds(0.5f);
        Check("reenabling_ai_after_result_cannot_resume_combat", Vector3.Distance(stopped, opponent.transform.position) < 0.02f
            && playerHealth.CurrentHealth == 80 && opponentHealth.CurrentHealth == 0, "Sticky life/result guards remain in force.");
        ai.enabled = false;
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/PracticeOpponent-victory.png"));
        yield return Restart(2);
        Check("restart_after_victory_restores_saved_profile_and_ai_target", new SerializedObject(reader).FindProperty("character").enumValueIndex == savedCharacter
            && new SerializedObject(ai).FindProperty("target").objectReferenceValue == player.transform,
            "No prior runtime Gojo override or old actor reference survives.");
        hits.Clear(); playerHealth.Damaged += Record;
        ai.enabled = true;
        deadline = Time.time + 10f;
        while (Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && Time.time < deadline) yield return null;
        yield return WaitOutcome(JujutsuDuel.Prototype.DuelOutcome.Defeat);
        Check("autonomous_opponent_can_finish_a_real_round", playerHealth.IsDefeated && opponentHealth.CurrentHealth == 100
            && hits.Count == 5 && opponent.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == savedOpponentEnergy,
            "Uncontrolled player loses to five actual AI basic punches.");
        Check("defeat_label_names_opponent_and_stops_living_ai", !ai.enabled
            && GameObject.Find("Prototype HUD/Duel Result/Detail").GetComponent<TMPro.TMP_Text>().text == "OPPONENT WINS",
            "Sparring uses its own label; Prototype retains DUMMY WINS.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/PracticeOpponent-defeat.png"));
        yield return Restart(3);
        Check("fresh_sparring_has_no_stale_defense_or_attack", !player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().IsActive
            && !player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().IsActive
            && !opponent.GetComponent<JujutsuDuel.Prototype.PunchAttack>().IsAttacking
            && !Result().IsRestarting, "R reconstructs normal ready state.");
        Check("frames_advance_through_ai_and_restarts", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame, reloads });
        completed = true;
    }
    finally
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= loaded;
        if (wall != null) UnityEngine.Object.Destroy(wall);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, savedCharacter, savedPlayerEnergy, savedOpponentEnergy, sceneReloads = reloads, elapsedSeconds = Time.realtimeSinceStartup - began,
            method = "Saved Sparring AI Update, real motor/punch physics, synthetic player dash/C/click and three actual R reloads", checks },
            Newtonsoft.Json.Formatting.Indented));
        UnityEngine.Object.Destroy(host);
    }
}
driver.StartCoroutine(Verify());
return new { started = true, reportPath, savedCharacter };
