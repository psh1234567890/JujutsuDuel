// Fresh Play mode. Actual combat requests/physics plus isolated damage-event edge cases.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}

// Isolate attack metadata/API regression from the separately verified match-end observer.
var resultObserver = GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>();
bool originalResultObserverEnabled = resultObserver.enabled;
resultObserver.enabled = false;

var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var settings = new SerializedObject(reader);
var ao = (JujutsuDuel.Prototype.HeldSpell)settings.FindProperty("aoSpell").objectReferenceValue;
var aka = (JujutsuDuel.Prototype.HeldSpell)settings.FindProperty("akaSpell").objectReferenceValue;
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var controller = player.GetComponent<CharacterController>();
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var reaction = dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var accepted = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
var eventEvidence = new System.Collections.Generic.List<object>();
var checks = new System.Collections.Generic.List<object>();
var probes = new System.Collections.Generic.List<GameObject>();
string reportPath = System.IO.Path.GetFullPath("Logs/Damage-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid output location.");
}

void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}

object Snapshot(JujutsuDuel.Prototype.DamageResult result)
{
    return new { result.Applied, result.ActualDamage, result.BeforeHealth, result.AfterHealth,
        result.Attack.AttackId, kind = result.Attack.Kind.ToString(), result.Attack.RequestedDamage,
        attacker = result.Attack.Attacker == null ? null : result.Attack.Attacker.name,
        target = result.Target == null ? null : result.Target.name,
        direction = new { x = result.Attack.Direction.x, y = result.Attack.Direction.y, z = result.Attack.Direction.z } };
}

void Record(JujutsuDuel.Prototype.DamageResult result)
{
    accepted.Add(result);
    eventEvidence.Add(Snapshot(result));
}

JujutsuDuel.Prototype.Health Probe(string name)
{
    var actor = new GameObject("Verification-only " + name);
    actor.transform.position = new Vector3(30f + probes.Count * 2f, 0f, 0f);
    probes.Add(actor);
    return actor.AddComponent<JujutsuDuel.Prototype.Health>();
}

System.Collections.IEnumerator Verify()
{
    bool originalReaderEnabled = reader.enabled;
    bool completed = false;
    int startFrame = Time.frameCount;
    GameObject wall = null;
    GameObject extraCollider = null;
    GameObject genericTarget = null;
    JujutsuDuel.Prototype.SpellOrb orb = null;
    health.Damaged += Record;
    reader.enabled = false;

    void Place(Vector3 position, Vector3 direction)
    {
        controller.enabled = false;
        player.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        controller.enabled = true;
        Physics.SyncTransforms();
    }

    try
    {
        Check("fresh_state", health.CurrentHealth == 100 && energy.CurrentEnergy == 100
            && !punch.IsAttacking && ao.ActiveOrb == null && aka.ActiveOrb == null,
            new { health.CurrentHealth, energy.CurrentEnergy });
        Place(dummy.transform.position - Vector3.forward * 8f, Vector3.forward);
        bool missed = punch.TryPunch();
        yield return new WaitForSeconds(0.5f);
        Check("miss_emits_no_damage_event", missed && accepted.Count == 0 && health.CurrentHealth == 100,
            new { events = accepted.Count, health.CurrentHealth });

        Place(dummy.transform.position - Vector3.forward * 1.4f, Vector3.forward);
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = player.transform.position + new Vector3(0f, 1.4f, 0.65f);
        wall.transform.localScale = new Vector3(3f, 2.8f, 0.02f);
        Physics.SyncTransforms();
        punch.TryPunch();
        yield return new WaitForSeconds(0.5f);
        Check("wall_block_emits_no_damage_event", accepted.Count == 0 && health.CurrentHealth == 100,
            new { events = accepted.Count, health.CurrentHealth });
        UnityEngine.Object.Destroy(wall);
        yield return null;

        extraCollider = new GameObject("Verification-only metadata extra collider");
        extraCollider.transform.SetParent(dummy.transform, false);
        extraCollider.transform.localPosition = Vector3.up * 1.1f;
        extraCollider.AddComponent<SphereCollider>().radius = 0.6f;
        Physics.SyncTransforms();
        punch.TryPunch();
        yield return new WaitForSeconds(0.5f);
        var basic = accepted[0];
        Check("basic_punch_reports_owner_kind_and_actual_loss", accepted.Count == 1
            && basic.Attack.Kind == JujutsuDuel.Prototype.AttackKind.BasicPunch
            && basic.Attack.Attacker == player.transform && basic.Target == health
            && basic.Attack.RequestedDamage == 20 && basic.BeforeHealth == 100
            && basic.AfterHealth == 80 && basic.ActualDamage == 20 && basic.Attack.AttackId > 0,
            Snapshot(basic));
        Check("multiple_hitboxes_emit_one_result_and_one_reaction", accepted.Count == 1
            && reaction.HitCount == 1, new { events = accepted.Count, reaction.HitCount });
        var replay = health.ApplyDamage(basic.Attack);
        Check("replaying_real_punch_id_cannot_damage_or_emit_again", !replay.Applied
            && replay.ActualDamage == 0 && health.CurrentHealth == 80
            && accepted.Count == 1 && reaction.HitCount == 1, Snapshot(replay));

        bool empowered = punch.TryPunch(true);
        bool rejectedBusy = !punch.TryPunch(false);
        yield return new WaitForSeconds(0.5f);
        var empoweredResult = accepted[1];
        Check("empowered_punch_is_a_distinct_attack_with_same_cost", empowered && rejectedBusy
            && accepted.Count == 2 && empoweredResult.Attack.Kind == JujutsuDuel.Prototype.AttackKind.EmpoweredPunch
            && empoweredResult.Attack.AttackId != basic.Attack.AttackId
            && empoweredResult.Attack.RequestedDamage == 35 && empoweredResult.ActualDamage == 35
            && health.CurrentHealth == 45 && energy.CurrentEnergy == 80,
            Snapshot(empoweredResult));
        Check("hud_and_reaction_receive_one_update_per_applied_hit", reaction.HitCount == 2
            && GameObject.Find("Prototype HUD/Dummy Health/Health Value").GetComponent<TMPro.TMP_Text>()
                .text == "45 / 100", new { reaction.HitCount, health.CurrentHealth });

        Place(dummy.transform.position - Vector3.forward * 8f, Vector3.forward);
        ao.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.1f);
        Check("held_spell_is_not_a_damage_event", accepted.Count == 2 && energy.CurrentEnergy == 55,
            new { events = accepted.Count, energy.CurrentEnergy });
        ao.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.9f);
        var aoResult = accepted[2];
        Check("ao_reports_its_owner_kind_and_40_damage", accepted.Count == 3
            && aoResult.Attack.Kind == JujutsuDuel.Prototype.AttackKind.Ao
            && aoResult.Attack.Attacker == player.transform && aoResult.ActualDamage == 40
            && aoResult.BeforeHealth == 45 && aoResult.AfterHealth == 5
            && ao.State == JujutsuDuel.Prototype.SpellState.Persistent, Snapshot(aoResult));
        yield return new WaitForSeconds(0.2f);
        Check("persistent_ao_does_not_repeat_damage_events", accepted.Count == 3
            && health.CurrentHealth == 5 && reaction.HitCount == 3,
            new { events = accepted.Count, health.CurrentHealth, reaction.HitCount });

        // This case measures standalone Aka damage; remote fusion has its own integration suite.
        yield return new WaitForSeconds(3.1f);
        Check("ao_expires_before_standalone_aka_overkill_case", ao.ActiveOrb == null
            && health.CurrentHealth == 5 && accepted.Count == 3,
            new { health.CurrentHealth, events = accepted.Count });
        aka.TryToggle(dummy.transform.position);
        aka.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.9f);
        var akaResult = accepted[3];
        Check("aka_reports_actual_remaining_hp_instead_of_overkill", accepted.Count == 4
            && akaResult.Attack.Kind == JujutsuDuel.Prototype.AttackKind.Aka
            && akaResult.Attack.Attacker == player.transform && akaResult.Attack.RequestedDamage == 40
            && akaResult.ActualDamage == 5 && akaResult.BeforeHealth == 5 && akaResult.AfterHealth == 0
            && health.IsDefeated && energy.CurrentEnergy == 30, Snapshot(akaResult));
        Check("lethal_hit_updates_defeat_ui_and_reaction_once", reaction.HitCount == 4
            && !reaction.IsReacting && GameObject.Find("Prototype HUD/Dummy Health/Status")
                .GetComponent<TMPro.TMP_Text>().text == "DEFEATED",
            new { reaction.HitCount, reaction.IsReacting });
        var defeatedAttempt = health.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(
            player.transform, JujutsuDuel.Prototype.AttackKind.BasicPunch, 20, Vector3.forward));
        Check("defeated_target_emits_no_further_result", !defeatedAttempt.Applied
            && accepted.Count == 4 && reaction.HitCount == 4, Snapshot(defeatedAttempt));
        ao.enabled = false;
        yield return null;
        ao.enabled = true;

        genericTarget = new GameObject("Verification-only health without dummy reaction");
        genericTarget.transform.position = new Vector3(6f, 0f, 4f);
        var genericHealth = genericTarget.AddComponent<JujutsuDuel.Prototype.Health>();
        var genericCollider = genericTarget.AddComponent<BoxCollider>();
        genericCollider.center = Vector3.up * 1.1f;
        genericCollider.size = new Vector3(1f, 2.2f, 1f);
        genericHealth.Damaged += Record;
        Place(new Vector3(6f, 0f, -4f), Vector3.forward);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/MurasakiOrb.prefab")
            .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
        orb = UnityEngine.Object.Instantiate(prefab);
        orb.transform.position = player.transform.position + Vector3.up * 1.4f + Vector3.forward;
        orb.Initialize(player.transform);
        orb.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.9f);
        var purple = accepted[4];
        Check("murasaki_damages_health_without_dummy_component", accepted.Count == 5
            && purple.Attack.Kind == JujutsuDuel.Prototype.AttackKind.Murasaki
            && purple.Attack.Attacker == player.transform && purple.Target == genericHealth
            && purple.ActualDamage == 80 && genericHealth.CurrentHealth == 20 && orb == null,
            Snapshot(purple));
        Place(genericTarget.transform.position - Vector3.forward * 1.4f, Vector3.right);
        punch.TryPunch();
        player.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        yield return new WaitForSeconds(0.5f);
        var genericPunch = accepted[5];
        Check("punch_damages_health_without_dummy_component", accepted.Count == 6
            && genericPunch.Attack.Kind == JujutsuDuel.Prototype.AttackKind.BasicPunch
            && genericPunch.ActualDamage == 20 && genericHealth.IsDefeated,
            Snapshot(genericPunch));
        Check("punch_direction_matches_hit_facing_after_windup_aim_change",
            Vector3.Dot(genericPunch.Attack.Direction, Vector3.forward) > 0.99f,
            Snapshot(genericPunch));
        var ids = new System.Collections.Generic.HashSet<long>();
        foreach (var result in accepted)
        {
            ids.Add(result.Attack.AttackId);
        }
        Check("punches_and_all_spell_kinds_use_distinct_local_attack_ids", ids.Count == accepted.Count,
            new { distinctIds = ids.Count, events = accepted.Count });

        var probe = Probe("damage API");
        int probeEvents = 0;
        int probeChanges = 0;
        JujutsuDuel.Prototype.DamageResult lastProbe = default;
        probe.Damaged += result => { probeEvents++; lastProbe = result; };
        probe.Changed += () => probeChanges++;
        bool legacyApplied = probe.ApplyDamage(10);
        Check("legacy_health_api_keeps_bool_and_marks_unknown_origin", legacyApplied
            && probe.CurrentHealth == 90 && probeEvents == 1 && probeChanges == 1
            && lastProbe.Attack.Kind == JujutsuDuel.Prototype.AttackKind.Unknown
            && lastProbe.Attack.Attacker == null && lastProbe.ActualDamage == 10, Snapshot(lastProbe));
        var probeReaction = probe.gameObject.AddComponent<JujutsuDuel.Prototype.DummyHitReaction>();
        bool legacyHit = probeReaction.ReceiveHit(10, Vector3.right);
        Check("legacy_receive_hit_delegates_without_double_damage_or_reaction", legacyHit
            && probe.CurrentHealth == 80 && probeEvents == 2 && probeChanges == 2
            && probeReaction.HitCount == 1 && lastProbe.ActualDamage == 10
            && lastProbe.Attack.Direction == Vector3.right, Snapshot(lastProbe));
        var sharedAttack = JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.BasicPunch, 30, Vector3.forward);
        var applied = probe.ApplyDamage(sharedAttack);
        var duplicate = probe.ApplyDamage(sharedAttack);
        Check("same_context_can_reduce_one_target_hp_only_once", applied.ActualDamage == 30
            && !duplicate.Applied && probe.CurrentHealth == 50 && probeEvents == 3
            && probeChanges == 3 && probeReaction.HitCount == 2, Snapshot(duplicate));
        var distinctAttack = JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.BasicPunch, 5, Vector3.forward);
        Check("next_attack_from_same_owner_can_hit", probe.ApplyDamage(distinctAttack).ActualDamage == 5
            && distinctAttack.AttackId != sharedAttack.AttackId && probe.CurrentHealth == 45,
            Snapshot(lastProbe));
        var secondProbe = Probe("second target");
        var secondResult = secondProbe.ApplyDamage(sharedAttack);
        Check("deduplication_is_per_target_not_global", secondResult.ActualDamage == 30
            && secondProbe.CurrentHealth == 70 && secondResult.Attack.AttackId == sharedAttack.AttackId,
            Snapshot(secondResult));
        int beforeEvents = probeEvents;
        int beforeChanges = probeChanges;
        var zero = probe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.Ao, 0, Vector3.forward));
        var negative = probe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.Ao, -20, Vector3.forward));
        var noId = probe.ApplyDamage(default(JujutsuDuel.Prototype.AttackContext));
        Check("zero_negative_and_default_context_never_change_hp_or_publish", !zero.Applied
            && !negative.Applied && !noId.Applied && probe.CurrentHealth == 45
            && probeEvents == beforeEvents && probeChanges == beforeChanges,
            new { probe.CurrentHealth, probeEvents, probeChanges });
        Check("rejected_result_retains_target_and_zero_actual_loss", zero.Target == probe
            && zero.BeforeHealth == 45 && zero.AfterHealth == 45 && zero.ActualDamage == 0,
            Snapshot(zero));
        probe.enabled = false;
        var disabled = probe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.Aka, 5, Vector3.forward));
        Check("disabled_health_rejects_damage_and_notifications", !disabled.Applied
            && probe.CurrentHealth == 45 && probeEvents == beforeEvents && probeChanges == beforeChanges,
            Snapshot(disabled));
        probe.enabled = true;
        var afterEnable = probe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.Aka, 5, Vector3.forward));
        Check("enabled_health_accepts_a_new_attack", afterEnable.ActualDamage == 5
            && probe.CurrentHealth == 40, Snapshot(afterEnable));
        int reactionsBeforeDisable = probeReaction.HitCount;
        probeReaction.enabled = false;
        var withoutPresentation = probe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.Ao, 5, Vector3.forward));
        Check("disabled_presentation_does_not_disable_health_receiver", withoutPresentation.ActualDamage == 5
            && probe.CurrentHealth == 35 && probeReaction.HitCount == reactionsBeforeDisable,
            Snapshot(withoutPresentation));
        Check("disabled_legacy_receive_hit_keeps_its_rejection_contract", !probeReaction.ReceiveHit(5, Vector3.forward)
            && probe.CurrentHealth == 35, new { probe.CurrentHealth });
        probeReaction.enabled = true;
        var overkill = probe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.Murasaki, int.MaxValue, Vector3.forward));
        Check("overkill_reports_only_remaining_hp_and_cannot_overflow", overkill.ActualDamage == 35
            && overkill.BeforeHealth == 35 && overkill.AfterHealth == 0 && probe.IsDefeated
            && !probeReaction.IsReacting && probeReaction.HitCount == reactionsBeforeDisable + 1,
            Snapshot(overkill));
        beforeEvents = probeEvents;
        beforeChanges = probeChanges;
        Check("legacy_damage_on_defeated_target_is_false_without_events", !probe.ApplyDamage(1)
            && probeEvents == beforeEvents && probeChanges == beforeChanges, new { probeEvents, probeChanges });

        var reentrant = Probe("same-attack reentrancy");
        var reentrantAttack = JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.BasicPunch, 9, Vector3.forward);
        int reentrantEvents = 0;
        int reentrantChanges = 0;
        bool reentrantReplayApplied = false;
        reentrant.Changed += () => reentrantChanges++;
        reentrant.Damaged += result =>
        {
            reentrantEvents++;
            reentrantReplayApplied = reentrant.ApplyDamage(reentrantAttack).Applied;
        };
        var reentrantResult = reentrant.ApplyDamage(reentrantAttack);
        Check("event_listener_cannot_reapply_same_attack_recursively", !reentrantReplayApplied
            && reentrantEvents == 1 && reentrantChanges == 1 && reentrant.CurrentHealth == 91
            && reentrantResult.ActualDamage == 9, Snapshot(reentrantResult));

        var snapshotProbe = Probe("nested health change");
        bool nested = false;
        int nestedEvents = 0;
        snapshotProbe.Damaged += result => nestedEvents++;
        snapshotProbe.Changed += () =>
        {
            if (!nested)
            {
                nested = true;
                snapshotProbe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
                    JujutsuDuel.Prototype.AttackKind.Aka, 7, Vector3.forward));
            }
        };
        var outerResult = snapshotProbe.ApplyDamage(JujutsuDuel.Prototype.AttackContext.Create(player.transform,
            JujutsuDuel.Prototype.AttackKind.Ao, 9, Vector3.forward));
        Check("result_captures_its_own_delta_before_listener_changes", outerResult.BeforeHealth == 100
            && outerResult.AfterHealth == 91 && outerResult.ActualDamage == 9
            && snapshotProbe.CurrentHealth == 84 && nestedEvents == 2, Snapshot(outerResult));
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        health.Damaged -= Record;
        reader.enabled = originalReaderEnabled;
        ao.enabled = true;
        if (wall != null) UnityEngine.Object.Destroy(wall);
        if (extraCollider != null) UnityEngine.Object.Destroy(extraCollider);
        if (genericTarget != null) UnityEngine.Object.Destroy(genericTarget);
        if (orb != null) UnityEngine.Object.Destroy(orb.gameObject);
        foreach (var probe in probes) UnityEngine.Object.Destroy(probe);
        resultObserver.enabled = originalResultObserverEnabled;
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Live combat requests and physics; isolated damage API, deduplication and event probes",
            completed,
            matchEndObserverEnabledDuringChecks = false,
            damageEvents = eventEvidence,
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Damage verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
