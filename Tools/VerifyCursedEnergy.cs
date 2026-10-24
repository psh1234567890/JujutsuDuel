// Fresh Play mode: real input reader, virtual devices, no persistent tuning changes.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}

var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var controller = player.GetComponent<CharacterController>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var reaction = dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var panel = GameObject.Find("Prototype HUD/Cursed Energy");
var fill = panel.transform.Find("Track/Fill").GetComponent<RectTransform>();
var value = panel.transform.Find("Energy Value").GetComponent<TMPro.TMP_Text>();
var status = panel.transform.Find("Status").GetComponent<TMPro.TMP_Text>();
var fist = player.transform.Find("Right Fist").GetComponent<Renderer>();
var camera = Camera.main;
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Energy-playtest.json");

if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid output location.");
}

void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}

System.Collections.IEnumerator Verify()
{
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    GameObject wall = null;
    GameObject probe = null;
    BoxCollider extraCollider = null;
    int startFrame = Time.frameCount;

    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        keyboard.MakeCurrent();
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }

    void Mouse(bool down)
    {
        mouse.MakeCurrent();
        Vector3 screen = camera.WorldToScreenPoint(dummy.transform.position);
        var state = new UnityEngine.InputSystem.LowLevel.MouseState
        {
            position = new Vector2(screen.x, screen.y)
        };
        state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, state);
    }

    void Place(float z)
    {
        Keys();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(new Vector3(0f, 0f, z), Quaternion.identity);
        controller.enabled = true;
        camera.transform.position = player.transform.position + new Vector3(0f, 11f, -10f);
        camera.transform.LookAt(player.transform.position + Vector3.up * 0.9f);
        Mouse(false);
        Physics.SyncTransforms();
    }

    try
    {
        Place(2.6f);
        yield return new WaitForSeconds(0.2f);
        Check("energy_scene_references", new SerializedObject(punch).FindProperty("energy")
            .objectReferenceValue == energy
            && new SerializedObject(panel.GetComponent<JujutsuDuel.Prototype.CursedEnergyBar>())
                .FindProperty("energy").objectReferenceValue == energy,
            "Punch and HUD reference the same player resource.");
        Check("starts_full_with_visible_hud", energy.CurrentEnergy == 100
            && energy.MaximumEnergy == 100 && value.text == "100 / 100"
            && Mathf.Approximately(fill.anchorMax.x, 1f) && fill.rect.width > 0f,
            new { energy.CurrentEnergy, label = value.text, width = fill.rect.width });

        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(0.15f);
        Check("shift_alone_does_not_spend", energy.CurrentEnergy == 100 && !punch.IsAttacking,
            new { energy.CurrentEnergy, punch.IsAttacking });
        var outside = new UnityEngine.InputSystem.LowLevel.MouseState
        {
            position = new Vector2(-20f, -20f)
        };
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            outside.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, true));
        yield return new WaitForSeconds(0.15f);
        Check("outside_view_click_does_not_spend", energy.CurrentEnergy == 100 && !punch.IsAttacking,
            new { energy.CurrentEnergy, punch.IsAttacking });

        Keys();
        Mouse(false);
        yield return new WaitForSeconds(0.08f);
        Mouse(true);
        yield return null;
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(0.18f);
        Check("basic_punch_stays_free_and_does_not_upgrade_mid_swing", health.CurrentHealth == 80
            && energy.CurrentEnergy == 100 && !punch.IsEmpowered,
            new { health.CurrentHealth, energy.CurrentEnergy, punch.IsEmpowered });
        Mouse(false);
        yield return new WaitForSeconds(0.4f);

        punch.enabled = false;
        Mouse(true);
        yield return new WaitForSeconds(0.2f);
        Check("disabled_punch_does_not_spend", energy.CurrentEnergy == 100 && !punch.IsAttacking,
            new { energy.CurrentEnergy });
        punch.enabled = true;
        Mouse(false);
        yield return new WaitForSeconds(0.08f);

        extraCollider = dummy.AddComponent<BoxCollider>();
        extraCollider.center = Vector3.up;
        extraCollider.size = new Vector3(0.6f, 1.4f, 0.6f);
        Physics.SyncTransforms();
        Mouse(true);
        yield return null;
        Check("empowered_start_spends_before_hit", punch.IsAttacking && punch.IsEmpowered
            && energy.CurrentEnergy == 80 && health.CurrentHealth == 80,
            new { energy.CurrentEnergy, health.CurrentHealth, punch.IsEmpowered });
        Keys();
        Mouse(false);
        yield return new WaitForSeconds(0.17f);
        Check("empowered_damage_is_35_even_after_shift_release", health.CurrentHealth == 45
            && reaction.HitCount == 2 && energy.CurrentEnergy == 80,
            new { health.CurrentHealth, reaction.HitCount, energy.CurrentEnergy });
        var properties = new MaterialPropertyBlock();
        fist.GetPropertyBlock(properties);
        Color activeColor = properties.GetColor("_BaseColor");
        Check("empowered_fist_has_feedback", punch.IsEmpowered && activeColor.r > 0.9f
            && activeColor.b < 0.3f,
            new { red = activeColor.r, blue = activeColor.b });
        Check("energy_hud_tracks_spending", value.text == "80 / 100"
            && Mathf.Abs(fill.anchorMax.x - 0.8f) < 0.001f,
            new { label = value.text, ratio = fill.anchorMax.x });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Energy-empowered.png"));

        Keys(UnityEngine.InputSystem.Key.LeftShift);
        Mouse(true);
        yield return new WaitForSeconds(0.1f);
        Check("busy_punch_does_not_spend_again", energy.CurrentEnergy == 80,
            new { energy.CurrentEnergy });
        yield return new WaitForSeconds(0.55f);
        Check("holding_does_not_repeat_or_spend", energy.CurrentEnergy == 80
            && health.CurrentHealth == 45 && !punch.IsAttacking && !punch.IsEmpowered,
            new { energy.CurrentEnergy, health.CurrentHealth });
        fist.GetPropertyBlock(properties);
        Check("fist_feedback_restores", !properties.HasColor(Shader.PropertyToID("_BaseColor")),
            "The fist property block returns to its original state.");
        UnityEngine.Object.Destroy(extraCollider);
        yield return null;

        Keys(UnityEngine.InputSystem.Key.RightShift);
        Mouse(false);
        yield return new WaitForSeconds(0.08f);
        Mouse(true);
        yield return new WaitForSeconds(0.5f);
        Check("right_shift_also_empowers", energy.CurrentEnergy == 60 && health.CurrentHealth == 10,
            new { energy.CurrentEnergy, health.CurrentHealth });

        Place(-4f);
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(0.15f);
        Mouse(true);
        yield return new WaitForSeconds(0.5f);
        Check("miss_still_spends_once", energy.CurrentEnergy == 40 && health.CurrentHealth == 10,
            new { energy.CurrentEnergy, health.CurrentHealth });

        Place(2.6f);
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only energy blocker";
        wall.transform.position = new Vector3(0f, 1f, 3.3f);
        wall.transform.localScale = new Vector3(2f, 2f, 0.08f);
        Physics.SyncTransforms();
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(0.15f);
        Mouse(true);
        yield return new WaitForSeconds(0.5f);
        Check("wall_blocks_damage_but_start_costs_energy", energy.CurrentEnergy == 20
            && health.CurrentHealth == 10,
            new { energy.CurrentEnergy, health.CurrentHealth });
        UnityEngine.Object.Destroy(wall);
        yield return null;

        Place(-4f);
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(0.15f);
        Mouse(true);
        yield return new WaitForSeconds(0.5f);
        Check("exact_remaining_cost_can_be_spent", energy.CurrentEnergy == 0
            && value.text == "0 / 100" && Mathf.Approximately(fill.anchorMax.x, 0f),
            new { energy.CurrentEnergy, label = value.text });

        Place(2.6f);
        Keys(UnityEngine.InputSystem.Key.LeftShift);
        yield return new WaitForSeconds(0.15f);
        Mouse(true);
        yield return new WaitForSeconds(0.5f);
        Check("empty_empowered_request_is_rejected_without_basic_fallback", energy.CurrentEnergy == 0
            && health.CurrentHealth == 10 && !punch.IsAttacking && !punch.IsEmpowered,
            new { energy.CurrentEnergy, health.CurrentHealth, punch.IsAttacking });
        Check("rejection_has_hud_feedback", status.text == "NEED ENERGY",
            new { status = status.text });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Energy-empty.png"));

        Keys();
        Mouse(false);
        yield return new WaitForSeconds(0.08f);
        Mouse(true);
        yield return new WaitForSeconds(0.5f);
        Check("basic_punch_still_works_at_zero_energy", energy.CurrentEnergy == 0
            && health.IsDefeated && reaction.HitCount == 4,
            new { energy.CurrentEnergy, health.CurrentHealth, reaction.HitCount });
        yield return new WaitForSeconds(0.3f);
        Check("no_unrequested_regeneration", energy.CurrentEnergy == 0,
            new { energy.CurrentEnergy });

        probe = new GameObject("Verification-only resource boundary");
        probe.SetActive(false);
        var probeEnergy = probe.AddComponent<JujutsuDuel.Prototype.CursedEnergy>();
        var probeBudget = new SerializedObject(probeEnergy);
        probeBudget.FindProperty("maximumEnergy").intValue = 100;
        probeBudget.ApplyModifiedPropertiesWithoutUndo();
        probe.SetActive(true);
        bool firstSpend = probeEnergy.TrySpend(85);
        bool overspend = probeEnergy.TrySpend(20);
        Check("partial_budget_rejects_overspend", firstSpend && !overspend
            && probeEnergy.CurrentEnergy == 15,
            new { probeEnergy.CurrentEnergy });
        Check("invalid_cost_cannot_add_energy", !probeEnergy.TrySpend(0)
            && !probeEnergy.TrySpend(-20) && probeEnergy.CurrentEnergy == 15,
            new { probeEnergy.CurrentEnergy });
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
    }
    finally
    {
        if (wall != null) UnityEngine.Object.Destroy(wall);
        if (probe != null) UnityEngine.Object.Destroy(probe);
        if (extraCollider != null) UnityEngine.Object.Destroy(extraCollider);
        punch.enabled = true;
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Play-mode integration through synthetic Input System devices",
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Energy verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
