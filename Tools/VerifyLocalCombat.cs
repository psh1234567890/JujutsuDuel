// Fresh Play first eval_file. Two temporary scene actors exercise existing production components.
// This is a deterministic integration harness, not a shipped bot, input mode or network test.
if (!Application.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
string reportPath = System.IO.Path.GetFullPath("Logs/LocalCombat-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid output path.");
var checks = new System.Collections.Generic.List<object>();
var damageLog = new System.Collections.Generic.List<object>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var driverObject = new GameObject("Verification-only local combat observer");
var driver = driverObject.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
UnityEngine.Object.DontDestroyOnLoad(driverObject);
GameObject gojo = null, sukuna = null, originalPlayer = null, originalDummy = null;
int reloads = 0;
string scenePath = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
int savedCharacter = new SerializedObject(GameObject.Find("Player").GetComponent<JujutsuDuel.Prototype.PlayerInputReader>())
    .FindProperty("character").enumValueIndex;
UnityEngine.Events.UnityAction<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode> loaded = (scene, mode) =>
{
    if (scene.path == scenePath) reloads++;
};
JujutsuDuel.Prototype.DuelResult Result() { return GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>(); }
JujutsuDuel.Prototype.Health Hp(GameObject actor) { return actor.GetComponent<JujutsuDuel.Prototype.Health>(); }
JujutsuDuel.Prototype.CursedEnergy Ce(GameObject actor) { return actor.GetComponent<JujutsuDuel.Prototype.CursedEnergy>(); }
void Check(string name, bool passed, object evidence) { checks.Add(new { name, passed, evidence }); }
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
void Record(JujutsuDuel.Prototype.DamageResult result)
{
    damageLog.Add(new { attacker = result.Attack.Attacker == null ? null : result.Attack.Attacker.name,
        target = result.Target.name, kind = result.Attack.Kind.ToString(), result.Attack.AttackId,
        result.Attack.RequestedDamage, result.ActualDamage, result.BeforeHealth, result.AfterHealth });
}
JujutsuDuel.Prototype.HeldSpell Hand(GameObject actor, string field)
{
    return (JujutsuDuel.Prototype.HeldSpell)new SerializedObject(actor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>())
        .FindProperty(field).objectReferenceValue;
}
void Place(GameObject actor, Vector3 position, Vector3 facing)
{
    var controller = actor.GetComponent<CharacterController>();
    controller.enabled = false;
    actor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
    controller.enabled = true;
    Physics.SyncTransforms();
}
void Apart()
{
    Place(gojo, new Vector3(0f, 0f, -3f), Vector3.forward);
    Place(sukuna, new Vector3(0f, 0f, 3f), Vector3.back);
}
void Close()
{
    Place(gojo, new Vector3(0f, 0f, -0.7f), Vector3.forward);
    Place(sukuna, new Vector3(0f, 0f, 0.7f), Vector3.back);
}
GameObject Actor(string name, int profile, int maximumHealth, int maximumEnergy)
{
    // The source is inactive, so configure serialized limits before this clone's Awake.
    var actor = UnityEngine.Object.Instantiate(originalPlayer);
    actor.name = "Verification-only " + name;
    var hp = new SerializedObject(Hp(actor));
    hp.FindProperty("maximumHealth").intValue = maximumHealth;
    hp.ApplyModifiedPropertiesWithoutUndo();
    var ce = new SerializedObject(Ce(actor));
    ce.FindProperty("maximumEnergy").intValue = maximumEnergy;
    ce.ApplyModifiedPropertiesWithoutUndo();
    var reader = actor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
    var settings = new SerializedObject(reader);
    settings.FindProperty("character").enumValueIndex = profile;
    settings.ApplyModifiedPropertiesWithoutUndo();
    reader.enabled = false;
    if (profile == 1)
    {
        actor.transform.Find("Visual").GetComponent<Renderer>().sharedMaterial =
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/Dummy.mat");
    }
    actor.SetActive(true);
    Hp(actor).Damaged += Record;
    return actor;
}
void Pair(int maximumHealth, int maximumEnergy)
{
    originalPlayer = GameObject.Find("Player");
    originalDummy = GameObject.Find("TargetDummy");
    originalPlayer.SetActive(false);
    originalDummy.SetActive(false);
    gojo = Actor("Gojo", 0, maximumHealth, maximumEnergy);
    sukuna = Actor("Sukuna", 1, maximumHealth, maximumEnergy);
    Apart();
    Reference(Result(), "playerHealth", Hp(gojo));
    Reference(Result(), "opponentHealth", Hp(sukuna));
    foreach (var bar in UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.DummyHealthBar>())
    {
        var settings = new SerializedObject(bar);
        bool own = settings.FindProperty("targetHealth").objectReferenceValue == Hp(originalPlayer);
        bar.enabled = false;
        settings.FindProperty("targetHealth").objectReferenceValue = own ? Hp(gojo) : Hp(sukuna);
        settings.FindProperty("aliveLabel").stringValue = own ? "GOJO" : "SUKUNA";
        settings.ApplyModifiedPropertiesWithoutUndo();
        bar.enabled = true;
    }
    var energyBar = UnityEngine.Object.FindFirstObjectByType<JujutsuDuel.Prototype.CursedEnergyBar>();
    energyBar.enabled = false;
    Reference(energyBar, "energy", Ce(gojo));
    energyBar.enabled = true;
    Reference(Camera.main.GetComponent<JujutsuDuel.Prototype.PrototypeCamera>(), "target", gojo.transform);
}
System.Collections.IEnumerator Advance(float duration, bool approach = false)
{
    float until = Time.time + duration;
    while (Time.time < until)
    {
        if (gojo != null && sukuna != null)
        {
            gojo.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().Tick(Vector3.zero, sukuna.transform.position, Time.deltaTime);
            Vector3 movement = approach && Vector3.Distance(gojo.transform.position, sukuna.transform.position) > 1.5f
                ? (gojo.transform.position - sukuna.transform.position).normalized : Vector3.zero;
            sukuna.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().Tick(movement, gojo.transform.position, Time.deltaTime);
        }
        yield return null;
    }
}
System.Collections.IEnumerator Outcome(JujutsuDuel.Prototype.DuelOutcome expected)
{
    float deadline = Time.realtimeSinceStartup + 2f;
    while (Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && Time.realtimeSinceStartup < deadline) yield return null;
    if (Result().Outcome != expected) throw new InvalidOperationException("Unexpected integrated combat outcome.");
}
System.Collections.IEnumerator Reload(int count, UnityEngine.InputSystem.Keyboard keyboard)
{
    var oldGojo = gojo; var oldSukuna = sukuna; var oldResult = Result();
    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
        new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.R));
    float deadline = Time.realtimeSinceStartup + 10f;
    while ((reloads < count || oldResult != null || GameObject.Find("Player") == null)
        && Time.realtimeSinceStartup < deadline) yield return null;
    if (reloads != count || oldResult != null) throw new InvalidOperationException("Integrated restart did not complete once.");
    gojo = null; sukuna = null; originalPlayer = null; originalDummy = null;
    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
    yield return new WaitForSeconds(0.1f);
    var player = GameObject.Find("Player");
    Check("restart_" + count + "_clears_temporary_pair_and_defense_modes", oldGojo == null && oldSukuna == null
        && !player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().IsActive
        && !player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().IsActive
        && player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().enabled
        && player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().enabled
        && Result().Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting, new { reloads });
    Check("restart_" + count + "_restores_saved_selection_resources_and_references", Hp(player).CurrentHealth == 100
        && Ce(player).CurrentEnergy == 100 && Hp(GameObject.Find("TargetDummy")).CurrentHealth == 100
        && new SerializedObject(player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>()).FindProperty("character").enumValueIndex == savedCharacter
        && new SerializedObject(Camera.main.GetComponent<JujutsuDuel.Prototype.PrototypeCamera>()).FindProperty("target").objectReferenceValue == player.transform
        && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>().Length == 0
        && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.RemoteMurasaki>().Length == 0,
        "Fresh saved scene, not a fake reset of health fields.");
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    float startedAt = Time.realtimeSinceStartup;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent(); mouse.MakeCurrent();
    UnityEngine.SceneManagement.SceneManager.sceneLoaded += loaded;
    try
    {
        Pair(500, 1000);
        Check("temporary_pair_has_independent_profiles_health_energy_and_input", Hp(gojo).CurrentHealth == 500 && Hp(sukuna).CurrentHealth == 500
            && Ce(gojo).CurrentEnergy == 1000 && Ce(sukuna).CurrentEnergy == 1000
            && !gojo.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled
            && !sukuna.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled,
            "Explicit test-only 500 HP/1000 CE permit a full skill sequence without early KO.");
        yield return Advance(0.85f, true);
        Check("second_actor_approaches_using_real_motor_and_collision", Vector3.Distance(gojo.transform.position, sukuna.transform.position) < 2f
            && Vector3.Distance(gojo.transform.position, sukuna.transform.position) > 0.9f,
            "Production PlayerMotor drives the second CharacterController; no player-input duplication.");
        Apart(); yield return Advance(0.2f);
        bool accepted = sukuna.GetComponent<JujutsuDuel.Prototype.DismantleAttack>().TryFire(gojo.transform.position);
        yield return Advance(0.4f);
        Check("sukuna_dismantle_damages_actual_gojo", accepted && Hp(gojo).CurrentHealth == 470 && Ce(sukuna).CurrentEnergy == 985,
            new { hp = Hp(gojo).CurrentHealth, ce = Ce(sukuna).CurrentEnergy });
        var ao = Hand(gojo, "aoSpell"); var aka = Hand(gojo, "akaSpell");
        accepted = ao.TryToggle(sukuna.transform.position);
        yield return Advance(0.1f);
        Check("gojo_holds_ao_without_contact_or_automatic_fire", accepted && ao.State == JujutsuDuel.Prototype.SpellState.Holding
            && Hp(sukuna).CurrentHealth == 500 && Ce(gojo).CurrentEnergy == 975, "Separate creation and release retained.");
        accepted = ao.TryToggle(sukuna.transform.position);
        yield return Advance(0.7f);
        Check("gojo_ao_damages_actual_sukuna_and_persists", accepted && Hp(sukuna).CurrentHealth == 460
            && ao.State == JujutsuDuel.Prototype.SpellState.Persistent, new { hp = Hp(sukuna).CurrentHealth });
        yield return Advance(3.1f);
        Check("ao_field_expires_before_independent_aka_probe", ao.State == JujutsuDuel.Prototype.SpellState.Empty, "Do not accidentally test remote fusion here.");
        Apart(); yield return Advance(0.2f);
        Vector3 beforePush = sukuna.transform.position;
        aka.TryToggle(sukuna.transform.position); aka.TryToggle(sukuna.transform.position);
        yield return Advance(0.9f);
        Check("gojo_aka_damages_and_pushes_sukuna_character_controller", Hp(sukuna).CurrentHealth == 420
            && Vector3.Dot(sukuna.transform.position - beforePush, Vector3.forward) > 1f,
            new { hp = Hp(sukuna).CurrentHealth, pushed = Vector3.Dot(sukuna.transform.position - beforePush, Vector3.forward) });
        Apart(); yield return Advance(0.2f);
        ao.TryToggle(sukuna.transform.position); aka.TryToggle(sukuna.transform.position);
        var fusion = gojo.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
        accepted = fusion.TryToggle(sukuna.transform.position);
        Check("hand_fusion_consumes_materials_and_keeps_result_held", accepted && ao.ActiveOrb == null && aka.ActiveOrb == null
            && fusion.State == JujutsuDuel.Prototype.SpellState.Holding && Hp(sukuna).CurrentHealth == 420,
            "No leftover ingredient attacks or automatic result release.");
        fusion.TryToggle(sukuna.transform.position); yield return Advance(0.7f);
        Check("hand_murasaki_hits_sukuna_once", Hp(sukuna).CurrentHealth == 340 && Ce(gojo).CurrentEnergy == 900,
            new { hp = Hp(sukuna).CurrentHealth, ce = Ce(gojo).CurrentEnergy });
        Apart(); yield return Advance(0.2f);
        ao.TryToggle(sukuna.transform.position); ao.TryToggle(sukuna.transform.position);
        yield return Advance(0.7f);
        var field = ao.ActiveOrb;
        if (field == null || !field.IsPersistent) throw new InvalidOperationException("Expected established Ao field.");
        Vector3 fieldPosition = field.transform.position;
        yield return Advance(0.1f);
        aka.TryToggle(fieldPosition); aka.TryToggle(fieldPosition);
        yield return Advance(1.1f);
        Check("remote_fusion_hits_sukuna_without_extra_aka_damage", Hp(sukuna).CurrentHealth == 220 && Ce(gojo).CurrentEnergy == 850
            && ao.ActiveOrb == null && aka.ActiveOrb == null,
            new { hp = Hp(sukuna).CurrentHealth, ce = Ce(gojo).CurrentEnergy });
        Close(); yield return Advance(0.2f);
        accepted = sukuna.GetComponent<JujutsuDuel.Prototype.CleaveAttack>().TryCleave(); yield return Advance(0.7f);
        Check("sukuna_cleave_damages_actual_gojo", accepted && Hp(gojo).CurrentHealth == 415 && Ce(sukuna).CurrentEnergy == 960,
            new { hp = Hp(gojo).CurrentHealth, ce = Ce(sukuna).CurrentEnergy });
        var infinity = gojo.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
        accepted = infinity.TryActivate();
        sukuna.GetComponent<JujutsuDuel.Prototype.DismantleAttack>().TryFire(gojo.transform.position);
        yield return Advance(0.2f);
        Check("infinity_blocks_incoming_sukuna_dismantle", accepted && infinity.IsActive && Hp(gojo).CurrentHealth == 415,
            "Actual projectile impact, not an injected damage result.");
        var mode = sukuna.GetComponent<JujutsuDuel.Prototype.DomainAmplification>();
        accepted = mode.TryToggle();
        int ceBefore = Ce(sukuna).CurrentEnergy;
        Check("amplified_sukuna_cannot_use_q_or_e", accepted && mode.IsActive
            && !sukuna.GetComponent<JujutsuDuel.Prototype.DismantleAttack>().TryFire(gojo.transform.position)
            && !sukuna.GetComponent<JujutsuDuel.Prototype.CleaveAttack>().TryCleave() && Ce(sukuna).CurrentEnergy == ceBefore,
            "Only paid maintenance remains, with no rejected-technique cost.");
        sukuna.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch(); yield return Advance(0.45f);
        Check("amplified_basic_punch_counters_live_gojo_infinity", Hp(gojo).CurrentHealth == 395 && infinity.IsActive && mode.IsActive,
            new { hp = Hp(gojo).CurrentHealth });
        sukuna.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch(true); yield return Advance(0.45f);
        Check("amplified_empowered_punch_keeps_35_damage", Hp(gojo).CurrentHealth == 360 && infinity.IsActive,
            new { hp = Hp(gojo).CurrentHealth });
        mode.TryToggle();
        sukuna.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch(); yield return Advance(0.45f);
        Check("turning_amplification_off_restores_infinity_block", Hp(gojo).CurrentHealth == 360 && infinity.IsActive && !mode.IsActive,
            "No global shutdown or permanent exception.");
        yield return Advance(0.6f);
        sukuna.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch(); yield return Advance(0.45f);
        Check("ordinary_punch_hits_after_infinity_expires", Hp(gojo).CurrentHealth == 340 && !infinity.IsActive,
            new { hp = Hp(gojo).CurrentHealth });
        gojo.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch(); yield return Advance(0.45f);
        Check("gojo_can_answer_with_free_basic_punch", Hp(sukuna).CurrentHealth == 200 && Ce(gojo).CurrentEnergy == 840,
            new { hp = Hp(sukuna).CurrentHealth, ce = Ce(gojo).CurrentEnergy });
        bool hudBound = true;
        foreach (var bar in UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.DummyHealthBar>())
        {
            var binding = new SerializedObject(bar);
            var target = (JujutsuDuel.Prototype.Health)binding.FindProperty("targetHealth").objectReferenceValue;
            var label = (TMPro.TMP_Text)binding.FindProperty("healthLabel").objectReferenceValue;
            hudBound &= (target == Hp(gojo) || target == Hp(sukuna)) && label.text == target.CurrentHealth + " / 500";
        }
        Check("both_fighter_huds_follow_real_independent_damage", hudBound, "GOJO 340/500, SUKUNA 200/500.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/LocalCombat-exchange.png"));
        for (int i = 0; i < 10; i++)
        {
            gojo.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch();
            yield return Advance(0.45f);
        }
        yield return Outcome(JujutsuDuel.Prototype.DuelOutcome.Victory);
        Check("actual_gojo_attacks_finish_sukuna_and_stop_both_fighters", Hp(sukuna).IsDefeated && Hp(gojo).CurrentHealth == 340
            && gojo.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
            && sukuna.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
            && !gojo.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().enabled
            && !sukuna.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().enabled,
            "Victory is latched from real combat damage; both resources and actions stop.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/LocalCombat-victory.png"));
        yield return Reload(1, keyboard);
        Pair(100, 100); Close(); yield return Advance(0.2f);
        sukuna.GetComponent<JujutsuDuel.Prototype.DismantleAttack>().TryFire(gojo.transform.position); yield return Advance(0.3f);
        sukuna.GetComponent<JujutsuDuel.Prototype.CleaveAttack>().TryCleave(); yield return Advance(0.7f);
        Check("fresh_reverse_match_has_30_then_55_damage", Hp(gojo).CurrentHealth == 15 && Hp(sukuna).CurrentHealth == 100
            && Ce(sukuna).CurrentEnergy == 60, "Fresh pair uses original scene-sized 100 HP/100 CE.");
        sukuna.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch(); yield return Advance(0.45f);
        yield return Outcome(JujutsuDuel.Prototype.DuelOutcome.Defeat);
        Check("actual_sukuna_attacks_finish_gojo_and_stop_both_fighters", Hp(gojo).IsDefeated && Hp(sukuna).CurrentHealth == 100
            && Hp(gojo).IsDamageStopped && Hp(sukuna).IsDamageStopped, "Defeat is Gojo POV; last actual loss is clamped to 15.");
        yield return Reload(2, keyboard);
        // Draw is a controlled same-frame Health API fixture, not a claim about simultaneous punch resolution.
        var source = GameObject.Find("Player");
        source.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().TryToggle();
        source.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().TryActivate();
        Hp(source).ApplyDamage(100); Hp(GameObject.Find("TargetDummy")).ApplyDamage(100);
        yield return Outcome(JujutsuDuel.Prototype.DuelOutcome.Draw);
        Check("controlled_double_ko_stops_both_defense_modes", !source.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().IsActive
            && !source.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().IsActive, "Draw fixture uses legacy damage intentionally.");
        yield return Reload(3, keyboard);
        Check("three_scene_reloads_leave_one_fresh_observer", reloads == 3
            && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.DuelResult>().Length == 1,
            "Temporary actors do not become a persistent game mode.");
        Check("frames_advance_through_combined_combat_and_restarts", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= loaded;
        if (gojo != null) UnityEngine.Object.Destroy(gojo);
        if (sukuna != null) UnityEngine.Object.Destroy(sukuna);
        if (originalPlayer != null) originalPlayer.SetActive(true);
        if (originalDummy != null) originalDummy.SetActive(true);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, savedCharacter, sceneReloads = reloads, elapsedSeconds = Time.realtimeSinceStartup - startedAt,
            method = "Two temporary real actors driven deterministically; all existing skills, defense exchange, damage/HUD, real victory/defeat and R reload; controlled API draw", checks, damageLog },
            Newtonsoft.Json.Formatting.Indented));
        UnityEngine.Object.Destroy(driverObject);
    }
}
driver.StartCoroutine(Verify());
return new { started = true, reportPath, savedCharacter };
