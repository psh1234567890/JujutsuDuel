// Fresh Play mode. Q/E input tests plus isolated lifecycle/geometry boundary probes.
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
var settings = new SerializedObject(reader);
var ao = (JujutsuDuel.Prototype.HeldSpell)settings.FindProperty("aoSpell").objectReferenceValue;
var aka = (JujutsuDuel.Prototype.HeldSpell)settings.FindProperty("akaSpell").objectReferenceValue;
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var controller = player.GetComponent<CharacterController>();
var aoAnchor = player.transform.Find("Ao Hand Anchor");
var akaAnchor = player.transform.Find("Aka Hand Anchor");
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var reaction = dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/AkaOrb.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var camera = Camera.main;
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Aka-playtest.json");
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
    int startFrame = Time.frameCount;
    GameObject contact = null;
    GameObject extraCollider = null;
    GameObject secondTarget = null;
    GameObject wall = null;
    GameObject probeActor = null;
    JujutsuDuel.Prototype.SpellOrb probeOrb = null;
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

    void Reference(Component component, string field, UnityEngine.Object value)
    {
        var serialized = new SerializedObject(component);
        serialized.FindProperty(field).objectReferenceValue = value;
        serialized.ApplyModifiedProperties();
    }

    try
    {
        Place(new Vector3(0f, 0f, -4f), aim);
        yield return new WaitForSeconds(0.2f);
        Check("both_start_empty", ao.State == JujutsuDuel.Prototype.SpellState.Empty
            && aka.State == JujutsuDuel.Prototype.SpellState.Empty && OrbCount() == 0
            && energy.CurrentEnergy == 100, new { energy.CurrentEnergy, orbs = OrbCount() });
        Check("independent_scene_references", ao != aka
            && new SerializedObject(punch).FindProperty("akaSpell").objectReferenceValue == aka
            && new SerializedObject(aka).FindProperty("handAnchor").objectReferenceValue == akaAnchor
            && new SerializedObject(aka).FindProperty("orbPrefab").objectReferenceValue == prefab,
            "Separate hand components, right anchor, prefab and punch guard are wired.");
        Mouse(true, aim);
        yield return null;
        yield return Tap(UnityEngine.InputSystem.Key.E);
        Check("punch_recovery_rejects_aka_without_cost", punch.IsAttacking
            && aka.State == JujutsuDuel.Prototype.SpellState.Empty && energy.CurrentEnergy == 100,
            new { punch.IsAttacking, energy.CurrentEnergy, frame = Time.frameCount, Time.deltaTime,
                elapsed = punch.AttackElapsed, readerEnabled = reader.enabled,
                character = new SerializedObject(reader).FindProperty("character").enumValueIndex,
                testMouseCurrent = UnityEngine.InputSystem.Mouse.current == mouse,
                testKeyboardCurrent = UnityEngine.InputSystem.Keyboard.current == keyboard,
                x = mouse.position.ReadValue().x, y = mouse.position.ReadValue().y,
                insideCamera = camera.pixelRect.Contains(mouse.position.ReadValue()) });
        Mouse(false, aim);
        yield return new WaitForSeconds(0.5f);

        Keys(UnityEngine.InputSystem.Key.E);
        yield return new WaitForSeconds(0.25f);
        var heldAka = aka.ActiveOrb;
        Check("e_creates_aka_at_right_hand_for_25", aka.State == JujutsuDuel.Prototype.SpellState.Holding
            && heldAka.transform.parent == akaAnchor && energy.CurrentEnergy == 75 && OrbCount() == 1,
            new { energy.CurrentEnergy, parent = heldAka.transform.parent.name });
        yield return new WaitForSeconds(0.3f);
        Check("held_e_does_not_launch_repeat_or_spend", aka.State == JujutsuDuel.Prototype.SpellState.Holding
            && System.Object.ReferenceEquals(heldAka, aka.ActiveOrb) && energy.CurrentEnergy == 75
            && health.CurrentHealth == 100, new { energy.CurrentEnergy, health.CurrentHealth });
        Color red = heldAka.GetComponentInChildren<Renderer>().sharedMaterial.GetColor("_BaseColor");
        Check("aka_is_red_and_has_no_contact_collider", red.r > 0.9f && red.b < 0.2f
            && heldAka.GetComponentsInChildren<Collider>().Length == 0,
            new { red.r, red.g, red.b });
        contact = new GameObject("Verification-only held Aka contact");
        contact.transform.position = heldAka.transform.position;
        var contactHealth = contact.AddComponent<JujutsuDuel.Prototype.Health>();
        contact.AddComponent<JujutsuDuel.Prototype.DummyHitReaction>();
        contact.AddComponent<BoxCollider>().size = Vector3.one * 0.1f;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.15f);
        Check("held_aka_deals_no_contact_damage", contactHealth.CurrentHealth == 100,
            new { contactHealth.CurrentHealth });
        UnityEngine.Object.Destroy(contact);
        yield return null;

        Mouse(true, aim);
        yield return new WaitForSeconds(0.12f);
        Check("aka_alone_blocks_basic_punch", !punch.IsAttacking && energy.CurrentEnergy == 75,
            new { punch.IsAttacking, energy.CurrentEnergy });
        Mouse(false, aim);
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return null;
        Mouse(true, aim);
        yield return new WaitForSeconds(0.12f);
        Check("aka_alone_blocks_empowered_punch_before_cost", !punch.IsAttacking
            && energy.CurrentEnergy == 75, new { punch.IsAttacking, energy.CurrentEnergy });
        Mouse(false, aim);
        yield return Tap(UnityEngine.InputSystem.Key.Q);
        var heldAo = ao.ActiveOrb;
        Check("can_create_ao_while_aka_is_held", ao.State == JujutsuDuel.Prototype.SpellState.Holding
            && aka.State == JujutsuDuel.Prototype.SpellState.Holding && energy.CurrentEnergy == 50
            && OrbCount() == 2, new { energy.CurrentEnergy, orbs = OrbCount() });
        Check("two_distinct_orbs_remain_on_their_own_hands", heldAo != heldAka
            && heldAo.transform.parent == aoAnchor && heldAka.transform.parent == akaAnchor
            && Vector3.Distance(heldAo.transform.position, heldAka.transform.position) > 1f,
            new { separation = Vector3.Distance(heldAo.transform.position, heldAka.transform.position) });

        Vector3 beforeMove = player.transform.position;
        Keys(UnityEngine.InputSystem.Key.D);
        yield return new WaitForSeconds(0.3f);
        Keys();
        Check("both_orbs_follow_movement", player.transform.position.x - beforeMove.x > 0.7f
            && Vector3.Distance(heldAo.transform.position, aoAnchor.position) < 0.001f
            && Vector3.Distance(heldAka.transform.position, akaAnchor.position) < 0.001f,
            new { distanceX = player.transform.position.x - beforeMove.x });
        Vector3 sideAim = new Vector3(5f, 0f, 2f);
        Mouse(false, sideAim);
        yield return new WaitForSeconds(0.3f);
        float facingDot = Vector3.Dot(player.transform.forward,
            Vector3.ProjectOnPlane(sideAim - player.transform.position, Vector3.up).normalized);
        Check("can_aim_with_both_hands_full", facingDot > 0.98f && OrbCount() == 2,
            new { facingDot });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Spells-both-held.png"));
        Mouse(true, sideAim);
        yield return new WaitForSeconds(0.1f);
        Check("both_held_block_punch_without_spending", !punch.IsAttacking && energy.CurrentEnergy == 50,
            new { punch.IsAttacking, energy.CurrentEnergy });
        Mouse(false, sideAim);

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        extraCollider = new GameObject("Verification-only extra target collider");
        extraCollider.transform.SetParent(dummy.transform, false);
        extraCollider.transform.localPosition = Vector3.up * 1.4f;
        extraCollider.AddComponent<SphereCollider>().radius = 0.6f;
        Physics.SyncTransforms();
        Vector3 origin = heldAka.transform.position;
        Vector3 direction = Vector3.ProjectOnPlane(aim - origin, Vector3.up).normalized;
        yield return Tap(UnityEngine.InputSystem.Key.E);
        Check("e_launches_same_aka_without_releasing_ao", aka.State == JujutsuDuel.Prototype.SpellState.Flying
            && System.Object.ReferenceEquals(heldAka, aka.ActiveOrb) && heldAka.transform.parent == null
            && ao.State == JujutsuDuel.Prototype.SpellState.Holding && heldAo.transform.parent == aoAnchor
            && energy.CurrentEnergy == 50 && OrbCount() == 2,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.E);
        Check("e_during_flight_never_duplicates_or_charges", aka.State == JujutsuDuel.Prototype.SpellState.Flying
            && OrbCount() == 2 && energy.CurrentEnergy == 50, new { energy.CurrentEnergy, orbs = OrbCount() });
        Mouse(false, new Vector3(-6f, 0f, -3f));
        yield return new WaitForSeconds(0.12f);
        float flightDot = Vector3.Dot((heldAka.transform.position - origin).normalized, direction);
        Check("aka_does_not_home_after_aim_changes", flightDot > 0.995f, new { flightDot });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Aka-flight-Ao-held.png"));
        yield return new WaitForSeconds(0.8f);
        Check("aka_hits_once_for_40_despite_multiple_colliders", health.CurrentHealth == 60
            && reaction.HitCount == 1 && aka.State == JujutsuDuel.Prototype.SpellState.Empty
            && ao.State == JujutsuDuel.Prototype.SpellState.Holding && OrbCount() == 1,
            new { health.CurrentHealth, reaction.HitCount, orbs = OrbCount() });
        UnityEngine.Object.Destroy(extraCollider);
        yield return null;

        yield return Tap(UnityEngine.InputSystem.Key.E);
        Check("can_create_aka_while_ao_is_held", aka.State == JujutsuDuel.Prototype.SpellState.Holding
            && ao.State == JujutsuDuel.Prototype.SpellState.Holding && energy.CurrentEnergy == 25
            && OrbCount() == 2, new { energy.CurrentEnergy, orbs = OrbCount() });
        var secondAka = aka.ActiveOrb;
        Place(new Vector3(-8f, 0f, -8f), new Vector3(-3f, 0f, -3f));
        yield return new WaitForSeconds(0.15f);
        yield return Tap(UnityEngine.InputSystem.Key.Q);
        Check("q_launches_only_ao_while_aka_stays_held", ao.State == JujutsuDuel.Prototype.SpellState.Flying
            && aka.State == JujutsuDuel.Prototype.SpellState.Holding
            && System.Object.ReferenceEquals(aka.ActiveOrb, secondAka) && energy.CurrentEnergy == 25,
            new { energy.CurrentEnergy, akaHeld = !secondAka.IsLaunched });
        yield return new WaitForSeconds(2f);
        Check("ao_expiry_does_not_remove_held_aka", ao.State == JujutsuDuel.Prototype.SpellState.Empty
            && aka.State == JujutsuDuel.Prototype.SpellState.Holding && OrbCount() == 1,
            new { orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.Q);
        Check("last_25_can_create_other_hand_at_zero", energy.CurrentEnergy == 0 && OrbCount() == 2
            && ao.State == JujutsuDuel.Prototype.SpellState.Holding
            && aka.State == JujutsuDuel.Prototype.SpellState.Holding,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Spells-both-at-zero.png"));

        secondTarget = UnityEngine.Object.Instantiate(dummy);
        secondTarget.name = "Verification-only dual hit target";
        secondTarget.transform.position = new Vector3(-4f, 0f, 4f);
        var secondHealth = secondTarget.GetComponent<JujutsuDuel.Prototype.Health>();
        var secondReaction = secondTarget.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
        Place(new Vector3(-4f, 0f, -4f), secondTarget.transform.position);
        yield return new WaitForSeconds(0.2f);
        yield return Tap(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        Check("same_frame_q_e_launch_both_at_zero_without_extra_orbs", energy.CurrentEnergy == 0
            && ao.State == JujutsuDuel.Prototype.SpellState.Flying
            && aka.State == JujutsuDuel.Prototype.SpellState.Flying && OrbCount() == 2,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        Check("same_frame_repeat_in_flight_cannot_duplicate", energy.CurrentEnergy == 0 && OrbCount() == 2,
            new { energy.CurrentEnergy, orbs = OrbCount() });
        yield return new WaitForSeconds(1f);
        Check("two_flying_spells_hit_independently_once", secondHealth.CurrentHealth == 20
            && secondReaction.HitCount == 2 && OrbCount() == 1
            && ao.State == JujutsuDuel.Prototype.SpellState.Persistent
            && aka.State == JujutsuDuel.Prototype.SpellState.Empty,
            new { secondHealth.CurrentHealth, secondReaction.HitCount, orbs = OrbCount() });
        yield return new WaitForSeconds(3.1f);
        Check("ao_field_expiry_preserves_aka_hit_and_cleanup", OrbCount() == 0
            && secondHealth.CurrentHealth == 20 && secondReaction.HitCount == 2,
            new { secondHealth.CurrentHealth, secondReaction.HitCount, orbs = OrbCount() });
        yield return Tap(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        Check("zero_energy_rejects_both_new_creations", energy.CurrentEnergy == 0 && OrbCount() == 0
            && ao.State == JujutsuDuel.Prototype.SpellState.Empty
            && aka.State == JujutsuDuel.Prototype.SpellState.Empty
            && GameObject.Find("Prototype HUD/Cursed Energy/Status").GetComponent<TMPro.TMP_Text>()
                .text == "NEED ENERGY", new { energy.CurrentEnergy, orbs = OrbCount() });
        // Aka now moves the target; approach its current position before checking punch unlock.
        Place(secondTarget.transform.position - Vector3.forward * 1.4f, secondTarget.transform.position);
        yield return new WaitForSeconds(0.15f);
        Mouse(true, aim);
        yield return new WaitForSeconds(0.5f);
        Check("basic_punch_returns_after_both_spells_are_gone", secondHealth.IsDefeated
            && secondReaction.HitCount == 3 && energy.CurrentEnergy == 0,
            new { secondHealth.CurrentHealth, secondReaction.HitCount, energy.CurrentEnergy });
        Mouse(false, aim);

        // Geometry probes instantiate the actual Aka prefab, without changing resource rules.
        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only thin Aka wall";
        wall.transform.position = new Vector3(0f, 1.4f, 0f);
        wall.transform.localScale = new Vector3(3f, 2.8f, 0.02f);
        Physics.SyncTransforms();
        probeOrb = UnityEngine.Object.Instantiate(prefab, akaAnchor.position, Quaternion.identity);
        probeOrb.Initialize(player.transform);
        probeOrb.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.8f);
        Check("aka_sweep_stops_at_thin_wall", probeOrb == null && health.CurrentHealth == 60
            && reaction.HitCount == 1, new { health.CurrentHealth, reaction.HitCount });
        UnityEngine.Object.Destroy(wall);
        yield return null;
        probeOrb = UnityEngine.Object.Instantiate(prefab);
        probeOrb.transform.position = player.transform.position + Vector3.up * 1.4f;
        probeOrb.Initialize(player.transform);
        probeOrb.Launch(Vector3.back);
        yield return new WaitForSeconds(0.04f);
        Check("aka_ignores_its_owner", probeOrb != null && probeOrb.IsLaunched,
            new { survivesOwnerOverlap = probeOrb != null });
        if (probeOrb != null) UnityEngine.Object.Destroy(probeOrb.gameObject);
        yield return null;
        Place(new Vector3(-8f, 0f, -8f), new Vector3(-3f, 0f, -3f));
        probeOrb = UnityEngine.Object.Instantiate(prefab, akaAnchor.position, Quaternion.identity);
        probeOrb.Initialize(player.transform);
        probeOrb.Launch(new Vector3(1f, 0f, 1f));
        yield return new WaitForSeconds(2f);
        Check("aka_range_expiry_cleans_up_miss", probeOrb == null && OrbCount() == 0,
            new { orbs = OrbCount() });

        // A separate minimal actor tests component/owner cleanup and insufficient shared energy.
        probeActor = new GameObject("Verification-only spell owner");
        probeActor.SetActive(false);
        probeActor.transform.position = new Vector3(7f, 0f, -4f);
        var probeEnergy = probeActor.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
        var probeBudget = new SerializedObject(probeEnergy);
        probeBudget.FindProperty("maximumEnergy").intValue = 100;
        probeBudget.ApplyModifiedPropertiesWithoutUndo();
        var probeAo = probeActor.AddComponent<JujutsuDuel.Prototype.HeldSpell>();
        var probeAka = probeActor.AddComponent<JujutsuDuel.Prototype.HeldSpell>();
        var left = new GameObject("Left hand");
        var right = new GameObject("Right hand");
        left.transform.SetParent(probeActor.transform, false);
        right.transform.SetParent(probeActor.transform, false);
        left.transform.localPosition = new Vector3(-0.65f, 1.4f, 0.45f);
        right.transform.localPosition = new Vector3(0.65f, 1.4f, 0.45f);
        Reference(probeAo, "energy", probeEnergy);
        Reference(probeAka, "energy", probeEnergy);
        Reference(probeAo, "handAnchor", left.transform);
        Reference(probeAka, "handAnchor", right.transform);
        Reference(probeAo, "orbPrefab", new SerializedObject(ao).FindProperty("orbPrefab").objectReferenceValue);
        Reference(probeAka, "orbPrefab", prefab);
        probeActor.SetActive(true);
        probeAo.TryToggle(Vector3.forward * 4f);
        probeAka.TryToggle(Vector3.forward * 4f);
        var heldProbeAka = probeAka.ActiveOrb;
        probeAo.enabled = false;
        yield return null;
        Check("disabling_one_hand_preserves_other_hand", probeAo.State == JujutsuDuel.Prototype.SpellState.Empty
            && probeAka.State == JujutsuDuel.Prototype.SpellState.Holding && OrbCount() == 1
            && System.Object.ReferenceEquals(heldProbeAka, probeAka.ActiveOrb), new { orbs = OrbCount() });
        probeAka.TryToggle(Vector3.forward * 4f);
        probeActor.SetActive(false);
        yield return null;
        Check("owner_disable_removes_detached_orb", OrbCount() == 0,
            new { orbs = OrbCount() });
        probeActor.SetActive(true);
        probeAo.enabled = true;
        probeEnergy.TrySpend(25);
        bool lastAccepted = probeAka.TryToggle(Vector3.forward * 4f);
        bool insufficientRejected = !probeAo.TryToggle(Vector3.forward * 4f);
        Check("shared_last_25_allows_only_one_creation", lastAccepted && insufficientRejected
            && probeEnergy.CurrentEnergy == 0 && OrbCount() == 1
            && probeAka.State == JujutsuDuel.Prototype.SpellState.Holding,
            new { probeEnergy.CurrentEnergy, orbs = OrbCount() });
        UnityEngine.Object.Destroy(probeActor);
        yield return null;
        Check("no_spell_leaks_after_owner_destruction", OrbCount() == 0, new { orbs = OrbCount() });
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
    }
    finally
    {
        if (contact != null) UnityEngine.Object.Destroy(contact);
        if (extraCollider != null) UnityEngine.Object.Destroy(extraCollider);
        if (secondTarget != null) UnityEngine.Object.Destroy(secondTarget);
        if (wall != null) UnityEngine.Object.Destroy(wall);
        if (probeActor != null) UnityEngine.Object.Destroy(probeActor);
        if (probeOrb != null) UnityEngine.Object.Destroy(probeOrb.gameObject);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Synthetic Q/E, movement and punch input; isolated prefab/owner boundary probes",
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Aka verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
