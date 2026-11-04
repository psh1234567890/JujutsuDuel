// Fresh Play first eval_file. Preserve disk settings; choose Gojo only on the runtime reader.
if (!Application.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var defense = player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
var health = player.GetComponent<JujutsuDuel.Prototype.Health>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var line = player.transform.Find("Infinity Indicator").GetComponent<LineRenderer>();
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
string reportPath = System.IO.Path.GetFullPath("Logs/Infinity-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid output path.");
int originalCharacter = new SerializedObject(reader).FindProperty("character").enumValueIndex;
void Check(string name, bool passed, object evidence) { checks.Add(new { name, passed, evidence }); }
GameObject Track(GameObject item) { objects.Add(item); return item; }
void Set(Component component, string name, float value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).floatValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
GameObject Fixture(string name)
{
    var actor = Track(UnityEngine.Object.Instantiate(player));
    actor.name = "Verification-only " + name;
    actor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled = false;
    actor.transform.position = new Vector3(40f + objects.Count * 3f, 0f, 40f);
    var ownDefense = actor.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
    Set(ownDefense, "cooldown", 0.6f);
    return actor;
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent(); mouse.MakeCurrent();
    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }
    void Character(int value)
    {
        var settings = new SerializedObject(reader);
        settings.FindProperty("character").enumValueIndex = value;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }
    try
    {
        Check("saved_profile_and_inactive_references", originalCharacter >= 0 && originalCharacter <= 1
            && defense != null && defense.enabled && !defense.IsActive && !line.enabled
            && new SerializedObject(reader).FindProperty("infinityDefense").objectReferenceValue == defense,
            new { selectedCharacter = originalCharacter, energy.CurrentEnergy, energy.MaximumEnergy });
        var attacker = Track(new GameObject("Verification-only enemy"));
        var probe = Fixture("all known attacks");
        var probeHealth = probe.GetComponent<JujutsuDuel.Prototype.Health>();
        var probeDefense = probe.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
        int damageEvents = 0;
        int changedEvents = 0;
        probeHealth.Damaged += result => damageEvents++;
        probeHealth.Changed += () => changedEvents++;
        Check("activation_spends_once", probeDefense.TryActivate()
            && probe.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == energy.CurrentEnergy - 10,
            "Clone retains its explicitly serialized scene energy limit.");
        JujutsuDuel.Prototype.AttackContext blockedAttack = default;
        foreach (JujutsuDuel.Prototype.AttackKind kind in Enum.GetValues(typeof(JujutsuDuel.Prototype.AttackKind)))
        {
            if (kind == JujutsuDuel.Prototype.AttackKind.Unknown) continue;
            var attack = JujutsuDuel.Prototype.AttackContext.Create(attacker.transform, kind, 20, Vector3.forward);
            blockedAttack = attack;
            var result = probeHealth.ApplyDamage(attack);
            Check(kind + "_is_blocked_without_hp_or_events", !result.Applied && result.ActualDamage == 0
                && result.BeforeHealth == 100 && result.AfterHealth == 100 && damageEvents == 0 && changedEvents == 0,
                new { probeHealth.CurrentHealth, damageEvents, changedEvents });
        }
        Check("active_repeated_request_has_no_extra_cost", !probeDefense.TryActivate()
            && probe.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == energy.CurrentEnergy - 10,
            "No extension, refund or queued activation.");
        yield return new WaitForSeconds(0.25f);
        var probeLine = probe.transform.Find("Infinity Indicator").GetComponent<LineRenderer>();
        Check("toggle_off_hides_indicator", probeDefense.IsActive && probeLine.enabled
            && probeDefense.TryToggle() && !probeDefense.IsActive && !probeLine.enabled, "Manual deactivation.");
        Check("blocked_attack_id_is_not_replayed_after_deactivation", !probeHealth.ApplyDamage(blockedAttack).Applied
            && probeHealth.CurrentHealth == 100, "A blocked contact cannot retry the same attack ID later.");
        Check("new_attack_after_deactivation_applies_normally", probeHealth.ApplyDamage(
            JujutsuDuel.Prototype.AttackContext.Create(attacker.transform, JujutsuDuel.Prototype.AttackKind.BasicPunch, 5, Vector3.forward)).Applied
            && probeHealth.CurrentHealth == 95 && damageEvents == 1 && changedEvents == 1, "Normal damage resumes.");
        Check("cooldown_prevents_early_reactivation", !probeDefense.TryActivate(), "No queued reactivation.");
        foreach (string mode in new[] { "legacy", "missing-owner", "self" })
        {
            var actor = Fixture(mode);
            var gate = actor.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
            gate.TryActivate();
            var target = actor.GetComponent<JujutsuDuel.Prototype.Health>();
            var source = mode == "missing-owner" ? null : mode == "self" ? actor.transform : attacker.transform;
            var kind = mode == "legacy" ? JujutsuDuel.Prototype.AttackKind.Unknown : JujutsuDuel.Prototype.AttackKind.BasicPunch;
            var result = target.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(source, kind, 5, Vector3.forward));
            Check(mode + "_damage_is_not_reclassified", result.Applied && target.CurrentHealth == 95,
                "Only attributed external attacks are intercepted; legacy API semantics remain intact.");
        }
        var empty = Fixture("no resource");
        var emptyEnergy = empty.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
        emptyEnergy.TrySpend(emptyEnergy.CurrentEnergy);
        Check("zero_energy_cannot_activate", !empty.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().TryActivate()
            && emptyEnergy.CurrentEnergy == 0, "No free fallback.");
        var cancel = Fixture("disable cooldown");
        var cancelDefense = cancel.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
        cancelDefense.TryActivate();
        cancelDefense.enabled = false;
        cancelDefense.enabled = true;
        Check("disable_cancels_without_refund_or_cooldown_reset", !cancelDefense.IsActive && !cancelDefense.TryActivate()
            && cancel.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == energy.CurrentEnergy - 10,
            "Reenable does not restore an interrupted effect.");
        yield return new WaitForSeconds(0.65f);
        Check("new_activation_after_cooldown_spends_again", cancelDefense.TryActivate()
            && cancel.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == energy.CurrentEnergy - 20,
            "Cooldown permits a separate paid activation.");
        foreach (string mode in new[] { "health-disabled", "object-disabled", "ko", "damage-stop", "combat-stop" })
        {
            var actor = Fixture(mode);
            var gate = actor.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
            gate.TryActivate();
            var target = actor.GetComponent<JujutsuDuel.Prototype.Health>();
            if (mode == "health-disabled") target.enabled = false;
            if (mode == "object-disabled") actor.SetActive(false);
            if (mode == "ko") target.ApplyDamage(100);
            if (mode == "damage-stop") target.StopReceivingDamage();
            if (mode == "combat-stop") actor.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().StopCombat();
            yield return null;
            Check(mode + "_cancels_and_blocks_requests", !gate.IsActive && !gate.TryActivate()
                && !actor.transform.Find("Infinity Indicator").GetComponent<LineRenderer>().enabled,
                "Inactive/dead/stopped actors cannot retain defense or spend again.");
        }
        // Sukuna C/Gojo separation is exercised by VerifyAmplification; keep this suite's resource baseline.
        Character(1); Keys(); yield return null;
        Check("inactive_sukuna_profile_does_not_enable_gojo_defense", !defense.IsActive && energy.CurrentEnergy == 100,
            "Saved Inspector choice stays on disk; no implicit defense activation.");
        Keys(); yield return null;
        Character(0);
        var bodyStart = player.transform.position;
        Keys(UnityEngine.InputSystem.Key.C, UnityEngine.InputSystem.Key.W); yield return new WaitForSeconds(0.1f);
        float activatedNear = Time.time - 0.1f;
        Check("real_gojo_c_activates_visible_defense_and_keeps_movement", defense.IsActive && line.enabled
            && energy.CurrentEnergy == 90 && Vector3.Distance(bodyStart, player.transform.position) > 0.1f,
            new { health.CurrentHealth, energy.CurrentEnergy });
        Keys(UnityEngine.InputSystem.Key.C);
        attacker.transform.SetPositionAndRotation(player.transform.position + Vector3.forward * 1.4f, Quaternion.LookRotation(Vector3.back));
        var enemyEnergy = attacker.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
        var enemyPunch = attacker.AddComponent<JujutsuDuel.Prototype.PunchAttack>();
        Reference(enemyPunch, "energy", enemyEnergy);
        var enemyCleave = attacker.AddComponent<JujutsuDuel.Prototype.CleaveAttack>();
        Reference(enemyCleave, "energy", enemyEnergy);
        Reference(enemyCleave, "punchAttack", enemyPunch);
        Reference(enemyPunch, "cleaveAttack", enemyCleave);
        Physics.SyncTransforms();
        int realHits = 0;
        health.Damaged += result => realHits++;
        bool started = enemyPunch.TryPunch();
        yield return new WaitForSeconds(0.45f);
        Check("real_basic_punch_is_blocked", started && health.CurrentHealth == 100 && realHits == 0,
            "Actual PunchAttack overlap/LOS reached the defended player.");
        int beforeEnemyEnergy = enemyEnergy.CurrentEnergy;
        started = enemyPunch.TryPunch(true);
        yield return new WaitForSeconds(0.45f);
        Check("real_empowered_punch_is_blocked_but_attacker_pays", started && health.CurrentHealth == 100 && realHits == 0
            && enemyEnergy.CurrentEnergy == beforeEnemyEnergy - 20, new { health.CurrentHealth, enemyEnergy.CurrentEnergy });
        var slashPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/DismantleSlash.prefab")
            .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
        var slash = UnityEngine.Object.Instantiate(slashPrefab);
        Track(slash.gameObject);
        slash.transform.position = player.transform.position + new Vector3(0f, 1.1f, 2f);
        slash.Initialize(attacker.transform); slash.Launch(Vector3.back);
        yield return new WaitForSeconds(0.2f);
        Check("real_invisible_slash_is_consumed_without_damage", slash == null && health.CurrentHealth == 100 && realHits == 0,
            "Real renderer-free projectile asset, not a direct Health call.");
        started = enemyCleave.TryCleave();
        yield return new WaitForSeconds(0.7f);
        Check("real_cleave_is_blocked", started && health.CurrentHealth == 100 && realHits == 0,
            "Actual CleaveAttack windup and nearest-target geometry reached the player.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Infinity-active.png"));
        while (Time.time < activatedNear + 2.15f) yield return null;
        Check("real_defense_persists_beyond_two_seconds", defense.IsActive && line.enabled && energy.CurrentEnergy == 90,
            "Holding C does not toggle again or incur upkeep.");
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.C); yield return null;
        Check("real_second_c_disables_defense", !defense.IsActive && !line.enabled && energy.CurrentEnergy == 90,
            "A new press toggles off without an energy charge.");
        started = enemyPunch.TryPunch();
        yield return new WaitForSeconds(0.45f);
        Check("same_enemy_punch_damages_after_deactivation", started && health.CurrentHealth == 80 && realHits == 1,
            "The same reachable target is vulnerable with defense off.");
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.C); yield return null;
        Check("real_c_in_cooldown_has_no_cost", !defense.IsActive && energy.CurrentEnergy == 90, "No input reservation.");
        while (Time.time < activatedNear + 5.2f) yield return null;
        Check("holding_c_through_cooldown_does_not_auto_repeat", !defense.IsActive && energy.CurrentEnergy == 90,
            "A new press is required after cooldown.");
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.C); yield return null;
        Check("real_new_press_after_cooldown_activates_again", defense.IsActive && energy.CurrentEnergy == 80, "Second paid window.");
        GameObject.Find("TargetDummy").GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(100);
        yield return null; yield return null;
        Check("duel_result_stops_active_infinity", !defense.IsActive && !defense.enabled && !line.enabled && !defense.TryActivate()
            && health.IsDamageStopped && energy.CurrentEnergy == 80,
            "Existing result observer stops both actors, including the living defender.");
        Check("frames_advance", Time.frameCount > startFrame + 30, new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        Keys();
        foreach (var item in objects) if (item != null) { item.SetActive(false); UnityEngine.Object.Destroy(item); }
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, savedCharacter = originalCharacter, method = "Runtime Gojo C input, actual punch/slash/cleave physics and isolated Health/lifecycle cases", checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath, savedCharacter = originalCharacter };
