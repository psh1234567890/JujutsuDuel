// Fresh Play mode: Q/E ingredients -> F fusion -> held result -> separate F launch.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}

var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
// Explicit runtime Gojo fixture; preserve the user's saved character selection.
var profileSettings = new SerializedObject(reader);
profileSettings.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Gojo;
profileSettings.ApplyModifiedPropertiesWithoutUndo();
var readerSettings = new SerializedObject(reader);
var ao = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("aoSpell").objectReferenceValue;
var aka = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("akaSpell").objectReferenceValue;
var fusion = player.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var controller = player.GetComponent<CharacterController>();
var anchor = player.transform.Find("Murasaki Hand Anchor");
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var reaction = dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/MurasakiOrb.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var camera = Camera.main;
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Murasaki-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid output location.");
}

void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}

int OrbCount()
{
    return UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>().Length;
}

void Reference(Component component, string field, UnityEngine.Object value)
{
    var serialized = new SerializedObject(component);
    serialized.FindProperty(field).objectReferenceValue = value;
    serialized.ApplyModifiedProperties();
}

// Isolated actors exercise invalid references and lifecycle without resetting game resources.
GameObject CreateProbe()
{
    var actor = new GameObject("Verification-only fusion owner");
    actor.SetActive(false);
    actor.transform.position = new Vector3(6f, 0f, -6f);
    var actorEnergy = actor.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
    var actorBudget = new SerializedObject(actorEnergy);
    actorBudget.FindProperty("maximumEnergy").intValue = 100;
    actorBudget.ApplyModifiedPropertiesWithoutUndo();
    var actorAo = actor.AddComponent<JujutsuDuel.Prototype.HeldSpell>();
    var actorAka = actor.AddComponent<JujutsuDuel.Prototype.HeldSpell>();
    var actorFusion = actor.AddComponent<JujutsuDuel.Prototype.MurasakiSpell>();
    var hand = new GameObject("Hand");
    hand.transform.SetParent(actor.transform, false);
    hand.transform.localPosition = new Vector3(0f, 1.4f, 1f);
    foreach (var spell in new[] { actorAo, actorAka })
    {
        Reference(spell, "energy", actorEnergy);
        Reference(spell, "handAnchor", hand.transform);
        Reference(spell, "fusionSpell", actorFusion);
    }
    Reference(actorAo, "orbPrefab", new SerializedObject(ao).FindProperty("orbPrefab").objectReferenceValue);
    Reference(actorAka, "orbPrefab", new SerializedObject(aka).FindProperty("orbPrefab").objectReferenceValue);
    Reference(actorFusion, "aoSpell", actorAo);
    Reference(actorFusion, "akaSpell", actorAka);
    Reference(actorFusion, "handAnchor", hand.transform);
    Reference(actorFusion, "orbPrefab", prefab);
    actor.SetActive(true);
    return actor;
}

System.Collections.IEnumerator Verify()
{
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    int startFrame = Time.frameCount;
    bool completed = false;
    GameObject wall = null;
    GameObject contact = null;
    GameObject extraCollider = null;
    GameObject probe = null;
    Vector3 aim = dummy.transform.position;

    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        keyboard.MakeCurrent();
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }

    void Mouse(bool down, Vector3 aimPoint)
    {
        aim = aimPoint;
        mouse.MakeCurrent();
        Vector3 screen = camera.WorldToScreenPoint(aimPoint);
        var state = new UnityEngine.InputSystem.LowLevel.MouseState
        {
            position = new Vector2(screen.x, screen.y)
        };
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down));
    }

    void Place(Vector3 position, Vector3 aimPoint)
    {
        Keys();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(position,
            Quaternion.LookRotation(Vector3.ProjectOnPlane(aimPoint - position, Vector3.up)));
        controller.enabled = true;
        camera.transform.position = position + new Vector3(0f, 11f, -10f);
        camera.transform.LookAt(position + Vector3.up * 0.9f);
        Mouse(false, aimPoint);
        Physics.SyncTransforms();
    }

    System.Collections.IEnumerator Tap(params UnityEngine.InputSystem.Key[] keys)
    {
        Keys(keys);
        yield return null;
        Keys();
        yield return null;
    }

    try
    {
        Place(new Vector3(0f, 0f, -4f), aim);
        yield return new WaitForSeconds(0.2f);
        Check("starts_empty_and_fully_resourced", fusion.State == JujutsuDuel.Prototype.SpellState.Empty
            && OrbCount() == 0 && energy.CurrentEnergy == 100,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        Check("scene_fusion_references", readerSettings.FindProperty("murasakiSpell").objectReferenceValue == fusion
            && new SerializedObject(punch).FindProperty("murasakiSpell").objectReferenceValue == fusion
            && new SerializedObject(ao).FindProperty("fusionSpell").objectReferenceValue == fusion
            && new SerializedObject(aka).FindProperty("fusionSpell").objectReferenceValue == fusion,
            "Input, punch and both ingredient blockers are wired.");
        yield return Tap(UnityEngine.InputSystem.Key.F);
        Check("f_without_ingredients_does_nothing", fusion.State == JujutsuDuel.Prototype.SpellState.Empty
            && OrbCount() == 0 && energy.CurrentEnergy == 100,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.Q);
        var firstAo = ao.ActiveOrb;
        yield return Tap(UnityEngine.InputSystem.Key.F);
        Check("one_ingredient_cannot_fuse_or_be_consumed", ao.State == JujutsuDuel.Prototype.SpellState.Holding
            && System.Object.ReferenceEquals(firstAo, ao.ActiveOrb) && aka.State == JujutsuDuel.Prototype.SpellState.Empty
            && fusion.State == JujutsuDuel.Prototype.SpellState.Empty && energy.CurrentEnergy == 75,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.E);
        var firstAka = aka.ActiveOrb;
        Check("two_ingredients_remain_separate_until_f", OrbCount() == 2 && energy.CurrentEnergy == 50
            && fusion.State == JujutsuDuel.Prototype.SpellState.Empty, new { energy.CurrentEnergy, orbs = OrbCount() });

        Keys(UnityEngine.InputSystem.Key.F, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        yield return new WaitForSeconds(0.25f);
        var held = fusion.ActiveOrb;
        Check("f_takes_priority_over_same_frame_q_e", fusion.State == JujutsuDuel.Prototype.SpellState.Holding
            && OrbCount() == 1 && energy.CurrentEnergy == 50,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        Check("ingredients_destroyed_and_state_released", firstAo == null && firstAka == null
            && ao.ActiveOrb == null && aka.ActiveOrb == null
            && ao.State == JujutsuDuel.Prototype.SpellState.Empty && aka.State == JujutsuDuel.Prototype.SpellState.Empty,
            "Both paid ingredients were consumed; only the result remains.");
        Check("result_is_held_at_center_anchor", held.transform.parent == anchor
            && Vector3.Distance(held.transform.position, anchor.position) < 0.001f,
            new { parent = held.transform.parent.name });
        yield return new WaitForSeconds(0.5f);
        Check("held_f_never_auto_launches_or_repeats_fusion", fusion.State == JujutsuDuel.Prototype.SpellState.Holding
            && System.Object.ReferenceEquals(held, fusion.ActiveOrb) && OrbCount() == 1
            && energy.CurrentEnergy == 50 && health.CurrentHealth == 100,
            new { energy.CurrentEnergy, health.CurrentHealth, orbs = OrbCount() });
        Color purple = held.GetComponentInChildren<Renderer>().sharedMaterial.GetColor("_BaseColor");
        Check("purple_result_has_no_contact_collider", purple.r > 0.4f && purple.b > 0.9f && purple.g < 0.2f
            && held.GetComponentsInChildren<Collider>().Length == 0 && held.GetComponent<Rigidbody>() == null,
            new { purple.r, purple.g, purple.b });

        Vector3 beforeMove = player.transform.position;
        Keys(UnityEngine.InputSystem.Key.D);
        yield return new WaitForSeconds(0.3f);
        Keys();
        Check("held_result_follows_movement", player.transform.position.x - beforeMove.x > 0.7f
            && Vector3.Distance(held.transform.position, anchor.position) < 0.001f,
            new { distanceX = player.transform.position.x - beforeMove.x });
        Vector3 sideAim = new Vector3(5f, 0f, 2f);
        Mouse(false, sideAim);
        yield return new WaitForSeconds(0.3f);
        float facingDot = Vector3.Dot(player.transform.forward,
            Vector3.ProjectOnPlane(sideAim - player.transform.position, Vector3.up).normalized);
        Check("aiming_works_while_holding_murasaki", facingDot > 0.98f
            && Vector3.Distance(held.transform.position, anchor.position) < 0.001f,
            new { facingDot });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Murasaki-holding.png"));
        yield return Tap(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        Check("q_e_cannot_recreate_materials_while_result_is_held", OrbCount() == 1 && energy.CurrentEnergy == 50
            && ao.ActiveOrb == null && aka.ActiveOrb == null, new { energy.CurrentEnergy, orbs = OrbCount() });
        Check("ingredient_api_also_blocks_during_result", !ao.TryToggle(aim) && !aka.TryToggle(aim)
            && energy.CurrentEnergy == 50, new { energy.CurrentEnergy });
        Mouse(true, aim);
        yield return new WaitForSeconds(0.12f);
        Check("held_result_blocks_basic_punch", !punch.IsAttacking && energy.CurrentEnergy == 50,
            new { punch.IsAttacking, energy.CurrentEnergy });
        Mouse(false, aim);
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return null;
        Mouse(true, aim);
        yield return new WaitForSeconds(0.12f);
        Check("held_result_blocks_empowered_punch_before_cost", !punch.IsAttacking && energy.CurrentEnergy == 50,
            new { punch.IsAttacking, energy.CurrentEnergy });
        Mouse(false, aim);
        Keys();
        contact = new GameObject("Verification-only held fusion contact");
        contact.transform.position = held.transform.position;
        var contactHealth = contact.AddComponent<JujutsuDuel.Prototype.Health>();
        contact.AddComponent<JujutsuDuel.Prototype.DummyHitReaction>();
        contact.AddComponent<BoxCollider>().size = Vector3.one * 0.1f;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.15f);
        Check("held_murasaki_never_deals_contact_damage", contactHealth.CurrentHealth == 100,
            new { contactHealth.CurrentHealth });
        UnityEngine.Object.Destroy(contact);
        yield return null;

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        extraCollider = new GameObject("Verification-only extra fusion target collider");
        extraCollider.transform.SetParent(dummy.transform, false);
        extraCollider.transform.localPosition = Vector3.up * 1.4f;
        extraCollider.AddComponent<SphereCollider>().radius = 0.6f;
        Physics.SyncTransforms();
        Vector3 origin = held.transform.position;
        Vector3 direction = Vector3.ProjectOnPlane(aim - origin, Vector3.up).normalized;
        yield return Tap(UnityEngine.InputSystem.Key.F);
        Check("separate_f_launches_same_result_for_no_extra_cost", fusion.State == JujutsuDuel.Prototype.SpellState.Flying
            && System.Object.ReferenceEquals(held, fusion.ActiveOrb) && held.transform.parent == null
            && energy.CurrentEnergy == 50 && OrbCount() == 1,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.F, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        Check("f_during_flight_cannot_duplicate_or_spend", OrbCount() == 1 && energy.CurrentEnergy == 50,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        Check("q_e_blocked_until_flying_result_is_gone", ao.ActiveOrb == null && aka.ActiveOrb == null
            && OrbCount() == 1 && energy.CurrentEnergy == 50, new { energy.CurrentEnergy, orbs = OrbCount() });
        Mouse(false, new Vector3(-6f, 0f, -3f));
        yield return new WaitForSeconds(0.1f);
        float flightDot = Vector3.Dot((held.transform.position - origin).normalized, direction);
        Check("murasaki_flight_is_fixed_without_homing", flightDot > 0.995f, new { flightDot });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Murasaki-flight.png"));
        yield return new WaitForSeconds(0.8f);
        Check("one_result_deals_80_once_even_with_extra_collider", health.CurrentHealth == 20 && reaction.HitCount == 1
            && OrbCount() == 0 && fusion.State == JujutsuDuel.Prototype.SpellState.Empty,
            new { health.CurrentHealth, reaction.HitCount, orbs = OrbCount() });
        UnityEngine.Object.Destroy(extraCollider);
        yield return null;

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        yield return Tap(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        Check("ingredients_unlock_after_result_removal", ao.State == JujutsuDuel.Prototype.SpellState.Holding
            && aka.State == JujutsuDuel.Prototype.SpellState.Holding && energy.CurrentEnergy == 0 && OrbCount() == 2,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.F);
        Check("paid_ingredients_can_fuse_at_zero_energy", fusion.State == JujutsuDuel.Prototype.SpellState.Holding
            && energy.CurrentEnergy == 0 && OrbCount() == 1 && ao.ActiveOrb == null && aka.ActiveOrb == null,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Murasaki-held-at-zero.png"));
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only thin Murasaki wall";
        wall.transform.position = new Vector3(0f, 1.4f, 0f);
        wall.transform.localScale = new Vector3(3f, 2.8f, 0.02f);
        Physics.SyncTransforms();
        yield return Tap(UnityEngine.InputSystem.Key.F);
        Check("held_result_can_launch_at_zero_energy", fusion.State == JujutsuDuel.Prototype.SpellState.Flying
            && energy.CurrentEnergy == 0, new { state = fusion.State.ToString(), energy.CurrentEnergy });
        yield return new WaitForSeconds(0.8f);
        Check("thin_wall_blocks_result_and_no_ingredients_survive", health.CurrentHealth == 20 && reaction.HitCount == 1
            && OrbCount() == 0 && fusion.State == JujutsuDuel.Prototype.SpellState.Empty,
            new { health.CurrentHealth, reaction.HitCount, orbs = OrbCount() });
        UnityEngine.Object.Destroy(wall);
        yield return null;
        yield return Tap(UnityEngine.InputSystem.Key.F);
        Check("empty_f_cannot_create_a_free_result_at_zero", energy.CurrentEnergy == 0 && OrbCount() == 0,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        Mouse(true, aim);
        yield return new WaitForSeconds(0.5f);
        Check("basic_punch_unlocks_after_result_removal", health.IsDefeated && reaction.HitCount == 2
            && energy.CurrentEnergy == 0, new { health.CurrentHealth, reaction.HitCount, energy.CurrentEnergy });
        Mouse(false, aim);

        probe = CreateProbe();
        var probeHands = probe.GetComponents<JujutsuDuel.Prototype.HeldSpell>();
        var probeFusion = probe.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
        var probeEnergy = probe.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
        Vector3 probeAim = new Vector3(6f, 0f, 6f);
        probeHands[0].TryToggle(probeAim);
        probeHands[1].TryToggle(probeAim);
        probeHands[0].TryToggle(probeAim);
        var remainingAka = probeHands[1].ActiveOrb;
        bool rejectedFlying = !probeFusion.TryToggle(probeAim);
        Check("a_flying_ingredient_cannot_fuse_or_consume_held_partner", rejectedFlying
            && probeHands[0].State == JujutsuDuel.Prototype.SpellState.Flying
            && probeHands[1].State == JujutsuDuel.Prototype.SpellState.Holding
            && System.Object.ReferenceEquals(remainingAka, probeHands[1].ActiveOrb)
            && probeEnergy.CurrentEnergy == 50 && OrbCount() == 2,
            new { probeEnergy.CurrentEnergy, orbs = OrbCount() });
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only persistent ingredient wall";
        wall.transform.position = new Vector3(6f, 1.4f, -2f);
        wall.transform.localScale = new Vector3(2f, 2.8f, 0.02f);
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.5f);
        Check("persistent_ao_cannot_fuse_or_consume_held_aka", probeHands[0].State
            == JujutsuDuel.Prototype.SpellState.Persistent && !probeFusion.TryToggle(probeAim)
            && probeHands[1].State == JujutsuDuel.Prototype.SpellState.Holding
            && System.Object.ReferenceEquals(remainingAka, probeHands[1].ActiveOrb)
            && probeEnergy.CurrentEnergy == 50 && OrbCount() == 2,
            new { state = probeHands[0].State.ToString(), probeEnergy.CurrentEnergy, orbs = OrbCount() });
        // Ao still occupies its hand slot until the field expires.
        float aoExpiryDeadline = Time.time + 5.5f;
        while (probeHands[0].State != JujutsuDuel.Prototype.SpellState.Empty && Time.time < aoExpiryDeadline)
        {
            yield return null;
        }
        UnityEngine.Object.Destroy(wall);
        yield return null;
        probeHands[0].TryToggle(probeAim);
        Reference(probeFusion, "orbPrefab", null);
        bool rejectedMissingPrefab = !probeFusion.TryToggle(probeAim);
        Check("missing_result_prefab_preserves_both_ingredients", rejectedMissingPrefab
            && probeHands[0].State == JujutsuDuel.Prototype.SpellState.Holding
            && probeHands[1].State == JujutsuDuel.Prototype.SpellState.Holding
            && probeEnergy.CurrentEnergy == 25 && OrbCount() == 2,
            new { probeEnergy.CurrentEnergy, orbs = OrbCount() });
        Reference(probeFusion, "orbPrefab", prefab);
        Reference(probeFusion, "akaSpell", probeHands[0]);
        Check("one_hand_reference_cannot_supply_both_ingredients", !probeFusion.TryToggle(probeAim)
            && OrbCount() == 2 && probeEnergy.CurrentEnergy == 25,
            new { probeEnergy.CurrentEnergy, orbs = OrbCount() });
        Reference(probeFusion, "akaSpell", probeHands[1]);
        var consumedAo = probeHands[0].ActiveOrb;
        var consumedAka = probeHands[1].ActiveOrb;
        bool fused = probeFusion.TryToggle(probeAim);
        Check("consumed_ingredients_are_disabled_in_same_call", fused
            && !consumedAo.gameObject.activeSelf && !consumedAka.gameObject.activeSelf
            && probeHands[0].ActiveOrb == null && probeHands[1].ActiveOrb == null
            && OrbCount() == 1 && probeEnergy.CurrentEnergy == 25,
            new { probeEnergy.CurrentEnergy, orbs = OrbCount() });
        yield return null;
        Check("consumed_objects_are_destroyed_after_frame", consumedAo == null && consumedAka == null,
            "No inactive ingredient objects remain.");
        probeFusion.enabled = false;
        yield return null;
        Check("component_disable_cleans_up_held_result", OrbCount() == 0
            && probeFusion.State == JujutsuDuel.Prototype.SpellState.Empty,
            new { orbs = OrbCount() });
        Check("disabled_fusion_cannot_create_again", !probeFusion.TryToggle(probeAim),
            "Disabled component rejects requests.");
        UnityEngine.Object.Destroy(probe);
        yield return null;

        probe = CreateProbe();
        probeHands = probe.GetComponents<JujutsuDuel.Prototype.HeldSpell>();
        probeFusion = probe.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
        probeHands[0].TryToggle(probeAim);
        probeHands[1].TryToggle(probeAim);
        probeFusion.TryToggle(probeAim);
        probeFusion.TryToggle(probeAim);
        var detached = probeFusion.ActiveOrb;
        Check("lifecycle_probe_result_is_detached_in_flight", detached != null && detached.IsLaunched
            && detached.transform.parent == null, new { isDetached = detached.transform.parent == null });
        probe.SetActive(false);
        yield return null;
        Check("owner_disable_removes_flying_result", detached == null && OrbCount() == 0,
            new { orbs = OrbCount() });
        UnityEngine.Object.Destroy(probe);
        yield return null;
        Check("no_orbs_remain", OrbCount() == 0, new { orbs = OrbCount() });
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        if (wall != null)
        {
            UnityEngine.Object.Destroy(wall);
        }
        if (contact != null)
        {
            UnityEngine.Object.Destroy(contact);
        }
        if (extraCollider != null)
        {
            UnityEngine.Object.Destroy(extraCollider);
        }
        if (probe != null)
        {
            UnityEngine.Object.Destroy(probe);
        }
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added)
        {
            previousKeyboard.MakeCurrent();
        }
        if (previousMouse != null && previousMouse.added)
        {
            previousMouse.MakeCurrent();
        }
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Synthetic Q/E/F and punch input; isolated invalid-reference/lifecycle probes",
            completed,
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Murasaki verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
