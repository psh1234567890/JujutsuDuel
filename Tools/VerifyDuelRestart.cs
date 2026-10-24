// Fresh Play mode. A verification-only persistent coroutine observes actual scene reloads.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
int reloads = 0;
string targetPath = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
int savedCharacter = new SerializedObject(GameObject.Find("Player").GetComponent<JujutsuDuel.Prototype.PlayerInputReader>())
    .FindProperty("character").enumValueIndex;
string reportPath = System.IO.Path.GetFullPath("Logs/DuelRestart-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid report location.");
}
void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}
GameObject Player() { return GameObject.Find("Player"); }
GameObject Opponent() { return GameObject.Find("TargetDummy"); }
JujutsuDuel.Prototype.DuelResult Result()
{
    var hud = GameObject.Find("Prototype HUD");
    return hud == null ? null : hud.GetComponent<JujutsuDuel.Prototype.DuelResult>();
}
JujutsuDuel.Prototype.HeldSpell Hand(string field)
{
    return (JujutsuDuel.Prototype.HeldSpell)new SerializedObject(
        Player().GetComponent<JujutsuDuel.Prototype.PlayerInputReader>()).FindProperty(field).objectReferenceValue;
}
var driverObject = new GameObject("Verification-only persistent restart observer");
// A plain existing MonoBehaviour runs the coroutine without adding production verification code.
var driver = driverObject.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
UnityEngine.Object.DontDestroyOnLoad(driverObject);
UnityEngine.Events.UnityAction<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode> loaded = (scene, mode) =>
{
    if (scene.path == targetPath) reloads++;
};
System.Collections.IEnumerator WaitForOutcome(JujutsuDuel.Prototype.DuelOutcome expected)
{
    float deadline = Time.realtimeSinceStartup + 2f;
    while (Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && Time.realtimeSinceStartup < deadline)
    {
        yield return null;
    }
    if (Result().Outcome != expected) throw new InvalidOperationException("Unexpected result before restart.");
}
System.Collections.IEnumerator WaitForReload(int expected, JujutsuDuel.Prototype.DuelResult oldResult)
{
    float deadline = Time.realtimeSinceStartup + 10f;
    while ((reloads < expected || oldResult != null || Result() == null) && Time.realtimeSinceStartup < deadline)
    {
        yield return null;
    }
    if (reloads != expected || oldResult != null || Result() == null)
    {
        throw new InvalidOperationException("Scene reload did not complete exactly once.");
    }
    yield return new WaitForSeconds(0.15f);
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    float startedAt = Time.realtimeSinceStartup;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        keyboard.MakeCurrent();
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }
    void Mouse(bool down)
    {
        mouse.MakeCurrent();
        Vector3 screen = Camera.main.WorldToScreenPoint(Opponent().transform.position);
        var state = new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(screen.x, screen.y) };
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down));
    }
    bool FullHealthAndEnergy()
    {
        return Player().GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100
            && Opponent().GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100
            && Player().GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 100
            && GameObject.Find("Prototype HUD/Player Health/Health Value").GetComponent<TMPro.TMP_Text>().text == "100 / 100"
            && GameObject.Find("Prototype HUD/Dummy Health/Health Value").GetComponent<TMPro.TMP_Text>().text == "100 / 100"
            && GameObject.Find("Prototype HUD/Cursed Energy/Energy Value").GetComponent<TMPro.TMP_Text>().text == "100 / 100";
    }
    bool ActionsEnabled()
    {
        var actor = Player();
        return actor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.PunchAttack>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.CombatMotion>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.DismantleAttack>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.CleaveAttack>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().enabled
            && actor.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().enabled
            && !actor.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().IsActive
            && !actor.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().IsActive
            && Hand("aoSpell").enabled && Hand("akaSpell").enabled;
    }
    UnityEngine.SceneManagement.SceneManager.sceneLoaded += loaded;
    try
    {
        Mouse(false);
        yield return new WaitForSeconds(0.15f);
        Vector3 spawn = Player().transform.position;
        var firstActor = Player();
        Check("active_scene_is_registered_for_runtime_reload", UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex >= 0
            && Application.CanStreamedLevelBeLoaded(targetPath), targetPath);
        Check("direct_restart_during_fighting_is_rejected", !Result().TryRestart() && !Result().IsRestarting && reloads == 0,
            Result().Outcome.ToString());
        Keys(UnityEngine.InputSystem.Key.R);
        yield return new WaitForSeconds(0.15f);
        Check("r_during_fighting_does_not_reload_or_queue", reloads == 0 && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting,
            new { reloads });
        Keys(); yield return null;
        Player().GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(30);
        Hand("aoSpell").TryToggle(Opponent().transform.position);
        Hand("akaSpell").TryToggle(Opponent().transform.position);
        Player().GetComponent<JujutsuDuel.Prototype.PlayerMotor>().TryDash(Vector3.right);
        var controller = Player().GetComponent<CharacterController>();
        controller.enabled = false;
        Player().transform.position = new Vector3(-3f, spawn.y, -2f);
        controller.enabled = true;
        Physics.SyncTransforms();
        Opponent().GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(999);
        yield return WaitForOutcome(JujutsuDuel.Prototype.DuelOutcome.Victory);
        Check("victory_round_has_changed_hp_energy_position_and_end_lock", Player().GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 70
            && Player().GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 40
            && Player().GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped,
            "70 HP, 40 energy and moved actor will all reset together.");
        var hint = GameObject.Find("Prototype HUD/Duel Result/Restart Hint").GetComponent<TMPro.TMP_Text>();
        Check("result_shows_noninteractive_restart_hint", hint.text == "PRESS R TO PLAY AGAIN" && !hint.raycastTarget,
            hint.text);
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Duel-restart-hint.png"));
        var oldResult = Result();
        Keys(UnityEngine.InputSystem.Key.R);
        yield return WaitForReload(1, oldResult);
        Check("real_r_after_victory_reloads_scene_once", reloads == 1 && firstActor == null && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting,
            new { reloads });
        Check("victory_restart_restores_hp_energy_and_huds", FullHealthAndEnergy(), "Both HP 100 and player energy 100.");
        Vector3 position = Player().transform.position - spawn;
        position.y = 0f;
        Check("restart_restores_spawn_and_empty_spell_states", position.magnitude < 0.02f
            && Hand("aoSpell").State == JujutsuDuel.Prototype.SpellState.Empty
            && Hand("akaSpell").State == JujutsuDuel.Prototype.SpellState.Empty
            && Player().GetComponent<JujutsuDuel.Prototype.MurasakiSpell>().State == JujutsuDuel.Prototype.SpellState.Empty
            && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>().Length == 0
            && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.RemoteMurasaki>().Length == 0,
            "Scene-owned resources, effects and position recreated.");
        Check("restart_clears_damage_and_action_stop_flags", !Player().GetComponent<JujutsuDuel.Prototype.Health>().IsDamageStopped
            && !Opponent().GetComponent<JujutsuDuel.Prototype.Health>().IsDamageStopped
            && !Player().GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
            && !Opponent().GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped && ActionsEnabled(),
            "Living actors can act and take damage again.");
        Check("restart_clears_result_latch_reactions_and_duplicate_hud", !Result().IsRestarting
            && !GameObject.Find("Prototype HUD").transform.Find("Duel Result").gameObject.activeSelf
            && Player().GetComponent<JujutsuDuel.Prototype.DummyHitReaction>().HitCount == 0
            && Opponent().GetComponent<JujutsuDuel.Prototype.DummyHitReaction>().HitCount == 0
            && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.DuelResult>().Length == 1,
            "One fresh result observer; no prior reaction or panel remains.");
        var readerSettings = new SerializedObject(Player().GetComponent<JujutsuDuel.Prototype.PlayerInputReader>());
        Check("camera_input_and_health_hud_bind_to_new_actor", readerSettings.FindProperty("viewCamera").objectReferenceValue == Camera.main
            && new SerializedObject(Camera.main.GetComponent<JujutsuDuel.Prototype.PrototypeCamera>()).FindProperty("target").objectReferenceValue == Player().transform
            && new SerializedObject(GameObject.Find("Prototype HUD/Player Health").GetComponent<JujutsuDuel.Prototype.DummyHealthBar>())
                .FindProperty("targetHealth").objectReferenceValue == Player().GetComponent<JujutsuDuel.Prototype.Health>(),
            "References point to reloaded scene objects.");
        yield return new WaitForSeconds(0.2f);
        Check("holding_r_across_reload_cannot_repeat", reloads == 1 && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting,
            new { reloads });
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.R); yield return new WaitForSeconds(0.1f);
        Player().GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(999);
        yield return WaitForOutcome(JujutsuDuel.Prototype.DuelOutcome.Defeat);
        yield return new WaitForSeconds(0.15f);
        Check("r_held_before_ko_is_not_a_queued_restart", reloads == 1 && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Defeat,
            new { reloads });
        Keys(); yield return null;
        oldResult = Result();
        Keys(UnityEngine.InputSystem.Key.R);
        yield return WaitForReload(2, oldResult);
        Check("fresh_r_after_defeat_restarts_and_unlocks", reloads == 2 && FullHealthAndEnergy() && ActionsEnabled()
            && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting, new { reloads });
        Keys(); yield return null;
        Player().GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(999);
        Opponent().GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(999);
        yield return WaitForOutcome(JujutsuDuel.Prototype.DuelOutcome.Draw);
        oldResult = Result();
        bool accepted = oldResult.TryRestart();
        bool duplicate = oldResult.TryRestart();
        Check("draw_restart_accepts_once_and_rejects_same_frame_duplicate", accepted && !duplicate && oldResult.IsRestarting,
            new { accepted, duplicate });
        yield return WaitForReload(3, oldResult);
        Check("three_result_types_restart_without_old_state", reloads == 3 && FullHealthAndEnergy() && ActionsEnabled()
            && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && !Result().IsRestarting, new { reloads });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Duel-restart-fresh.png"));
        Mouse(false);
        Vector3 beforeMove = Player().transform.position;
        Keys(UnityEngine.InputSystem.Key.W);
        yield return new WaitForSeconds(0.2f);
        Keys();
        Vector3 movement = Player().transform.position - beforeMove;
        movement.y = 0f;
        Check("actual_movement_input_works_after_repeated_restart", movement.magnitude > 0.5f, new { distance = movement.magnitude });
        Mouse(true); yield return null;
        Check("actual_punch_input_works_after_restart", Player().GetComponent<JujutsuDuel.Prototype.PunchAttack>().IsAttacking
            && Player().GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 100, "Basic punch remains free.");
        Mouse(false); yield return new WaitForSeconds(0.5f);
        var profileSettings = new SerializedObject(Player().GetComponent<JujutsuDuel.Prototype.PlayerInputReader>());
        Check("restart_preserves_saved_character_before_gojo_input_probe",
            profileSettings.FindProperty("character").enumValueIndex == savedCharacter,
            new { savedCharacter });
        // Only this final runtime Q probe requires Gojo; reloaded saved selection was verified above.
        profileSettings.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Gojo;
        profileSettings.ApplyModifiedPropertiesWithoutUndo();
        Keys(UnityEngine.InputSystem.Key.Q); yield return null;
        Check("actual_spell_input_works_after_restart", Hand("aoSpell").State == JujutsuDuel.Prototype.SpellState.Holding
            && Player().GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 75, "New actor's Q creates Ao once.");
        Keys();
        Check("frames_advance_through_scene_loads", Time.frameCount > startFrame + 30, new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= loaded;
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, method = "Real R input after victory/defeat and direct draw restart; persistent verification-only observer across actual scene loads",
            sceneReloads = reloads, elapsedSeconds = Time.realtimeSinceStartup - startedAt, checks }, Newtonsoft.Json.Formatting.Indented));
        UnityEngine.Object.Destroy(driverObject);
    }
}
driver.StartCoroutine(Verify());
return new { started = true, reportPath };
