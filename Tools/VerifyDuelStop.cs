// Fresh Play mode. End a real scene duel while the surviving player's actions are pending.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}
var player = GameObject.Find("Player");
var dummy = GameObject.Find("TargetDummy");
var health = player.GetComponent<JujutsuDuel.Prototype.Health>();
var opponentHealth = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var life = player.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>();
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var motor = player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var motion = player.GetComponent<JujutsuDuel.Prototype.CombatMotion>();
var fusion = player.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var controller = player.GetComponent<CharacterController>();
var result = GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var objects = new System.Collections.Generic.List<GameObject>();
var checks = new System.Collections.Generic.List<object>();
int damageEvents = 0;
int changeEvents = 0;
string reportPath = System.IO.Path.GetFullPath("Logs/DuelStop-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid report location.");
}
void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}
void Damaged(JujutsuDuel.Prototype.DamageResult damage) { damageEvents++; }
void Changed() { changeEvents++; }
GameObject Track(GameObject item)
{
    objects.Add(item);
    return item;
}
JujutsuDuel.Prototype.HeldSpell Hand(GameObject actor, string field)
{
    return (JujutsuDuel.Prototype.HeldSpell)new SerializedObject(
        actor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>()).FindProperty(field).objectReferenceValue;
}
GameObject Clone(string name, Vector3 position)
{
    var clone = Track(UnityEngine.Object.Instantiate(player));
    clone.name = "Verification-only " + name;
    clone.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled = false;
    clone.transform.position = position;
    Physics.SyncTransforms();
    return clone;
}
JujutsuDuel.Prototype.DuelResult FinishFixture(GameObject winner)
{
    var loser = Track(new GameObject("Verification-only fixture loser"));
    var loserHealth = loser.AddComponent<JujutsuDuel.Prototype.Health>();
    var host = Track(new GameObject("Verification-only fixture result"));
    var observer = host.AddComponent<JujutsuDuel.Prototype.DuelResult>();
    var settings = new SerializedObject(observer);
    settings.FindProperty("playerHealth").objectReferenceValue = winner.GetComponent<JujutsuDuel.Prototype.Health>();
    settings.FindProperty("opponentHealth").objectReferenceValue = loserHealth;
    settings.ApplyModifiedPropertiesWithoutUndo();
    loserHealth.ApplyDamage(100);
    return observer;
}
JujutsuDuel.Prototype.RemoteMurasaki Warning(Transform owner, Vector3 position)
{
    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/RemoteMurasaki.prefab")
        .GetComponent<JujutsuDuel.Prototype.RemoteMurasaki>();
    var area = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
    Track(area.gameObject);
    var settings = new SerializedObject(area);
    settings.FindProperty("warningDuration").floatValue = 5f;
    settings.ApplyModifiedPropertiesWithoutUndo();
    area.Initialize(owner);
    return area;
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    float timeScale = Time.timeScale;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    health.Damaged += Damaged;
    health.Changed += Changed;
    try
    {
        Check("fight_starts_with_damage_and_actions_enabled", !health.IsDamageStopped && !opponentHealth.IsDamageStopped
            && !life.IsStopped && reader.enabled && motor.enabled && punch.enabled,
            result.Outcome.ToString());
        var holding = Clone("surviving ingredient holder", new Vector3(40f, 0f, 40f));
        var holdingAo = Hand(holding, "aoSpell");
        var holdingAka = Hand(holding, "akaSpell");
        holdingAo.TryToggle(holding.transform.position + Vector3.forward * 5f);
        holdingAka.TryToggle(holding.transform.position + Vector3.forward * 5f);
        var heldAo = holdingAo.ActiveOrb;
        var heldAka = holdingAka.ActiveOrb;
        var purpleHolder = Clone("surviving purple holder", new Vector3(45f, 0f, 40f));
        Hand(purpleHolder, "aoSpell").TryToggle(purpleHolder.transform.position + Vector3.forward * 5f);
        Hand(purpleHolder, "akaSpell").TryToggle(purpleHolder.transform.position + Vector3.forward * 5f);
        var heldFusion = purpleHolder.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
        heldFusion.TryToggle(purpleHolder.transform.position + Vector3.forward * 5f);
        var heldPurple = heldFusion.ActiveOrb;
        reader.enabled = false;
        var ao = Hand(player, "aoSpell");
        var aka = Hand(player, "akaSpell");
        ao.TryToggle(dummy.transform.position);
        ao.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.9f);
        var field = ao.ActiveOrb;
        aka.TryToggle(player.transform.position + Vector3.back * 6f);
        aka.TryToggle(player.transform.position + Vector3.back * 6f);
        var flight = aka.ActiveOrb;
        controller.enabled = false;
        player.transform.SetPositionAndRotation(dummy.transform.position - Vector3.forward * 1.4f,
            Quaternion.LookRotation(Vector3.forward));
        controller.enabled = true;
        Physics.SyncTransforms();
        var area = Warning(player.transform, dummy.transform.position);
        bool startedPunch = punch.TryPunch();
        bool startedDash = motor.TryDash(Vector3.right);
        reader.enabled = true;
        Check("winner_has_pending_actions_before_opponent_ko", startedPunch && startedDash
            && field != null && field.IsPersistent && flight != null && flight.IsLaunched && !area.IsDetonated,
            "Windup, dash, persistent Ao, flying Aka and remote warning are active.");
        Vector3 stoppedPosition = player.transform.position;
        Quaternion stoppedRotation = player.transform.rotation;
        int energyAtEnd = energy.CurrentEnergy;
        opponentHealth.ApplyDamage(999);
        Check("winner_continues_only_until_verdict_pass", !life.IsStopped && !health.IsDamageStopped
            && result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting, "Result commits in LateUpdate.");
        float deadline = Time.time + 1f;
        while (result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && Time.time < deadline) yield return null;
        Check("victory_stops_both_actors_without_defeating_winner", result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory
            && life.IsStopped && dummy.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
            && health.CurrentHealth == 100 && !health.IsDefeated && opponentHealth.CurrentHealth == 0,
            new { health.CurrentHealth, opponentHealth = opponentHealth.CurrentHealth });
        Check("winner_input_motor_attack_and_motion_are_disabled", !reader.enabled && !motor.enabled && !punch.enabled
            && !ao.enabled && !aka.enabled && !fusion.enabled && !motion.enabled && !punch.IsAttacking && !motor.IsDashing,
            "The surviving actor is stopped as well as the KO actor.");
        Check("both_health_receivers_are_frozen", health.IsDamageStopped && opponentHealth.IsDamageStopped,
            new { player = health.IsDamageStopped, opponent = opponentHealth.IsDamageStopped });
        Check("winner_owned_attacks_are_retired_at_result", (field == null || !field.IsAvailable)
            && (flight == null || !flight.IsAvailable) && (area == null || !area.gameObject.activeSelf),
            "No surviving projectile, pull or pending blast.");
        Check("unregistered_fixture_actors_are_untouched", holdingAo.State == JujutsuDuel.Prototype.SpellState.Holding
            && heldFusion.State == JujutsuDuel.Prototype.SpellState.Holding
            && !holding.GetComponent<JujutsuDuel.Prototype.Health>().IsDamageStopped,
            "End applies to the configured duel pair.");
        var blocked = health.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(dummy.transform,
            JujutsuDuel.Prototype.AttackKind.Aka, 40, Vector3.back));
        bool legacyBlocked = !health.ApplyDamage(10);
        Check("post_result_damage_cannot_change_hp_or_publish_events", !blocked.Applied && blocked.ActualDamage == 0
            && blocked.BeforeHealth == 100 && blocked.AfterHealth == 100 && legacyBlocked
            && health.CurrentHealth == 100 && damageEvents == 0 && changeEvents == 0,
            new { health.CurrentHealth, damageEvents, changeEvents });
        bool rejected = !punch.TryPunch() && !punch.TryPunch(true) && !motor.TryDash(Vector3.right)
            && !ao.TryToggle(dummy.transform.position) && !aka.TryToggle(dummy.transform.position)
            && !fusion.TryToggle(dummy.transform.position) && !motion.TryKnockback(Vector3.right, 3f, 0.2f);
        motor.Tick(Vector3.right, player.transform.position + Vector3.right * 5f, 0.5f);
        Check("direct_actions_after_result_reject_without_cost", rejected && energy.CurrentEnergy == energyAtEnd,
            new { energy.CurrentEnergy });
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.W,
                UnityEngine.InputSystem.Key.Space, UnityEngine.InputSystem.Key.Q,
                UnityEngine.InputSystem.Key.E, UnityEngine.InputSystem.Key.F));
        Vector3 screen = Camera.main.WorldToScreenPoint(dummy.transform.position);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(screen.x, screen.y), buttons = 1 });
        yield return new WaitForSeconds(0.4f);
        Check("real_input_after_result_cannot_move_turn_or_spend", Vector3.Distance(player.transform.position, stoppedPosition) < 0.001f
            && Quaternion.Angle(player.transform.rotation, stoppedRotation) < 0.01f && energy.CurrentEnergy == energyAtEnd
            && health.CurrentHealth == 100 && opponentHealth.CurrentHealth == 0,
            new { energy.CurrentEnergy, health.CurrentHealth });
        Check("end_keeps_frame_loop_camera_collision_and_hud", Time.timeScale == timeScale && controller.enabled
            && health.enabled && Camera.main.GetComponent<JujutsuDuel.Prototype.PrototypeCamera>().enabled
            && GameObject.Find("Prototype HUD/Duel Result/Outcome").GetComponent<TMPro.TMP_Text>().text == "VICTORY"
            && GameObject.Find("Prototype HUD/Player Health/Status").GetComponent<TMPro.TMP_Text>().text == "PLAYER",
            "Result freeze does not pause the player loop or mark the winner as defeated.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Duel-stop-victory.png"));
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState());
        life.StopCombat();
        life.enabled = false;
        life.enabled = true;
        Check("repeated_stop_and_helper_reenable_cannot_resume_winner", life.IsStopped && !motor.enabled
            && !reader.enabled && !health.IsDefeated && health.CurrentHealth == 100, "Stop is retained until a new scene instance.");
        var holdingResult = FinishFixture(holding);
        var purpleResult = FinishFixture(purpleHolder);
        yield return null;
        Check("surviving_ingredient_holder_is_cleaned_on_own_result", holdingResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory
            && (heldAo == null || !heldAo.IsAvailable) && (heldAka == null || !heldAka.IsAvailable)
            && holding.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100
            && holding.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped,
            "A living winner also retires both held ingredients.");
        Check("surviving_purple_holder_is_cleaned_on_own_result", purpleResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory
            && (heldPurple == null || !heldPurple.IsAvailable) && !heldFusion.enabled
            && purpleHolder.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100,
            "Held Murasaki cannot survive its owner's match end.");
        Check("scene_verdict_stays_latched_after_stop_checks", result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory
            && health.CurrentHealth == 100 && opponentHealth.CurrentHealth == 0, result.Outcome.ToString());
        Check("frames_advance", Time.frameCount > startFrame + 30, new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        health.Damaged -= Damaged;
        health.Changed -= Changed;
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        foreach (var item in objects)
        {
            if (item != null)
            {
                item.SetActive(false);
                UnityEngine.Object.Destroy(item);
            }
        }
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, method = "Actual scene victory with pending actions, frozen Health API, real synthetic input and scoped surviving-holder fixtures", checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath };
