// Fresh Play first eval_file. Actual Sukuna C/Q/E/click plus maintenance, geometry and lifecycle probes.
if (!Application.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var amplification = player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var controller = player.GetComponent<CharacterController>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var dismantle = player.GetComponent<JujutsuDuel.Prototype.DismantleAttack>();
var cleave = player.GetComponent<JujutsuDuel.Prototype.CleaveAttack>();
var line = player.transform.Find("Amplification Indicator").GetComponent<LineRenderer>();
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var paidUntilField = typeof(JujutsuDuel.Prototype.DomainAmplification).GetField("paidUntil", flags);
var maintainMethod = typeof(JujutsuDuel.Prototype.DomainAmplification).GetMethod("Update", flags);
var camera = Camera.main;
Transform opponent = null;
string reportPath = System.IO.Path.GetFullPath("Logs/Amplification-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid output path.");
int savedCharacter = new SerializedObject(reader).FindProperty("character").enumValueIndex;
void Check(string name, bool passed, object evidence) { checks.Add(new { name, passed, evidence }); }
GameObject Track(GameObject item) { objects.Add(item); return item; }
void Float(Component component, string field, float value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).floatValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
GameObject Fixture(string name)
{
    var actor = Track(UnityEngine.Object.Instantiate(player));
    actor.name = "Verification-only " + name;
    actor.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().enabled = false;
    actor.transform.position = new Vector3(40f + objects.Count * 3f, 0f, 40f);
    return actor;
}
void Backlog(JujutsuDuel.Prototype.DomainAmplification mode, double overdue)
{
    paidUntilField.SetValue(mode, Time.timeAsDouble - overdue);
    maintainMethod.Invoke(mode, null);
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
    void Aim(bool click)
    {
        var point = camera.WorldToScreenPoint(opponent.position);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(point.x, point.y) }
                .WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, click));
    }
    try
    {
        Check("fresh_wired_inactive_state", amplification != null && !amplification.IsActive && !amplification.RestrictsTechniques
            && !line.enabled && new SerializedObject(reader).FindProperty("domainAmplification").objectReferenceValue == amplification,
            new { savedCharacter, energy.CurrentEnergy });
        var debt = Fixture("maintenance debt");
        var debtMode = debt.GetComponent<JujutsuDuel.Prototype.DomainAmplification>();
        var debtEnergy = debt.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
        int before = debtEnergy.CurrentEnergy;
        Check("activation_prepays_first_interval", debtMode.TryToggle() && debtMode.IsActive && debtEnergy.CurrentEnergy == before - 2,
            "Every activation prepays 2 CE for 0.2 seconds, including rapid toggles.");
        paidUntilField.SetValue(debtMode, Time.timeAsDouble - 0.45);
        Check("unpaid_deadline_cannot_grant_bypass_before_update", !debtMode.IsActive && debtMode.RestrictsTechniques,
            "An overdue mode still blocks new techniques until maintenance or deactivation resolves it.");
        maintainMethod.Invoke(debtMode, null);
        Check("long_frame_pays_all_three_due_ticks", debtMode.IsActive && debtEnergy.CurrentEnergy == before - 8,
            new { debtEnergy.CurrentEnergy, start = before });
        Check("toggle_off_is_immediate", debtMode.TryToggle() && !debtMode.IsActive && !debtMode.RestrictsTechniques,
            "No refund or lingering bypass.");
        int stoppedEnergy = debtEnergy.CurrentEnergy;
        yield return new WaitForSeconds(0.25f);
        Check("inactive_mode_stops_drain", debtEnergy.CurrentEnergy == stoppedEnergy, "Maintenance stops when toggled off.");
        Check("rapid_reactivation_is_not_free", debtMode.TryToggle() && debtEnergy.CurrentEnergy == stoppedEnergy - 2,
            "The first interval is paid again.");
        debtMode.TryToggle();
        foreach (int available in new[] { 0, 1, 3, 7 })
        {
            var actor = Fixture("resource " + available);
            var mode = actor.GetComponent<JujutsuDuel.Prototype.DomainAmplification>();
            var resource = actor.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
            resource.TrySpend(resource.CurrentEnergy - available);
            bool started = mode.TryToggle();
            if (available >= 2) Backlog(mode, 0.45);
            Check("resource_" + available + "_never_grants_unpaid_mode", !mode.IsActive && !mode.RestrictsTechniques
                && resource.CurrentEnergy == (available % 2) && started == (available >= 2),
                new { available, resource.CurrentEnergy, started });
        }
        foreach (string reason in new[] { "component", "object", "energy", "health", "ko", "damage-stop", "combat-stop" })
        {
            var actor = Fixture(reason);
            var mode = actor.GetComponent<JujutsuDuel.Prototype.DomainAmplification>();
            mode.TryToggle();
            if (reason == "component") mode.enabled = false;
            if (reason == "object") actor.SetActive(false);
            if (reason == "energy") actor.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().enabled = false;
            if (reason == "health") actor.GetComponent<JujutsuDuel.Prototype.Health>().enabled = false;
            if (reason == "ko") actor.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(100);
            if (reason == "damage-stop") actor.GetComponent<JujutsuDuel.Prototype.Health>().StopReceivingDamage();
            if (reason == "combat-stop") actor.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().StopCombat();
            yield return null;
            Check(reason + "_cancels_mode_and_requests", !mode.IsActive && !mode.RestrictsTechniques && !mode.TryToggle()
                && !actor.transform.Find("Amplification Indicator").GetComponent<LineRenderer>().enabled,
                "No active state or hidden upkeep after actor shutdown.");
        }
        var pending = Fixture("pending techniques");
        var pendingMode = pending.GetComponent<JujutsuDuel.Prototype.DomainAmplification>();
        var pendingEnergy = pending.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
        var pendingCleave = pending.GetComponent<JujutsuDuel.Prototype.CleaveAttack>();
        var pendingSlash = pending.GetComponent<JujutsuDuel.Prototype.DismantleAttack>();
        bool accepted = pendingCleave.TryCleave();
        before = pendingEnergy.CurrentEnergy;
        Check("pending_cleave_prevents_mode_overlap_without_cost", accepted && !pendingMode.TryToggle()
            && pendingEnergy.CurrentEnergy == before, "Cleave windup/recovery finishes before amplification can begin.");
        yield return new WaitForSeconds(0.7f);
        Check("finished_cleave_allows_paid_mode", pendingMode.TryToggle() && pendingMode.IsActive, "No permanent lock.");
        pendingMode.TryToggle();
        accepted = pendingSlash.TryFire(pending.transform.position + Vector3.forward * 10f);
        before = pendingEnergy.CurrentEnergy;
        Check("live_dismantle_prevents_mode_overlap_without_cost", accepted && pendingSlash.HasActiveShots
            && !pendingMode.TryToggle() && pendingEnergy.CurrentEnergy == before, "Previously launched direct technique must finish.");
        yield return new WaitForSeconds(0.8f);
        Check("expired_dismantle_allows_paid_mode", !pendingSlash.HasActiveShots && pendingMode.TryToggle(), "No lingering projectile lock.");
        pendingMode.TryToggle();
        var defender = Fixture("defended geometry probe");
        var defenderHealth = defender.GetComponent<JujutsuDuel.Prototype.Health>();
        var infinity = defender.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
        Float(infinity, "duration", 30f); infinity.TryActivate();
        pending.transform.position = defender.transform.position - Vector3.forward * 1.4f;
        pendingMode.TryToggle();
        foreach (var kind in new[] { JujutsuDuel.Prototype.AttackKind.BasicPunch, JujutsuDuel.Prototype.AttackKind.EmpoweredPunch })
        {
            var result = defenderHealth.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(pending.transform, kind, 5, Vector3.forward));
            Check(kind + "_has_only_close_melee_exception", result.Applied && result.ActualDamage == 5 && infinity.IsActive,
                "Defense stays enabled; this source's paid close punch is accepted.");
        }
        foreach (var kind in new[] { JujutsuDuel.Prototype.AttackKind.Ao, JujutsuDuel.Prototype.AttackKind.Aka,
            JujutsuDuel.Prototype.AttackKind.Murasaki, JujutsuDuel.Prototype.AttackKind.RemoteMurasaki,
            JujutsuDuel.Prototype.AttackKind.Dismantle, JujutsuDuel.Prototype.AttackKind.Cleave })
        {
            Check(kind + "_does_not_inherit_bypass", !defenderHealth.ApplyDamage(
                JujutsuDuel.Prototype.AttackContext.Create(pending.transform, kind, 5, Vector3.forward)).Applied,
                "Amplification does not turn projectiles/techniques into Infinity-piercing attacks.");
        }
        var other = Track(new GameObject("Verification-only unrelated attacker"));
        other.transform.position = pending.transform.position;
        Check("other_attackers_do_not_gain_global_bypass", !defenderHealth.ApplyDamage(
            JujutsuDuel.Prototype.AttackContext.Create(other.transform, JujutsuDuel.Prototype.AttackKind.BasicPunch, 5, Vector3.forward)).Applied,
            "Infinity was not globally switched off.");
        pending.transform.position = defender.transform.position - Vector3.forward * 4f;
        Check("far_punch_metadata_does_not_bypass", !defenderHealth.ApplyDamage(
            JujutsuDuel.Prototype.AttackContext.Create(pending.transform, JujutsuDuel.Prototype.AttackKind.BasicPunch, 5, Vector3.forward)).Applied,
            "No remote damage exception.");
        pendingMode.TryToggle();
        pending.transform.position = defender.transform.position - Vector3.forward * 1.4f;
        Check("turning_mode_off_removes_melee_exception", !defenderHealth.ApplyDamage(
            JujutsuDuel.Prototype.AttackContext.Create(pending.transform, JujutsuDuel.Prototype.AttackKind.BasicPunch, 5, Vector3.forward)).Applied,
            "The hit-time mode controls the exception.");
        // Actual scene input, with a temporary Gojo opponent in range; no saved scene edits.
        var profile = new SerializedObject(reader);
        profile.FindProperty("character").enumValueIndex = 1;
        profile.ApplyModifiedPropertiesWithoutUndo();
        var rival = Fixture("real input Gojo opponent");
        rival.transform.position = player.transform.position + Vector3.forward * 1.4f;
        opponent = rival.transform;
        var rivalHealth = rival.GetComponent<JujutsuDuel.Prototype.Health>();
        var rivalInfinity = rival.GetComponent<JujutsuDuel.Prototype.InfinityDefense>();
        Float(rivalInfinity, "duration", 30f); rivalInfinity.TryActivate();
        var hits = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
        rivalHealth.Damaged += result => hits.Add(result);
        Physics.SyncTransforms();
        Aim(false); yield return null;
        Aim(true); yield return new WaitForSeconds(0.45f);
        Check("real_normal_punch_is_blocked_before_c", rivalHealth.CurrentHealth == 100 && hits.Count == 0,
            "Reachable opponent has active Infinity.");
        Aim(false); yield return null;
        Keys(UnityEngine.InputSystem.Key.C, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E); Aim(true); yield return null;
        Check("real_c_activates_and_same_frame_q_e_click_are_restricted", amplification.IsActive && line.enabled
            && !player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().IsActive && energy.CurrentEnergy == 98
            && !punch.IsAttacking && !cleave.IsAttacking && !dismantle.HasActiveShots, new { energy.CurrentEnergy });
        before = energy.CurrentEnergy;
        Check("direct_q_e_requests_are_rejected_without_extra_cost", !dismantle.TryFire(opponent.position)
            && !cleave.TryCleave() && energy.CurrentEnergy == before, "Restriction is in the technique APIs, not only input routing.");
        Keys(); Aim(false); yield return null;
        Keys(UnityEngine.InputSystem.Key.E); Aim(true); yield return null;
        Check("real_e_click_does_not_fall_back_during_mode", !cleave.IsAttacking && !punch.IsAttacking && rivalHealth.CurrentHealth == 100,
            "Rejected technique input cannot produce a basic punch.");
        Aim(false);
        // Queue only D: even a pressed-and-released C event in the same update toggles the mode.
        Keys(UnityEngine.InputSystem.Key.D);
        Vector3 start = player.transform.position;
        yield return new WaitForSeconds(0.1f);
        Check("movement_is_available_during_mode", amplification.IsActive && Vector3.Distance(start, player.transform.position) > 0.1f,
            "Existing locomotion is retained.");
        Keys();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(rival.transform.position - Vector3.forward * 1.4f, Quaternion.identity);
        controller.enabled = true;
        Aim(false); Physics.SyncTransforms(); yield return null;
        before = energy.CurrentEnergy;
        yield return new WaitForSeconds(0.45f);
        Check("real_mode_drains_in_maintenance_units", energy.CurrentEnergy <= before - 4 && (before - energy.CurrentEnergy) % 2 == 0,
            new { before, energy.CurrentEnergy });
        var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        wall.name = "Verification-only melee wall";
        wall.transform.position = player.transform.position + new Vector3(0f, 1.1f, 0.7f);
        wall.transform.localScale = new Vector3(2f, 3f, 0.1f);
        Physics.SyncTransforms();
        Aim(true); yield return new WaitForSeconds(0.45f);
        Check("amplified_real_punch_still_respects_wall", rivalHealth.CurrentHealth == 100 && hits.Count == 0,
            "The exception does not skip PunchAttack's line-of-sight check.");
        wall.SetActive(false); Aim(false); yield return null;
        Aim(true); yield return new WaitForSeconds(0.45f);
        Check("real_amplified_punch_hits_without_disabling_infinity", rivalHealth.CurrentHealth == 80 && hits.Count == 1
            && hits[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.BasicPunch && hits[0].ActualDamage == 20 && rivalInfinity.IsActive,
            new { rivalHealth.CurrentHealth, energy.CurrentEnergy });
        Aim(false); yield return null;
        Keys(UnityEngine.InputSystem.Key.LeftShift); Aim(true); yield return new WaitForSeconds(0.45f);
        Check("real_empowered_punch_keeps_original_35_damage", rivalHealth.CurrentHealth == 45 && hits.Count == 2
            && hits[1].Attack.Kind == JujutsuDuel.Prototype.AttackKind.EmpoweredPunch && hits[1].ActualDamage == 35 && rivalInfinity.IsActive,
            new { rivalHealth.CurrentHealth, energy.CurrentEnergy });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Amplification-melee.png"));
        Keys(UnityEngine.InputSystem.Key.C); Aim(false); yield return null;
        Check("real_new_c_disables_mode", !amplification.IsActive && !amplification.RestrictsTechniques && !line.enabled,
            "New C press toggles off immediately.");
        int afterOff = energy.CurrentEnergy;
        Keys(); yield return null;
        Aim(true); yield return new WaitForSeconds(0.45f);
        Check("normal_punch_is_blocked_again_after_off", rivalHealth.CurrentHealth == 45 && hits.Count == 2 && energy.CurrentEnergy == afterOff,
            "No lingering exception or upkeep.");
        Aim(false); yield return null;
        Keys(UnityEngine.InputSystem.Key.Q); yield return null;
        Check("q_is_available_again_after_off", !amplification.RestrictsTechniques && energy.CurrentEnergy == afterOff - 15,
            "Original Q cast and cost are restored.");
        Keys(); yield return new WaitForSeconds(0.3f);
        before = energy.CurrentEnergy;
        Keys(UnityEngine.InputSystem.Key.E); yield return null;
        Check("e_is_available_again_after_off", cleave.IsAttacking && energy.CurrentEnergy == before - 25,
            "Original E cast and cost are restored.");
        Keys(); yield return new WaitForSeconds(0.7f);
        Check("restored_q_e_do_not_pierce_infinity", rivalHealth.CurrentHealth == 45 && hits.Count == 2 && rivalInfinity.IsActive,
            "Only an active paid close punch gains the exception.");
        Keys(UnityEngine.InputSystem.Key.C); yield return null;
        Check("mode_can_restart_after_techniques_finish", amplification.IsActive, new { energy.CurrentEnergy });
        GameObject.Find("TargetDummy").GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(100);
        yield return null; yield return null;
        int endEnergy = energy.CurrentEnergy;
        yield return new WaitForSeconds(0.25f);
        Check("duel_result_cancels_mode_and_stops_upkeep", !amplification.IsActive && !amplification.enabled && !line.enabled
            && !amplification.TryToggle() && energy.CurrentEnergy == endEnergy,
            "Living winner loses mode and cannot spend after result.");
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
        { completed, savedCharacter, method = "Actual C/Q/E/click against an Infinity-protected temporary opponent plus maintenance/lifecycle/geometry probes", checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath, savedCharacter };
