// Fresh Play mode: synthetic Space/WASD plus isolated controller boundary probes.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}

var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
// Held-spell checks in this suite need Gojo, independently of the saved selection.
var profileSettings = new SerializedObject(reader);
profileSettings.FindProperty("character").enumValueIndex = (int)JujutsuDuel.Prototype.CombatCharacter.Gojo;
profileSettings.ApplyModifiedPropertiesWithoutUndo();
var motor = player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>();
var controller = player.GetComponent<CharacterController>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var inputSettings = new SerializedObject(reader);
var ao = (JujutsuDuel.Prototype.HeldSpell)inputSettings.FindProperty("aoSpell").objectReferenceValue;
var aka = (JujutsuDuel.Prototype.HeldSpell)inputSettings.FindProperty("akaSpell").objectReferenceValue;
var fusion = player.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var camera = Camera.main;
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Dash-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid output location.");
}

void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}

float PlanarDistance(Vector3 a, Vector3 b)
{
    return Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
}

System.Collections.IEnumerator Verify()
{
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    int startFrame = Time.frameCount;
    bool completed = false;
    GameObject probe = null;
    GameObject wall = null;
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

    System.Collections.IEnumerator FinishDash()
    {
        float deadline = Time.time + 1f;
        while (motor.IsDashing && Time.time < deadline)
        {
            yield return null;
        }
        Keys();
        yield return null;
    }

    try
    {
        Place(new Vector3(0f, 0f, -4f), aim);
        yield return new WaitForSeconds(0.2f);
        Check("starts_idle_with_shared_resource", !motor.IsDashing && energy.CurrentEnergy == 100
            && new SerializedObject(motor).FindProperty("energy").objectReferenceValue == energy,
            new { energy.CurrentEnergy });
        Vector3 before = player.transform.position;
        Keys(UnityEngine.InputSystem.Key.Space);
        yield return null;
        Check("space_starts_dash_and_spends_ten_once", motor.IsDashing && energy.CurrentEnergy == 90,
            new { motor.IsDashing, energy.CurrentEnergy });
        yield return new WaitForSeconds(0.25f);
        float firstDistance = PlanarDistance(player.transform.position, before);
        Check("idle_input_dashes_three_metres_in_facing_direction", !motor.IsDashing
            && Mathf.Abs(firstDistance - 3f) < 0.12f
            && player.transform.position.z - before.z > 2.9f,
            new { firstDistance, deltaZ = player.transform.position.z - before.z });
        Check("cooldown_rejection_does_not_spend", !motor.TryDash(Vector3.back)
            && energy.CurrentEnergy == 90, new { energy.CurrentEnergy });
        yield return new WaitForSeconds(0.75f);
        Check("held_space_never_auto_repeats_after_cooldown", !motor.IsDashing && energy.CurrentEnergy == 90
            && Mathf.Abs(PlanarDistance(player.transform.position, before) - 3f) < 0.12f,
            new { distance = PlanarDistance(player.transform.position, before), energy.CurrentEnergy });
        Keys();
        yield return null;

        Place(new Vector3(-4f, 0f, -4f), new Vector3(4f, 0f, 2f));
        yield return new WaitForSeconds(0.2f);
        before = player.transform.position;
        Vector3 beforeFacing = player.transform.forward;
        Keys(UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.D, UnityEngine.InputSystem.Key.Space);
        yield return null;
        Check("new_space_press_works_after_cooldown", motor.IsDashing && energy.CurrentEnergy == 80,
            new { motor.IsDashing, energy.CurrentEnergy });
        Keys(UnityEngine.InputSystem.Key.A);
        Vector3 sideAim = new Vector3(-8f, 0f, 2f);
        Mouse(false, sideAim);
        yield return FinishDash();
        Vector3 diagonal = Vector3.ProjectOnPlane(player.transform.position - before, Vector3.up);
        float directionDot = Vector3.Dot(diagonal.normalized, new Vector3(1f, 0f, 1f).normalized);
        Check("diagonal_dash_has_normalized_range_and_fixed_direction", Mathf.Abs(diagonal.magnitude - 3f) < 0.2f
            && directionDot > 0.99f && !motor.IsDashing,
            new { distance = diagonal.magnitude, directionDot });
        yield return new WaitForSeconds(0.2f);
        // A fixed screen cursor points at a different world location as the camera follows.
        Vector3 actualAim = GameObject.Find("AimMarker").transform.position;
        float facingDot = Vector3.Dot(player.transform.forward,
            Vector3.ProjectOnPlane(actualAim - player.transform.position, Vector3.up).normalized);
        float originalFacingDot = Vector3.Dot(beforeFacing, player.transform.forward);
        Check("aim_can_change_during_dash_without_steering_it", facingDot > 0.98f && originalFacingDot < 0.5f,
            new { facingDot, originalFacingDot, directionDot,
                actualAim = new { actualAim.x, actualAim.y, actualAim.z } });
        yield return new WaitForSeconds(0.85f);

        Place(new Vector3(11.5f, 0f, -4f), new Vector3(11.5f, 0f, 4f));
        yield return new WaitForSeconds(0.15f);
        yield return Tap(UnityEngine.InputSystem.Key.D, UnityEngine.InputSystem.Key.Space);
        yield return new WaitForSeconds(0.25f);
        Check("boundary_wall_stops_dash_and_keeps_start_cost", player.transform.position.x > 12f
            && player.transform.position.x < 12.4f && !motor.IsDashing && energy.CurrentEnergy == 70,
            new { player.transform.position.x, energy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);

        Place(new Vector3(-4f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        yield return Tap(UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E);
        var heldAo = ao.ActiveOrb;
        var heldAka = aka.ActiveOrb;
        Check("ingredients_share_energy_with_dash", heldAo != null && heldAka != null
            && energy.CurrentEnergy == 20, new { energy.CurrentEnergy });
        Keys(UnityEngine.InputSystem.Key.A, UnityEngine.InputSystem.Key.Space);
        yield return null;
        Check("can_dash_while_both_ingredients_are_held", motor.IsDashing && energy.CurrentEnergy == 10
            && ao.State == JujutsuDuel.Prototype.SpellState.Holding
            && aka.State == JujutsuDuel.Prototype.SpellState.Holding,
            new { motor.IsDashing, energy.CurrentEnergy });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Dash-both-held.png"));
        yield return FinishDash();
        Check("dash_preserves_both_instances_and_hand_attachment", System.Object.ReferenceEquals(heldAo, ao.ActiveOrb)
            && System.Object.ReferenceEquals(heldAka, aka.ActiveOrb)
            && Vector3.Distance(heldAo.transform.position, player.transform.Find("Ao Hand Anchor").position) < 0.001f
            && Vector3.Distance(heldAka.transform.position, player.transform.Find("Aka Hand Anchor").position) < 0.001f,
            new { energy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);
        yield return Tap(UnityEngine.InputSystem.Key.F);
        var heldMurasaki = fusion.ActiveOrb;
        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        Keys(UnityEngine.InputSystem.Key.Space);
        yield return null;
        Check("last_ten_can_dash_while_holding_murasaki", motor.IsDashing && energy.CurrentEnergy == 0
            && fusion.State == JujutsuDuel.Prototype.SpellState.Holding,
            new { motor.IsDashing, energy.CurrentEnergy });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Dash-murasaki-held.png"));
        yield return FinishDash();
        Check("murasaki_is_still_held_after_dash", System.Object.ReferenceEquals(heldMurasaki, fusion.ActiveOrb)
            && fusion.State == JujutsuDuel.Prototype.SpellState.Holding
            && Vector3.Distance(heldMurasaki.transform.position, player.transform.Find("Murasaki Hand Anchor").position) < 0.001f,
            new { energy.CurrentEnergy });
        yield return Tap(UnityEngine.InputSystem.Key.F);
        yield return new WaitForSeconds(0.8f);
        Check("held_spell_still_launches_and_hits_after_dash_at_zero", health.CurrentHealth == 20
            && fusion.State == JujutsuDuel.Prototype.SpellState.Empty && energy.CurrentEnergy == 0,
            new { health.CurrentHealth, energy.CurrentEnergy });
        before = player.transform.position;
        yield return Tap(UnityEngine.InputSystem.Key.Space);
        yield return new WaitForSeconds(0.25f);
        Check("zero_energy_rejects_dash_and_reports_need_energy", !motor.IsDashing
            && PlanarDistance(player.transform.position, before) < 0.02f && energy.CurrentEnergy == 0
            && GameObject.Find("Prototype HUD/Cursed Energy/Status").GetComponent<TMPro.TMP_Text>().text == "NEED ENERGY",
            new { distance = PlanarDistance(player.transform.position, before), energy.CurrentEnergy });
        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        Mouse(true, aim);
        yield return new WaitForSeconds(0.5f);
        Check("basic_punch_remains_free_after_dash_exhausts_energy", health.IsDefeated && energy.CurrentEnergy == 0,
            new { health.CurrentHealth, energy.CurrentEnergy });
        Mouse(false, aim);

        probe = new GameObject("Verification-only dash controller");
        probe.SetActive(false);
        probe.transform.position = new Vector3(-6f, 0f, -8f);
        var probeController = probe.AddComponent<CharacterController>();
        probeController.height = 2f;
        probeController.radius = 0.45f;
        probeController.center = Vector3.up;
        probeController.skinWidth = 0.04f;
        probeController.stepOffset = 0.25f;
        probeController.minMoveDistance = 0f;
        var probeEnergy = probe.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
        var probeBudget = new SerializedObject(probeEnergy);
        probeBudget.FindProperty("maximumEnergy").intValue = 100;
        probeBudget.ApplyModifiedPropertiesWithoutUndo();
        var probeMotor = probe.AddComponent<JujutsuDuel.Prototype.PlayerMotor>();
        var probeSettings = new SerializedObject(probeMotor);
        probeSettings.FindProperty("energy").objectReferenceValue = probeEnergy;
        probeSettings.ApplyModifiedProperties();
        probe.SetActive(true);
        Physics.SyncTransforms();
        before = probe.transform.position;
        bool accepted = probeMotor.TryDash(Vector3.right);
        probeMotor.Tick(Vector3.zero, probe.transform.position + Vector3.forward, 0.5f);
        Check("long_frame_clamps_dash_to_three_metres", accepted && !probeMotor.IsDashing
            && Mathf.Abs(PlanarDistance(probe.transform.position, before) - 3f) < 0.05f
            && probeEnergy.CurrentEnergy == 90,
            new { distance = PlanarDistance(probe.transform.position, before), probeEnergy.CurrentEnergy });
        Check("direct_cooldown_rejection_has_no_cost", !probeMotor.TryDash(Vector3.left)
            && probeEnergy.CurrentEnergy == 90, new { probeEnergy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);
        probeMotor.TryDash(Vector3.right);
        before = probe.transform.position;
        probeMotor.Tick(Vector3.zero, aim, 0f);
        probeMotor.Tick(Vector3.zero, aim, -0.1f);
        Check("nonpositive_tick_does_not_move_or_consume_burst", probeMotor.IsDashing
            && PlanarDistance(probe.transform.position, before) < 0.001f && probeEnergy.CurrentEnergy == 80,
            new { probeMotor.IsDashing, probeEnergy.CurrentEnergy });
        probeMotor.enabled = false;
        probeMotor.Tick(Vector3.right, aim, 0.5f);
        Check("disabled_motor_cancels_burst_and_cannot_move_or_start", !probeMotor.IsDashing
            && !probeMotor.TryDash(Vector3.right) && PlanarDistance(probe.transform.position, before) < 0.001f
            && probeEnergy.CurrentEnergy == 80, new { probeEnergy.CurrentEnergy });
        probeMotor.enabled = true;
        Check("component_toggle_does_not_reset_cooldown", !probeMotor.TryDash(Vector3.right)
            && probeEnergy.CurrentEnergy == 80, new { probeEnergy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);
        probeController.enabled = false;
        Check("disabled_controller_rejects_start_without_cost", !probeMotor.TryDash(Vector3.right)
            && probeEnergy.CurrentEnergy == 80, new { probeEnergy.CurrentEnergy });
        probeController.enabled = true;
        probeMotor.TryDash(Vector3.right);
        probeController.enabled = false;
        probeMotor.Tick(Vector3.zero, aim, 0.1f);
        probeController.enabled = true;
        probeMotor.Tick(Vector3.zero, aim, 0.5f);
        Check("controller_disable_does_not_queue_a_later_burst", !probeMotor.IsDashing
            && PlanarDistance(probe.transform.position, before) < 0.001f && probeEnergy.CurrentEnergy == 70,
            new { probeEnergy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);

        probeController.enabled = false;
        probe.transform.position = new Vector3(6f, 0f, -8f);
        probeController.enabled = true;
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only thin dash wall";
        wall.transform.position = new Vector3(6f, 1.4f, -6.5f);
        wall.transform.localScale = new Vector3(3f, 2.8f, 0.02f);
        Physics.SyncTransforms();
        probeMotor.TryDash(Vector3.forward);
        probeMotor.Tick(Vector3.zero, probe.transform.position + Vector3.forward, 0.5f);
        Check("long_frame_cannot_tunnel_through_thin_wall", probe.transform.position.z < -6.9f
            && probe.transform.position.z > -8.1f && !probeMotor.IsDashing && probeEnergy.CurrentEnergy == 60,
            new { probe.transform.position.z, probeEnergy.CurrentEnergy });
        UnityEngine.Object.Destroy(wall);
        yield return new WaitForSeconds(0.85f);
        probeController.enabled = false;
        probe.transform.position = new Vector3(0f, 0f, 1.8f);
        probeController.enabled = true;
        Physics.SyncTransforms();
        probeMotor.TryDash(Vector3.forward);
        probeMotor.Tick(Vector3.zero, dummy.transform.position, 0.5f);
        Check("dash_keeps_dummy_solid_including_after_defeat", probe.transform.position.z > 2.8f
            && probe.transform.position.z < 3.2f && !probeMotor.IsDashing && probeEnergy.CurrentEnergy == 50,
            new { probe.transform.position.z, probeEnergy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);
        before = probe.transform.position;
        probeMotor.TryDash(Vector3.left);
        probe.SetActive(false);
        Check("owner_disable_cancels_dash", !probeMotor.IsDashing,
            new { probeMotor.IsDashing });
        probe.SetActive(true);
        probeMotor.Tick(Vector3.zero, aim, 0.5f);
        Check("owner_reenable_does_not_resume_dash_or_refund", PlanarDistance(probe.transform.position, before) < 0.001f
            && !probeMotor.IsDashing && probeEnergy.CurrentEnergy == 40,
            new { probeEnergy.CurrentEnergy });
        yield return new WaitForSeconds(0.85f);
        probeEnergy.TrySpend(probeEnergy.CurrentEnergy - 5);
        Check("positive_but_insufficient_energy_rejects_without_partial_spend", !probeMotor.TryDash(Vector3.left)
            && probeEnergy.CurrentEnergy == 5 && !probeMotor.IsDashing,
            new { probeEnergy.CurrentEnergy });
        probeSettings.Update();
        probeSettings.FindProperty("energy").objectReferenceValue = null;
        probeSettings.ApplyModifiedProperties();
        Check("missing_energy_reference_rejects_without_movement", !probeMotor.TryDash(Vector3.left)
            && !probeMotor.IsDashing, "Incomplete configuration cannot dash.");
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        if (probe != null)
        {
            UnityEngine.Object.Destroy(probe);
        }
        if (wall != null)
        {
            UnityEngine.Object.Destroy(wall);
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
            method = "Synthetic Space/WASD, held spells and shared energy; isolated CharacterController boundaries",
            completed,
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Dash verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
