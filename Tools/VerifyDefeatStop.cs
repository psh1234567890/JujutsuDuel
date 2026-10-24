// Fresh Play mode. Verify same-frame KO cancellation and ownership before match/result rules.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}

// This suite measures per-actor KO ownership; global match end has its own integration suite.
var resultObserver = GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>();
bool originalResultObserverEnabled = resultObserver.enabled;
resultObserver.enabled = false;
var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var motor = player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var fusion = player.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
var health = player.GetComponent<JujutsuDuel.Prototype.Health>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var motion = player.GetComponent<JujutsuDuel.Prototype.CombatMotion>();
var controller = player.GetComponent<CharacterController>();
var dummy = GameObject.Find("TargetDummy");
var dummyHealth = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var readerSettings = new SerializedObject(reader);
var ao = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("aoSpell").objectReferenceValue;
var aka = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("akaSpell").objectReferenceValue;
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var objects = new System.Collections.Generic.List<GameObject>();
var checks = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/DefeatStop-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid report location.");
}
void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}
GameObject Track(GameObject item)
{
    objects.Add(item);
    return item;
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
JujutsuDuel.Prototype.HeldSpell Hand(GameObject actor, string field)
{
    return (JujutsuDuel.Prototype.HeldSpell)new SerializedObject(
        actor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>()).FindProperty(field).objectReferenceValue;
}
JujutsuDuel.Prototype.RemoteMurasaki Warning(Transform owner, Vector3 position)
{
    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/RemoteMurasaki.prefab")
        .GetComponent<JujutsuDuel.Prototype.RemoteMurasaki>();
    var result = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
    Track(result.gameObject);
    var settings = new SerializedObject(result);
    settings.FindProperty("warningDuration").floatValue = 5f;
    settings.ApplyModifiedPropertiesWithoutUndo();
    result.Initialize(owner);
    return result;
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    try
    {
        Check("both_scene_actors_have_active_defeat_handling", health.CurrentHealth == 100
            && player.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().enabled
            && dummy.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().enabled,
            new { health.CurrentHealth });
        var heldActor = Clone("held-ingredient owner", new Vector3(40f, 0f, 40f));
        var fusedActor = Clone("held-purple owner", new Vector3(45f, 0f, 40f));
        var heldAo = Hand(heldActor, "aoSpell");
        var heldAka = Hand(heldActor, "akaSpell");
        heldAo.TryToggle(heldActor.transform.position + Vector3.forward * 5f);
        heldAka.TryToggle(heldActor.transform.position + Vector3.forward * 5f);
        var heldAoOrb = heldAo.ActiveOrb;
        var heldAkaOrb = heldAka.ActiveOrb;
        Hand(fusedActor, "aoSpell").TryToggle(fusedActor.transform.position + Vector3.forward * 5f);
        Hand(fusedActor, "akaSpell").TryToggle(fusedActor.transform.position + Vector3.forward * 5f);
        var heldFusion = fusedActor.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
        heldFusion.TryToggle(fusedActor.transform.position + Vector3.forward * 5f);
        var heldPurple = heldFusion.ActiveOrb;
        Check("fixture_holding_states_use_real_scene_components", heldAo.State == JujutsuDuel.Prototype.SpellState.Holding
            && heldAka.State == JujutsuDuel.Prototype.SpellState.Holding
            && heldFusion.State == JujutsuDuel.Prototype.SpellState.Holding,
            "Two actual player clones: both ingredients and fused purple.");
        heldActor.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(1);
        Check("nonlethal_hit_preserves_authored_disabled_input", !heldActor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled
            && heldAo.enabled && heldAka.enabled && heldActor.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().enabled,
            "An alive actor is not enabled or disabled by the KO helper.");
        health.ApplyDamage(1);
        Check("nonlethal_hit_keeps_scene_controls_enabled", reader.enabled && motor.enabled && punch.enabled
            && ao.enabled && aka.enabled && fusion.enabled && motion.enabled && health.CurrentHealth == 99,
            new { health.CurrentHealth });
        reader.enabled = false;
        ao.TryToggle(dummy.transform.position);
        ao.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.9f);
        var field = ao.ActiveOrb;
        Check("owned_ao_is_persistent_before_ko", field != null && field.IsPersistent && dummyHealth.CurrentHealth == 60,
            new { dummyHealth.CurrentHealth });
        aka.TryToggle(player.transform.position + Vector3.back * 6f);
        aka.TryToggle(player.transform.position + Vector3.back * 6f);
        var flight = aka.ActiveOrb;
        controller.enabled = false;
        player.transform.SetPositionAndRotation(dummy.transform.position - Vector3.forward * 1.4f,
            Quaternion.LookRotation(Vector3.forward));
        controller.enabled = true;
        Physics.SyncTransforms();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/MurasakiOrb.prefab")
            .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
        var loose = UnityEngine.Object.Instantiate(prefab);
        Track(loose.gameObject);
        loose.transform.position = player.transform.position + Vector3.up * 1.4f + Vector3.right * 0.5f;
        loose.Initialize(player.transform);
        loose.Launch(Vector3.right);
        var ownWarning = Warning(player.transform, dummy.transform.position);
        var otherWarning = Warning(dummy.transform, new Vector3(30f, 0f, 30f));
        bool startedPunch = punch.TryPunch();
        bool startedDash = motor.TryDash(Vector3.right);
        reader.enabled = true;
        Check("punch_dash_flight_and_warning_are_pending_before_ko", startedPunch && startedDash
            && punch.IsAttacking && motor.IsDashing && flight != null && flight.IsLaunched
            && loose.IsAvailable && !ownWarning.IsDetonated, "KO happens synchronously before their next tick.");
        Vector3 stoppedPosition = player.transform.position;
        Quaternion stoppedRotation = player.transform.rotation;
        int energyAtKo = energy.CurrentEnergy;
        var result = health.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(dummy.transform,
            JujutsuDuel.Prototype.AttackKind.BasicPunch, 999, Vector3.back));
        Check("lethal_damage_stops_controls_in_same_call", result.Applied && health.IsDefeated
            && !reader.enabled && !motor.enabled && !punch.enabled && !ao.enabled && !aka.enabled
            && !fusion.enabled && !motion.enabled, new { health.CurrentHealth });
        Check("pending_punch_and_dash_are_cancelled_immediately", !punch.IsAttacking && !motor.IsDashing,
            new { punch.IsAttacking, motor.IsDashing });
        Check("all_owned_orbs_are_inactive_before_deferred_destruction", !field.IsAvailable
            && !flight.IsAvailable && !loose.IsAvailable && !ownWarning.gameObject.activeSelf,
            "Persistent, tracked flight, untracked flight and remote warning retired immediately.");
        Check("ko_does_not_cancel_other_owners_effects", otherWarning.gameObject.activeSelf
            && heldAo.State == JujutsuDuel.Prototype.SpellState.Holding
            && heldFusion.State == JujutsuDuel.Prototype.SpellState.Holding,
            "No global actor or time-scale freeze.");
        bool rejected = !punch.TryPunch() && !punch.TryPunch(true)
            && !motor.TryDash(Vector3.right) && !ao.TryToggle(dummy.transform.position)
            && !aka.TryToggle(dummy.transform.position) && !fusion.TryToggle(dummy.transform.position)
            && !motion.TryKnockback(Vector3.right, 3f, 0.2f);
        motor.Tick(Vector3.right, player.transform.position + Vector3.right * 5f, 0.5f);
        Check("direct_actions_reject_ko_without_spending_energy", rejected && energy.CurrentEnergy == energyAtKo
            && Vector3.Distance(player.transform.position, stoppedPosition) < 0.001f,
            new { energy.CurrentEnergy });
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.W,
                UnityEngine.InputSystem.Key.Space, UnityEngine.InputSystem.Key.Q,
                UnityEngine.InputSystem.Key.E, UnityEngine.InputSystem.Key.F));
        var screen = Camera.main.WorldToScreenPoint(dummy.transform.position);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(screen.x, screen.y), buttons = 1 });
        yield return new WaitForSeconds(0.5f);
        Check("actual_input_cannot_move_turn_or_attack_after_ko", Vector3.Distance(player.transform.position, stoppedPosition) < 0.001f
            && Quaternion.Angle(player.transform.rotation, stoppedRotation) < 0.01f
            && energy.CurrentEnergy == energyAtKo && dummyHealth.CurrentHealth == 60,
            new { energy.CurrentEnergy, dummyHealth.CurrentHealth });
        Check("owned_attacks_are_destroyed_and_cannot_damage_later", field == null && flight == null && loose == null
            && ownWarning == null && ao.State == JujutsuDuel.Prototype.SpellState.Empty
            && aka.State == JujutsuDuel.Prototype.SpellState.Empty, "Deferred destruction completed.");
        Check("defeat_keeps_health_collision_camera_and_presentation", player.activeInHierarchy && health.enabled
            && controller.enabled && Camera.main.GetComponent<JujutsuDuel.Prototype.PrototypeCamera>().enabled
            && player.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>().enabled
            && GameObject.Find("Prototype HUD/Player Health/Status").GetComponent<TMPro.TMP_Text>().text == "DEFEATED",
            "The body and HUD remain available for the later match/result step.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Defeat-stop.png"));
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState());

        heldActor.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(999);
        Check("ko_consumes_both_held_ingredients_immediately", !heldAoOrb.IsAvailable && !heldAkaOrb.IsAvailable
            && heldAo.State == JujutsuDuel.Prototype.SpellState.Empty && heldAka.State == JujutsuDuel.Prototype.SpellState.Empty,
            "Both paid ingredients retired without a final hit.");
        fusedActor.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(999);
        Check("ko_consumes_held_murasaki_immediately", !heldPurple.IsAvailable && !heldFusion.enabled,
            "Fused result is also cancelled while still held.");
        yield return null;
        Check("held_results_are_destroyed_by_next_frame", heldAoOrb == null && heldAkaOrb == null && heldPurple == null
            && heldFusion.State == JujutsuDuel.Prototype.SpellState.Empty, "No held object remains.");
        var helper = heldActor.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>();
        helper.enabled = false;
        helper.enabled = true;
        Check("reenabling_ko_helper_does_not_revive_actor", heldActor.GetComponent<JujutsuDuel.Prototype.Health>().IsDefeated
            && !heldActor.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().enabled && !heldAo.enabled,
            "Only a later explicit match restart will restore gameplay.");
        dummyHealth.ApplyDamage(999);
        Check("dummy_ko_stops_its_motion_and_owned_warning", !dummy.GetComponent<JujutsuDuel.Prototype.CombatMotion>().enabled
            && !otherWarning.gameObject.activeSelf
            && GameObject.Find("Prototype HUD/Dummy Health/Status").GetComponent<TMPro.TMP_Text>().text == "DEFEATED",
            "Both saved actors use the same KO rule.");
        Check("frames_advance", Time.frameCount > startFrame + 30, new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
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
        resultObserver.enabled = originalResultObserverEnabled;
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, method = "Same-frame lethal Health callback, real held/flying spells, windup/dash cancellation and synthetic input",
            matchEndObserverEnabledDuringChecks = false, checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath };
