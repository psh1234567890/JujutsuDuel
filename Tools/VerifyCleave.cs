// Fresh Play mode. Real Sukuna E input plus isolated reach, timing, ownership and cancellation cases.
if (!Application.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var cleave = player.GetComponent<JujutsuDuel.Prototype.CleaveAttack>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
var hits = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
string reportPath = System.IO.Path.GetFullPath("Logs/Cleave-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Invalid output path.");
void Check(string name, bool passed, object evidence) { checks.Add(new { name, passed, evidence }); }
GameObject Track(GameObject item) { objects.Add(item); return item; }
void Reference(Component component, string name, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(name).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
void Clear()
{
    foreach (var item in objects)
        if (item != null) { item.SetActive(false); UnityEngine.Object.Destroy(item); }
    objects.Clear();
}
JujutsuDuel.Prototype.CleaveAttack caster = null;
JujutsuDuel.Prototype.PunchAttack casterPunch = null;
JujutsuDuel.Prototype.DismantleAttack casterDismantle = null;
JujutsuDuel.Prototype.Health target = null;
Transform owner = null;
JujutsuDuel.Prototype.Health Victim(string name, Vector3 position)
{
    var item = Track(new GameObject("Verification-only " + name));
    item.transform.position = position;
    var result = item.AddComponent<JujutsuDuel.Prototype.Health>();
    var collider = item.AddComponent<CapsuleCollider>();
    collider.center = Vector3.up;
    collider.height = 2f;
    collider.radius = 0.5f;
    return result;
}
void Fixture()
{
    var actor = Track(new GameObject("Verification-only cleave caster"));
    actor.SetActive(false);
    actor.transform.position = new Vector3(40f, 0f, 40f);
    var ownCollider = actor.AddComponent<CapsuleCollider>();
    ownCollider.center = Vector3.up;
    ownCollider.height = 2f;
    ownCollider.radius = 0.5f;
    caster = actor.AddComponent<JujutsuDuel.Prototype.CleaveAttack>();
    casterPunch = actor.AddComponent<JujutsuDuel.Prototype.PunchAttack>();
    casterDismantle = actor.AddComponent<JujutsuDuel.Prototype.DismantleAttack>();
    owner = actor.transform;
    var actorEnergy = actor.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
    var actorBudget = new SerializedObject(actorEnergy);
    actorBudget.FindProperty("maximumEnergy").intValue = 100;
    actorBudget.ApplyModifiedPropertiesWithoutUndo();
    Reference(caster, "energy", actorEnergy);
    Reference(caster, "punchAttack", casterPunch);
    Reference(casterPunch, "cleaveAttack", caster);
    Reference(casterDismantle, "energy", actorEnergy);
    Reference(casterDismantle, "punchAttack", casterPunch);
    Reference(casterDismantle, "cleaveAttack", caster);
    var origin = new GameObject("Cast Origin");
    origin.transform.SetParent(owner, false);
    origin.transform.localPosition = new Vector3(0f, 1.4f, 0.65f);
    Reference(casterDismantle, "castOrigin", origin.transform);
    Reference(casterDismantle, "slashPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(
        "Assets/Prefabs/Prototype/DismantleSlash.prefab").GetComponent<JujutsuDuel.Prototype.SpellOrb>());
    actor.SetActive(true);
    target = Victim("cleave target", new Vector3(40f, 0f, 41.4f));
    Physics.SyncTransforms();
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent(); mouse.MakeCurrent();
    System.Action<JujutsuDuel.Prototype.DamageResult> record = hit => hits.Add(hit);
    health.Damaged += record;
    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        keyboard.MakeCurrent();
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }
    void Mouse(bool down)
    {
        mouse.MakeCurrent();
        Vector3 screen = Camera.main.WorldToScreenPoint(dummy.transform.position);
        var state = new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(screen.x, screen.y) };
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down));
    }
    try
    {
        Fixture();
        var events = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
        target.Damaged += hit => events.Add(hit);
        var extra = new GameObject("Extra cleave target collider");
        extra.transform.SetParent(target.transform, false);
        extra.transform.localPosition = Vector3.up;
        extra.AddComponent<SphereCollider>().radius = 0.6f;
        Physics.SyncTransforms();
        bool accepted = caster.TryCleave();
        Check("accepted_cleave_spends_once_and_has_windup", accepted && caster.IsAttacking
            && target.CurrentHealth == 100 && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 75,
            new { target.CurrentHealth });
        Check("busy_cleave_blocks_duplicate_punch_and_dismantle", !caster.TryCleave() && !casterPunch.TryPunch()
            && !casterDismantle.TryFire(target.transform.position)
            && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 75,
            "No overlapping action or additional cost during windup/recovery.");
        yield return new WaitForSeconds(0.24f);
        Check("nearest_contact_gets_one_55_damage_event", target.CurrentHealth == 45 && events.Count == 1
            && events[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Cleave
            && events[0].Attack.Attacker == owner && events[0].ActualDamage == 55,
            new { target.CurrentHealth, events = events.Count });
        Check("cleave_never_hits_owner", owner.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100,
            "Own capsule is excluded.");
        yield return new WaitForSeconds(0.45f);
        Check("recovery_finishes_without_repeating_hit", !caster.IsAttacking && target.CurrentHealth == 45 && events.Count == 1,
            new { target.CurrentHealth });
        bool cooling = !caster.TryCleave();
        caster.enabled = false; caster.enabled = true;
        Check("cooldown_survives_disable_enable", cooling && !caster.TryCleave()
            && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 75, "Cooldown remains after the recovery window.");
        Clear(); yield return null;

        foreach (string miss in new[] { "far", "behind", "side", "dodge" })
        {
            Fixture();
            if (miss == "far") target.transform.position = owner.position + Vector3.forward * 5f;
            if (miss == "behind") target.transform.position = owner.position + Vector3.back * 1.4f;
            if (miss == "side") target.transform.position = owner.position + Vector3.right * 1.4f;
            Physics.SyncTransforms();
            caster.TryCleave();
            if (miss == "dodge") { target.transform.position += Vector3.forward * 4f; Physics.SyncTransforms(); }
            yield return new WaitForSeconds(0.25f);
            Check(miss + "_target_is_not_guaranteed_hit", target.CurrentHealth == 100
                && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 75,
                "Missed accepted attempts keep their cost.");
            Clear(); yield return null;
        }
        Fixture();
        var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        wall.transform.position = owner.position + new Vector3(0f, 1.1f, 0.65f);
        wall.transform.localScale = new Vector3(3f, 3f, 0.02f);
        Physics.SyncTransforms();
        caster.TryCleave(); yield return new WaitForSeconds(0.25f);
        Check("thin_wall_blocks_close_cleave", target.CurrentHealth == 100, new { target.CurrentHealth });
        Clear(); yield return null;
        Fixture();
        var second = Victim("second cleave target", owner.position + Vector3.forward * 1.9f);
        Physics.SyncTransforms();
        caster.TryCleave(); yield return new WaitForSeconds(0.25f);
        Check("one_cleave_selects_only_nearest_valid_target", target.CurrentHealth == 45 && second.CurrentHealth == 100,
            new { near = target.CurrentHealth, farther = second.CurrentHealth });
        Clear(); yield return null;
        foreach (string excluded in new[] { "trigger", "disabled", "defeated" })
        {
            Fixture();
            if (excluded == "trigger") target.GetComponent<Collider>().isTrigger = true;
            if (excluded == "disabled") target.enabled = false;
            if (excluded == "defeated") target.ApplyDamage(100);
            int before = target.CurrentHealth;
            caster.TryCleave(); yield return new WaitForSeconds(0.25f);
            Check(excluded + "_target_is_not_damaged", target.CurrentHealth == before, new { before, target.CurrentHealth });
            Clear(); yield return null;
        }
        Fixture();
        owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().TrySpend(100);
        Check("no_energy_cannot_start_cleave", !caster.TryCleave() && !caster.IsAttacking && target.CurrentHealth == 100,
            "No free fallback.");
        Clear(); yield return null;
        Fixture();
        casterPunch.TryPunch();
        Check("punch_windup_blocks_direct_cleave", !caster.TryCleave()
            && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 100, "Busy rejection has no cost.");
        Clear(); yield return null;
        foreach (string cancel in new[] { "disable", "ko", "end" })
        {
            Fixture(); caster.TryCleave();
            if (cancel == "disable") caster.enabled = false;
            if (cancel == "ko") owner.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(100);
            if (cancel == "end") owner.GetComponent<JujutsuDuel.Prototype.Health>().StopReceivingDamage();
            yield return new WaitForSeconds(0.25f);
            Check(cancel + "_during_windup_cancels_pending_hit", !caster.IsAttacking && target.CurrentHealth == 100
                && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 75,
                "No late hit and no refund of accepted start.");
            Clear(); yield return null;
        }

        var settings = new SerializedObject(reader);
        settings.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Sukuna;
        settings.ApplyModifiedPropertiesWithoutUndo();
        Keys(); Mouse(false); yield return new WaitForSeconds(0.1f);
        Keys(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E); Mouse(true); yield return null;
        Check("simultaneous_q_e_click_uses_q_only", energy.CurrentEnergy == 85 && !cleave.IsAttacking && !punch.IsAttacking,
            new { energy.CurrentEnergy });
        Keys(); Mouse(false); yield return new WaitForSeconds(0.7f);
        Check("dismantle_keeps_its_30_damage", health.CurrentHealth == 70 && hits.Count == 1
            && hits[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Dismantle, new { health.CurrentHealth });
        var controller = player.GetComponent<CharacterController>();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(dummy.transform.position - Vector3.forward * 1.4f, Quaternion.LookRotation(Vector3.forward));
        controller.enabled = true;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.25f);
        Mouse(false); yield return new WaitForSeconds(0.1f);
        Keys(UnityEngine.InputSystem.Key.E); Mouse(true); yield return null;
        Check("real_e_starts_cleave_and_has_priority_over_click", cleave.IsAttacking && !punch.IsAttacking
            && energy.CurrentEnergy == 60 && health.CurrentHealth == 70,
            new { energy.CurrentEnergy, health.CurrentHealth });
        Keys(); Mouse(false); yield return null;
        Keys(UnityEngine.InputSystem.Key.Q); Mouse(true); yield return null;
        Check("q_and_punch_cannot_overlap_cleave_windup", cleave.IsAttacking && !punch.IsAttacking && energy.CurrentEnergy == 60,
            new { energy.CurrentEnergy });
        Keys(UnityEngine.InputSystem.Key.E); Mouse(false);
        yield return new WaitForSeconds(0.8f);
        Check("holding_e_produces_only_one_strike", health.CurrentHealth == 15 && hits.Count == 2 && energy.CurrentEnergy == 60
            && hits[1].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Cleave && hits[1].ActualDamage == 55,
            new { health.CurrentHealth, energy.CurrentEnergy, events = hits.Count });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Cleave-hit.png"));
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.E); Mouse(true); yield return null;
        Check("cooling_e_does_not_fall_back_to_punch", energy.CurrentEnergy == 60 && !punch.IsAttacking && !cleave.IsAttacking,
            "E request remains rejected until cooldown ends.");
        Keys(); Mouse(false); yield return new WaitForSeconds(0.3f);
        Keys(UnityEngine.InputSystem.Key.E); yield return new WaitForSeconds(0.7f);
        Check("second_e_clamps_actual_damage_and_finishes_duel", health.IsDefeated && hits.Count == 3
            && hits[2].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Cleave && hits[2].ActualDamage == 15
            && energy.CurrentEnergy == 35, new { health.CurrentHealth, energy.CurrentEnergy, events = hits.Count });
        Check("result_cancels_cleave_and_further_requests", !cleave.enabled && !cleave.IsAttacking && !cleave.TryCleave()
            && GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>().Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory
            && energy.CurrentEnergy == 35, "Existing result and restart lifecycle retained.");
        Check("frames_advance", Time.frameCount > startFrame + 30, new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        health.Damaged -= record;
        Clear();
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, method = "Real Sukuna Q/E input and isolated melee windup/reach/LOS/target/lifecycle probes", checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath };
