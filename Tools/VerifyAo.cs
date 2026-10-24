// Fresh Play mode. Q input through holding, flight, one impact and a temporary Ao field.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}

var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
// This suite exercises Gojo input; change only the Play instance, never the saved selection.
var profileSettings = new SerializedObject(reader);
profileSettings.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Gojo;
profileSettings.ApplyModifiedPropertiesWithoutUndo();
var controller = player.GetComponent<CharacterController>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var spell = (JujutsuDuel.Prototype.HeldSpell)new SerializedObject(reader)
    .FindProperty("aoSpell").objectReferenceValue;
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var anchor = player.transform.Find("Ao Hand Anchor");
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var reaction = dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var camera = Camera.main;
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/AoOrb.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Ao-playtest.json");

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

System.Collections.IEnumerator Verify()
{
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    GameObject wall = null;
    GameObject contactProbe = null;
    JujutsuDuel.Prototype.SpellOrb probeOrb = null;
    GameObject lifecycleOwner = null;
    Vector3 aim = dummy.transform.position;
    int startFrame = Time.frameCount;
    bool completed = false;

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

    System.Collections.IEnumerator TapQ()
    {
        Keys(UnityEngine.InputSystem.Key.Q);
        yield return null;
        Keys();
        yield return null;
    }

    try
    {
        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        Check("starts_empty", spell.State == JujutsuDuel.Prototype.SpellState.Empty
            && OrbCount() == 0 && energy.CurrentEnergy == 100,
            new { state = spell.State.ToString(), orbs = OrbCount(), energy.CurrentEnergy });
        Check("scene_references", new SerializedObject(reader).FindProperty("aoSpell")
            .objectReferenceValue == spell
            && new SerializedObject(punch).FindProperty("aoSpell").objectReferenceValue == spell
            && new SerializedObject(spell).FindProperty("orbPrefab").objectReferenceValue == prefab,
            "Input, punch guard and prefab are connected.");
        Check("only_ao_has_three_second_persistence", Mathf.Approximately(new SerializedObject(prefab)
            .FindProperty("persistenceDuration").floatValue, 3f)
            && new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Prototype/AkaOrb.prefab").GetComponent<JujutsuDuel.Prototype.SpellOrb>())
                .FindProperty("persistenceDuration").floatValue == 0f
            && new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Prototype/MurasakiOrb.prefab").GetComponent<JujutsuDuel.Prototype.SpellOrb>())
                .FindProperty("persistenceDuration").floatValue == 0f,
            "Ao=3 seconds, Aka=0, hand-fused Murasaki=0; no scene overrides.");

        Mouse(true, aim);
        yield return null;
        yield return TapQ();
        Check("punch_recovery_blocks_generation_without_cost", spell.State
            == JujutsuDuel.Prototype.SpellState.Empty && energy.CurrentEnergy == 100,
            new { state = spell.State.ToString(), energy.CurrentEnergy });
        Mouse(false, aim);
        yield return new WaitForSeconds(0.5f);

        Keys(UnityEngine.InputSystem.Key.Q);
        yield return new WaitForSeconds(0.25f);
        Check("first_q_creates_and_holds", spell.State == JujutsuDuel.Prototype.SpellState.Holding
            && OrbCount() == 1 && energy.CurrentEnergy == 75
            && spell.ActiveOrb.transform.parent == anchor,
            new { state = spell.State.ToString(), orbs = OrbCount(), energy.CurrentEnergy });
        var heldOrb = spell.ActiveOrb;
        yield return new WaitForSeconds(0.5f);
        Check("holding_q_does_not_auto_launch_or_charge_again", spell.State
            == JujutsuDuel.Prototype.SpellState.Holding && energy.CurrentEnergy == 75
            && health.CurrentHealth == 100 && System.Object.ReferenceEquals(spell.ActiveOrb, heldOrb),
            new { state = spell.State.ToString(), energy.CurrentEnergy, health.CurrentHealth });
        Check("held_orb_has_no_physical_collider", spell.ActiveOrb.GetComponentsInChildren<Collider>()
            .Length == 0 && spell.ActiveOrb.GetComponent<Rigidbody>() == null,
            "The held visual does not cause collision or trigger damage.");

        Vector3 beforeMove = player.transform.position;
        Keys(UnityEngine.InputSystem.Key.D);
        yield return new WaitForSeconds(0.3f);
        Keys();
        Check("movement_keeps_orb_at_hand", player.transform.position.x - beforeMove.x > 0.7f
            && spell.State == JujutsuDuel.Prototype.SpellState.Holding
            && Vector3.Distance(spell.ActiveOrb.transform.position, anchor.position) < 0.001f,
            new { distanceX = player.transform.position.x - beforeMove.x,
                handError = Vector3.Distance(spell.ActiveOrb.transform.position, anchor.position) });
        Vector3 sideAim = new Vector3(5f, 0f, 2f);
        Mouse(false, sideAim);
        yield return new WaitForSeconds(0.3f);
        float facingDot = Vector3.Dot(player.transform.forward,
            Vector3.ProjectOnPlane(sideAim - player.transform.position, Vector3.up).normalized);
        Check("aiming_works_while_holding", facingDot > 0.98f
            && Vector3.Distance(spell.ActiveOrb.transform.position, anchor.position) < 0.001f,
            new { facingDot });

        Mouse(true, sideAim);
        yield return new WaitForSeconds(0.12f);
        Check("held_orb_blocks_basic_punch", !punch.IsAttacking && energy.CurrentEnergy == 75,
            new { punch.IsAttacking, energy.CurrentEnergy });
        Mouse(false, sideAim);
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(0.08f);
        Mouse(true, sideAim);
        yield return new WaitForSeconds(0.12f);
        Check("held_orb_blocks_empowered_punch_without_cost", !punch.IsAttacking
            && energy.CurrentEnergy == 75,
            new { punch.IsAttacking, energy.CurrentEnergy });
        Keys();
        Mouse(false, sideAim);
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Ao-holding.png"));

        contactProbe = new GameObject("Verification-only held contact");
        contactProbe.transform.position = spell.ActiveOrb.transform.position;
        var probeHealth = contactProbe.AddComponent<JujutsuDuel.Prototype.Health>();
        contactProbe.AddComponent<JujutsuDuel.Prototype.DummyHitReaction>();
        contactProbe.AddComponent<BoxCollider>().size = Vector3.one * 0.12f;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.15f);
        Check("held_contact_never_deals_damage", probeHealth.CurrentHealth == 100
            && spell.State == JujutsuDuel.Prototype.SpellState.Holding,
            new { health = probeHealth.CurrentHealth });
        UnityEngine.Object.Destroy(contactProbe);
        yield return null;

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        Vector3 launchPosition = spell.ActiveOrb.transform.position;
        Vector3 launchDirection = Vector3.ProjectOnPlane(dummy.transform.position - launchPosition,
            Vector3.up).normalized;
        yield return TapQ();
        Check("second_q_launches_same_instance_without_cost", spell.State
            == JujutsuDuel.Prototype.SpellState.Flying && System.Object.ReferenceEquals(spell.ActiveOrb, heldOrb)
            && spell.ActiveOrb.transform.parent == null && anchor.childCount == 0
            && OrbCount() == 1 && energy.CurrentEnergy == 75,
            new { state = spell.State.ToString(), orbs = OrbCount(), energy.CurrentEnergy });
        yield return TapQ();
        yield return new WaitForSeconds(0.08f);
        Check("q_during_flight_cannot_duplicate_or_charge", spell.State
            == JujutsuDuel.Prototype.SpellState.Flying && OrbCount() == 1 && energy.CurrentEnergy == 75,
            new { orbs = OrbCount(), energy.CurrentEnergy });
        Mouse(false, new Vector3(6f, 0f, -3f));
        yield return new WaitForSeconds(0.12f);
        Vector3 displacement = spell.ActiveOrb.transform.position - launchPosition;
        float flightDot = Vector3.Dot(displacement.normalized, launchDirection);
        Check("flight_keeps_its_direction_after_aim_changes", flightDot > 0.995f,
            new { flightDot, distance = displacement.magnitude });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Ao-flight.png"));
        yield return new WaitForSeconds(0.8f);
        Check("hit_deals_40_once_and_keeps_same_orb_as_field", health.CurrentHealth == 60
            && reaction.HitCount == 1 && OrbCount() == 1
            && spell.State == JujutsuDuel.Prototype.SpellState.Persistent && energy.CurrentEnergy == 75
            && System.Object.ReferenceEquals(spell.ActiveOrb, heldOrb) && heldOrb.transform.parent == null,
            new { health.CurrentHealth, reaction.HitCount, orbs = OrbCount(), energy.CurrentEnergy });
        Vector3 fieldPosition = heldOrb.transform.position;
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Ao-persistent-target.png"));
        yield return TapQ();
        Check("q_during_persistence_cannot_duplicate_relaunch_or_spend", OrbCount() == 1
            && System.Object.ReferenceEquals(spell.ActiveOrb, heldOrb) && energy.CurrentEnergy == 75
            && spell.State == JujutsuDuel.Prototype.SpellState.Persistent,
            new { state = spell.State.ToString(), orbs = OrbCount(), energy.CurrentEnergy });
        Keys(UnityEngine.InputSystem.Key.D);
        Mouse(false, new Vector3(-6f, 0f, -3f));
        yield return new WaitForSeconds(0.25f);
        Keys();
        Check("persistent_field_stays_at_impact_without_damage_ticks", Vector3.Distance(
            heldOrb.transform.position, fieldPosition) < 0.001f && health.CurrentHealth == 60
            && reaction.HitCount == 1, new { positionError = Vector3.Distance(
                heldOrb.transform.position, fieldPosition), health.CurrentHealth, reaction.HitCount });
        Mouse(true, aim);
        yield return new WaitForSeconds(0.05f);
        Check("persistent_field_does_not_add_a_punch_lock", punch.IsAttacking && energy.CurrentEnergy == 75,
            new { punch.IsAttacking, energy.CurrentEnergy });
        Mouse(false, aim);
        yield return new WaitForSeconds(3.1f);
        Check("enemy_impact_field_expires_without_another_hit", heldOrb == null && OrbCount() == 0
            && spell.State == JujutsuDuel.Prototype.SpellState.Empty
            && health.CurrentHealth == 60 && reaction.HitCount == 1,
            new { state = spell.State.ToString(), orbs = OrbCount(), health.CurrentHealth, reaction.HitCount });

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        yield return TapQ();
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only thin Ao wall";
        wall.transform.position = new Vector3(0f, 1.4f, 0f);
        wall.transform.localScale = new Vector3(3f, 2.8f, 0.02f);
        Physics.SyncTransforms();
        yield return TapQ();
        float impactDeadline = Time.time + 1.5f;
        while (spell.State == JujutsuDuel.Prototype.SpellState.Flying && Time.time < impactDeadline)
        {
            yield return null;
        }
        var wallField = spell.ActiveOrb;
        float observedImpactAt = Time.time;
        Check("thin_wall_blocks_projectile", health.CurrentHealth == 60 && reaction.HitCount == 1
            && OrbCount() == 1 && energy.CurrentEnergy == 50
            && spell.State == JujutsuDuel.Prototype.SpellState.Persistent,
            new { health.CurrentHealth, orbs = OrbCount(), energy.CurrentEnergy });
        float expectedZ = wall.GetComponent<Collider>().bounds.min.z
            - new SerializedObject(prefab).FindProperty("radius").floatValue;
        Check("field_center_stops_at_swept_contact_before_thin_wall", wallField != null
            && Mathf.Abs(wallField.transform.position.z - expectedZ) < 0.02f,
            new { z = wallField == null ? 999f : wallField.transform.position.z, expectedZ });
        Vector3 wallPosition = wallField.transform.position;
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Ao-persistent-wall.png"));
        yield return null;
        UnityEngine.Object.Destroy(wall);
        yield return null;
        yield return new WaitForSeconds(2f);
        Check("field_survives_two_seconds_without_attaching_to_hit_object", wallField != null
            && wallField.IsPersistent && Vector3.Distance(wallField.transform.position, wallPosition) < 0.001f,
            new { fieldAlive = wallField != null, elapsed = Time.time - observedImpactAt });
        yield return TapQ();
        while (wallField != null && Time.time - observedImpactAt < 3.6f)
        {
            yield return null;
        }
        float observedLifetime = Time.time - observedImpactAt;
        Check("three_second_lifetime_expires_and_rejected_q_does_not_extend_it", wallField == null
            && OrbCount() == 0 && observedLifetime >= 2.8f && observedLifetime <= 3.35f
            && energy.CurrentEnergy == 50, new { observedLifetime, energy.CurrentEnergy, orbs = OrbCount() });

        Place(new Vector3(-8f, 0f, -8f), new Vector3(-3f, 0f, -3f));
        yield return new WaitForSeconds(0.2f);
        yield return TapQ();
        yield return TapQ();
        yield return new WaitForSeconds(2f);
        Check("range_exhaustion_cleans_up_a_miss", health.CurrentHealth == 60
            && OrbCount() == 0 && spell.State == JujutsuDuel.Prototype.SpellState.Empty
            && energy.CurrentEnergy == 25,
            new { health.CurrentHealth, orbs = OrbCount(), energy.CurrentEnergy });

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        yield return TapQ();
        Check("last_creation_cost_can_leave_zero_energy_while_holding", energy.CurrentEnergy == 0
            && spell.State == JujutsuDuel.Prototype.SpellState.Holding && OrbCount() == 1,
            new { state = spell.State.ToString(), energy.CurrentEnergy });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Ao-held-at-zero.png"));
        yield return TapQ();
        yield return new WaitForSeconds(0.8f);
        Check("held_orb_can_launch_with_zero_energy", energy.CurrentEnergy == 0
            && health.CurrentHealth == 20 && reaction.HitCount == 2 && OrbCount() == 1
            && spell.State == JujutsuDuel.Prototype.SpellState.Persistent,
            new { health.CurrentHealth, energy.CurrentEnergy, reaction.HitCount });
        yield return new WaitForSeconds(3.1f);
        yield return TapQ();
        Check("insufficient_energy_cannot_create_orb", energy.CurrentEnergy == 0 && OrbCount() == 0
            && spell.State == JujutsuDuel.Prototype.SpellState.Empty
            && GameObject.Find("Prototype HUD/Cursed Energy/Status").GetComponent<TMPro.TMP_Text>()
                .text == "NEED ENERGY",
            new { state = spell.State.ToString(), energy.CurrentEnergy });

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        Mouse(true, aim);
        yield return new WaitForSeconds(0.5f);
        Check("punch_unlocks_after_orb_is_gone", health.IsDefeated && reaction.HitCount == 3
            && energy.CurrentEnergy == 0,
            new { health.CurrentHealth, reaction.HitCount, energy.CurrentEnergy });

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        probeOrb = UnityEngine.Object.Instantiate(prefab);
        probeOrb.transform.position = player.transform.position + Vector3.up * 1.4f;
        probeOrb.Initialize(player.transform);
        probeOrb.Launch(Vector3.back);
        yield return new WaitForSeconds(0.04f);
        Check("projectile_ignores_its_owner", probeOrb != null && probeOrb.IsLaunched,
            new { survivesOwnerOverlap = probeOrb != null });
        if (probeOrb != null) UnityEngine.Object.Destroy(probeOrb.gameObject);
        yield return null;

        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only owner-to-hand blocker";
        wall.transform.position = new Vector3(-0.325f, player.transform.position.y + 1.4f, -3.775f);
        wall.transform.localScale = new Vector3(0.04f, 2f, 0.3f);
        Physics.SyncTransforms();
        probeOrb = UnityEngine.Object.Instantiate(prefab);
        probeOrb.transform.position = anchor.position;
        probeOrb.Initialize(player.transform);
        probeOrb.Launch(Vector3.forward);
        UnityEngine.Object.Destroy(wall);
        yield return null;
        Check("hand_cannot_launch_from_far_side_of_a_wall", probeOrb == null,
            new { consumedByBlocker = probeOrb == null });

        lifecycleOwner = new GameObject("Verification-only persistent Ao owner");
        lifecycleOwner.SetActive(false);
        lifecycleOwner.transform.position = new Vector3(7f, 0f, -6f);
        var lifecycleEnergy = lifecycleOwner.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
        var lifecycleBudget = new SerializedObject(lifecycleEnergy);
        lifecycleBudget.FindProperty("maximumEnergy").intValue = 100;
        lifecycleBudget.ApplyModifiedPropertiesWithoutUndo();
        var lifecycleSpell = lifecycleOwner.AddComponent<JujutsuDuel.Prototype.HeldSpell>();
        var lifecycleAnchor = new GameObject("Hand").transform;
        lifecycleAnchor.SetParent(lifecycleOwner.transform, false);
        lifecycleAnchor.localPosition = new Vector3(0f, 1.4f, 1f);
        var lifecycleSettings = new SerializedObject(lifecycleSpell);
        lifecycleSettings.FindProperty("energy").objectReferenceValue = lifecycleEnergy;
        lifecycleSettings.FindProperty("handAnchor").objectReferenceValue = lifecycleAnchor;
        lifecycleSettings.FindProperty("orbPrefab").objectReferenceValue = prefab;
        lifecycleSettings.ApplyModifiedProperties();
        lifecycleOwner.SetActive(true);
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(7f, 1.4f, -3f);
        wall.transform.localScale = new Vector3(2f, 2.8f, 0.02f);
        Physics.SyncTransforms();
        Vector3 lifecycleAim = new Vector3(7f, 0f, 2f);
        lifecycleSpell.TryToggle(lifecycleAim);
        lifecycleSpell.TryToggle(lifecycleAim);
        yield return new WaitForSeconds(0.4f);
        var lifecycleField = lifecycleSpell.ActiveOrb;
        Check("lifecycle_probe_reaches_persistent_state", lifecycleSpell.State
            == JujutsuDuel.Prototype.SpellState.Persistent && OrbCount() == 1,
            new { state = lifecycleSpell.State.ToString(), orbs = OrbCount() });
        lifecycleSpell.enabled = false;
        yield return null;
        Check("hand_disable_removes_detached_persistent_field", lifecycleField == null
            && lifecycleSpell.State == JujutsuDuel.Prototype.SpellState.Empty && OrbCount() == 0,
            new { orbs = OrbCount() });
        lifecycleSpell.enabled = true;
        Check("reenabling_hand_does_not_restore_field_or_spend", lifecycleSpell.State
            == JujutsuDuel.Prototype.SpellState.Empty && lifecycleEnergy.CurrentEnergy == 75,
            new { lifecycleEnergy.CurrentEnergy });
        lifecycleSpell.TryToggle(lifecycleAim);
        lifecycleSpell.TryToggle(lifecycleAim);
        yield return new WaitForSeconds(0.4f);
        lifecycleField = lifecycleSpell.ActiveOrb;
        bool persistentBeforeOwnerDisable = lifecycleSpell.State == JujutsuDuel.Prototype.SpellState.Persistent;
        lifecycleOwner.SetActive(false);
        yield return null;
        Check("owner_disable_removes_detached_persistent_field", persistentBeforeOwnerDisable
            && lifecycleField == null && OrbCount() == 0, new { persistentBeforeOwnerDisable, orbs = OrbCount() });
        UnityEngine.Object.Destroy(lifecycleOwner);
        UnityEngine.Object.Destroy(wall);
        yield return null;
        Check("no_orbs_remain", OrbCount() == 0,
            new { orbs = OrbCount() });
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        if (wall != null) UnityEngine.Object.Destroy(wall);
        if (contactProbe != null) UnityEngine.Object.Destroy(contactProbe);
        if (probeOrb != null) UnityEngine.Object.Destroy(probeOrb.gameObject);
        if (lifecycleOwner != null) UnityEngine.Object.Destroy(lifecycleOwner);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Play-mode integration through synthetic Input System devices",
            completed,
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Ao verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
