// Fresh Play mode. Real Q input in the Sukuna prototype loadout plus isolated projectile cases.
if (!Application.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var ability = player.GetComponent<JujutsuDuel.Prototype.DismantleAttack>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/DismantleSlash.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
var events = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
string reportPath = System.IO.Path.GetFullPath("Logs/Dismantle-playtest.json");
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
    {
        if (item != null) { item.SetActive(false); UnityEngine.Object.Destroy(item); }
    }
    objects.Clear();
}
bool Invisible(GameObject item)
{
    return item.GetComponentsInChildren<Renderer>(true).Length == 0
        && item.GetComponentsInChildren<Light>(true).Length == 0
        && item.GetComponentsInChildren<AudioSource>(true).Length == 0
        && item.GetComponentsInChildren<Collider>(true).Length == 0;
}
JujutsuDuel.Prototype.DismantleAttack caster = null;
JujutsuDuel.Prototype.Health target = null;
Transform owner = null;
void Fixture()
{
    var actor = Track(new GameObject("Verification-only slash caster"));
    actor.SetActive(false);
    actor.transform.position = new Vector3(40f, 0f, 40f);
    var ownCollider = actor.AddComponent<CapsuleCollider>();
    ownCollider.center = Vector3.up;
    ownCollider.height = 2f;
    ownCollider.radius = 0.5f;
    caster = actor.AddComponent<JujutsuDuel.Prototype.DismantleAttack>();
    var actorBudget = new SerializedObject(actor.GetComponent<JujutsuDuel.Prototype.CursedEnergy>());
    actorBudget.FindProperty("maximumEnergy").intValue = 100;
    actorBudget.ApplyModifiedPropertiesWithoutUndo();
    owner = actor.transform;
    var origin = new GameObject("Cast Origin");
    origin.transform.SetParent(owner, false);
    origin.transform.localPosition = new Vector3(0f, 1.4f, 0.65f);
    Reference(caster, "castOrigin", origin.transform);
    Reference(caster, "energy", actor.GetComponent<JujutsuDuel.Prototype.CursedEnergy>());
    Reference(caster, "slashPrefab", prefab);
    actor.SetActive(true);
    var victim = Track(new GameObject("Verification-only slash target"));
    victim.transform.position = new Vector3(40f, 0f, 46f);
    target = victim.AddComponent<JujutsuDuel.Prototype.Health>();
    var capsule = victim.AddComponent<CapsuleCollider>();
    capsule.center = Vector3.up;
    capsule.height = 2f;
    capsule.radius = 0.5f;
    Physics.SyncTransforms();
}
JujutsuDuel.Prototype.SpellOrb Shot()
{
    foreach (var shot in UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>())
        if (shot.Owner == owner) return shot;
    return null;
}
GameObject Wall(float z)
{
    var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
    wall.transform.position = new Vector3(40f, 1.4f, z);
    wall.transform.localScale = new Vector3(3f, 3f, 0.02f);
    Physics.SyncTransforms();
    return wall;
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent(); mouse.MakeCurrent();
    System.Action<JujutsuDuel.Prototype.DamageResult> record = hit => events.Add(hit);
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
        Check("flight_asset_has_no_renderers_lights_audio_or_colliders", Invisible(prefab.gameObject),
            "No mesh, line, trail, particles, light, travelling sound or physical projectile body.");
        Fixture();
        bool fired = caster.TryFire(target.transform.position);
        var shot = Shot();
        Check("launch_is_invisible_and_not_an_instant_hit", fired && shot != null && Invisible(shot.gameObject)
            && target.CurrentHealth == 100 && owner.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100,
            new { target.CurrentHealth });
        var duplicateCollider = new GameObject("Extra target hitbox");
        duplicateCollider.transform.SetParent(target.transform, false);
        duplicateCollider.transform.localPosition = Vector3.up;
        duplicateCollider.AddComponent<SphereCollider>().radius = 0.6f;
        Physics.SyncTransforms();
        var hits = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
        target.Damaged += hit => hits.Add(hit);
        bool rejected = !caster.TryFire(target.transform.position);
        yield return new WaitForSeconds(0.3f);
        Check("swept_slash_hits_once_with_common_damage_metadata", hits.Count == 1 && hits[0].ActualDamage == 30
            && hits[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Dismantle && hits[0].Attack.Attacker == owner
            && target.CurrentHealth == 70 && shot == null,
            new { events = hits.Count, target.CurrentHealth });
        Check("cooldown_rejects_duplicate_without_extra_cost", rejected
            && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 85,
            "One paid shot despite duplicate request.");
        caster.enabled = false; caster.enabled = true;
        Check("disable_enable_preserves_paid_cooldown", !caster.TryFire(target.transform.position)
            && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 85, "Cooldown deadline retained.");
        Clear(); yield return null;

        Fixture();
        caster.TryFire(target.transform.position);
        target.transform.position += Vector3.right * 3f;
        owner.rotation = Quaternion.LookRotation(Vector3.right);
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.8f);
        Check("target_can_dodge_and_shot_does_not_home", target.CurrentHealth == 100 && Shot() == null,
            "Moving off the captured line avoids damage; range expiry removes the miss.");
        Clear(); yield return null;

        Fixture(); Wall(43f);
        caster.TryFire(target.transform.position);
        yield return new WaitForSeconds(0.3f);
        Check("thin_wall_blocks_slash_without_defence_bypass", target.CurrentHealth == 100 && Shot() == null,
            new { target.CurrentHealth });
        Clear(); yield return null;
        Fixture(); Wall(40.3f);
        bool blockedLaunch = caster.TryFire(target.transform.position);
        yield return null;
        Check("body_to_cast_origin_wall_blocks_launch", blockedLaunch && target.CurrentHealth == 100 && Shot() == null
            && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 85,
            "Blocked accepted cast spends once and cannot appear beyond the wall.");
        Clear(); yield return null;

        Fixture();
        owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().TrySpend(100);
        Check("insufficient_energy_cannot_fire", !caster.TryFire(target.transform.position) && Shot() == null
            && target.CurrentHealth == 100, "No shot or fallback at zero energy.");
        Clear(); yield return null;
        Fixture();
        var originalPrefab = new SerializedObject(caster).FindProperty("slashPrefab").objectReferenceValue;
        foreach (string kind in new[] { "renderer", "light", "audio" })
        {
            var invalid = Track(UnityEngine.Object.Instantiate(prefab.gameObject));
            invalid.transform.position = new Vector3(1000f, 0f, 1000f);
            if (kind == "renderer") invalid.AddComponent<MeshRenderer>().enabled = false;
            if (kind == "light") invalid.AddComponent<Light>().enabled = false;
            if (kind == "audio") invalid.AddComponent<AudioSource>();
            Reference(caster, "slashPrefab", invalid.GetComponent<JujutsuDuel.Prototype.SpellOrb>());
            Check("path_revealing_" + kind + "_configuration_is_rejected", !caster.TryFire(target.transform.position)
                && owner.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == 100, "No cost for invalid flight asset.");
        }
        Reference(caster, "slashPrefab", originalPrefab);
        caster.TryFire(target.transform.position);
        shot = Shot();
        caster.enabled = false;
        Check("ability_disable_cancels_flight_immediately", shot != null && !shot.IsAvailable,
            "No deferred final hit after cancellation.");
        yield return new WaitForSeconds(0.3f);
        Check("cancelled_slash_cannot_damage_later", target.CurrentHealth == 100 && shot == null, new { target.CurrentHealth });
        Clear(); yield return null;
        Fixture();
        owner.GetComponent<JujutsuDuel.Prototype.Health>().StopReceivingDamage();
        Check("ended_owner_rejects_cast", !caster.TryFire(target.transform.position) && Shot() == null,
            "Frozen actor cannot create a fresh shot.");
        Clear(); yield return null;

        var readerSettings = new SerializedObject(reader);
        readerSettings.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Sukuna;
        readerSettings.ApplyModifiedPropertiesWithoutUndo();
        Mouse(false); Keys(); yield return new WaitForSeconds(0.1f);
        Keys(UnityEngine.InputSystem.Key.Q); Mouse(true); yield return null;
        Check("sukuna_q_spends_15_and_has_priority_over_punch", energy.CurrentEnergy == 85 && !punch.IsAttacking,
            new { energy.CurrentEnergy });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Dismantle-flight.png"));
        Keys(); Mouse(false); yield return null;
        Keys(UnityEngine.InputSystem.Key.Q); Mouse(true); yield return null;
        Check("rejected_q_does_not_fall_back_to_punch", energy.CurrentEnergy == 85 && !punch.IsAttacking,
            new { energy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);
        Check("holding_q_does_not_repeat_after_cooldown", health.CurrentHealth == 70 && events.Count == 1 && energy.CurrentEnergy == 85,
            new { health.CurrentHealth, energy.CurrentEnergy, events = events.Count });
        Keys(); Mouse(false); yield return null;
        Keys(UnityEngine.InputSystem.Key.F); yield return null;
        Check("sukuna_profile_does_not_create_gojo_ingredients", UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>().Length == 0
            && energy.CurrentEnergy == 85, "F does not use Gojo fusion; Sukuna E is verified by the Cleave suite.");
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.Q); yield return new WaitForSeconds(0.7f);
        Check("new_q_after_cooldown_fires_again", health.CurrentHealth == 40 && energy.CurrentEnergy == 70 && events.Count == 2,
            new { health.CurrentHealth, energy.CurrentEnergy });
        Keys(); yield return null;
        Mouse(true); yield return null;
        Keys(UnityEngine.InputSystem.Key.Q); yield return null;
        Check("punch_windup_blocks_dismantle_without_cost", punch.IsAttacking && energy.CurrentEnergy == 70,
            new { energy.CurrentEnergy });
        Mouse(false); yield return new WaitForSeconds(0.5f);
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.Q); yield return new WaitForSeconds(0.7f);
        Keys(); yield return null;
        Keys(UnityEngine.InputSystem.Key.Q); yield return new WaitForSeconds(0.7f);
        Check("real_q_sequence_finishes_duel_with_correct_actual_damage", health.IsDefeated && events.Count == 4
            && events[3].ActualDamage == 10 && events[3].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Dismantle
            && energy.CurrentEnergy == 40 && GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>().Outcome
                == JujutsuDuel.Prototype.DuelOutcome.Victory, new { health.CurrentHealth, energy.CurrentEnergy, events = events.Count });
        Check("match_end_disables_ability_and_clears_flight", !ability.enabled && !ability.TryFire(dummy.transform.position)
            && energy.CurrentEnergy == 40 && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>().Length == 0,
            "Sukuna attack obeys existing result/KO lifecycle.");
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
        { completed, method = "Sukuna Q input with real invisible SpellOrb prefab, cost/cooldown and isolated geometry/configuration probes", checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath };
