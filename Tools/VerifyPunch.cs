// Play-mode integration check using the real PlayerInputReader and synthetic mouse input.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}

var player = GameObject.Find("Player");
var controller = player.GetComponent<CharacterController>();
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var punch = player.GetComponent<JujutsuDuel.Prototype.PunchAttack>();
var dummy = GameObject.Find("TargetDummy");
var reaction = dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var hud = GameObject.Find("Prototype HUD/Dummy Health");
var fill = hud.transform.Find("Track/Fill").GetComponent<RectTransform>();
var healthLabel = hud.transform.Find("Health Value").GetComponent<TMPro.TMP_Text>();
var statusLabel = hud.transform.Find("Status").GetComponent<TMPro.TMP_Text>();
var dummyCollider = dummy.GetComponent<CapsuleCollider>();
var body = dummy.transform.Find("Visual");
var bodyRenderer = body.GetComponent<Renderer>();
var fist = player.transform.Find("Right Fist");
var camera = Camera.main;
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var results = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Combat-playtest.json");

if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid report location.");
}

void Check(string name, bool passed, object evidence)
{
    results.Add(new { name, passed, evidence });
}

System.Collections.IEnumerator Verify()
{
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    GameObject wall = null;
    BoxCollider extraCollider = null;
    Vector3 restBody = body.localPosition;
    Vector3 restFist = fist.localPosition;
    Color materialColor = bodyRenderer.sharedMaterial.GetColor("_BaseColor");
    int startFrame = Time.frameCount;

    void Mouse(bool down, Vector3 aim)
    {
        Vector3 screen = camera.WorldToScreenPoint(aim);
        var state = new UnityEngine.InputSystem.LowLevel.MouseState
        {
            position = new Vector2(screen.x, screen.y)
        };
        state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, state);
    }

    void Place(Vector3 position, Vector3 aim)
    {
        controller.enabled = false;
        player.transform.SetPositionAndRotation(position,
            Quaternion.LookRotation(Vector3.ProjectOnPlane(aim - position, Vector3.up)));
        controller.enabled = true;
        camera.transform.position = position + new Vector3(0f, 11f, -10f);
        camera.transform.LookAt(position + Vector3.up * 0.9f);
        Mouse(false, aim);
        Physics.SyncTransforms();
    }

    try
    {
        Check("scene_references", new SerializedObject(reader).FindProperty("punchAttack")
            .objectReferenceValue == punch && fist != null && dummyCollider != null
            && body.GetComponent<Collider>() == null && health != null
            && new SerializedObject(hud.GetComponent<JujutsuDuel.Prototype.DummyHealthBar>())
                .FindProperty("targetHealth").objectReferenceValue == health,
            "Input, fist, dummy reaction and fixed root collider are connected.");

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        Check("health_and_hud_start_full", health.CurrentHealth == 100
            && health.MaximumHealth == 100 && !health.IsDefeated
            && Mathf.Approximately(fill.anchorMax.x, 1f) && healthLabel.text == "100 / 100"
            && statusLabel.text == "DUMMY" && healthLabel.font != null && fill.rect.width > 0f,
            new { health.CurrentHealth, health.MaximumHealth, label = healthLabel.text,
                fillRatio = fill.anchorMax.x, width = fill.rect.width });
        int before = reaction.HitCount;
        Mouse(true, dummy.transform.position);
        yield return null;
        Check("click_starts_windup", punch.IsAttacking && reaction.HitCount == before
            && health.CurrentHealth == 100,
            new { punch.IsAttacking, hits = reaction.HitCount - before });
        Mouse(false, dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        var properties = new MaterialPropertyBlock();
        bodyRenderer.GetPropertyBlock(properties);
        Check("front_hit_and_feedback", reaction.HitCount == before + 1
            && health.CurrentHealth == 80
            && reaction.IsReacting && fist.localPosition.z > restFist.z + 0.25f
            && body.localPosition != restBody
            && properties.GetColor("_BaseColor") != materialColor,
            new { hits = reaction.HitCount - before, reaction.IsReacting,
                fistZ = fist.localPosition.z, recoil = Vector3.Distance(body.localPosition, restBody) });
        Check("hud_tracks_damage", Mathf.Abs(fill.anchorMax.x - 0.8f) < 0.001f
            && healthLabel.text == "80 / 100" && statusLabel.text == "DUMMY",
            new { fillRatio = fill.anchorMax.x, label = healthLabel.text });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Combat-partial.png"));

        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.12f);
        Check("recovery_rejects_extra_click", reaction.HitCount == before + 1
            && health.CurrentHealth == 80,
            new { hits = reaction.HitCount - before });
        yield return new WaitForSeconds(0.7f);
        Check("holding_does_not_repeat", reaction.HitCount == before + 1 && !punch.IsAttacking
            && health.CurrentHealth == 80,
            new { hits = reaction.HitCount - before });
        Check("visuals_restore_without_moving_collider", !reaction.IsReacting
            && Vector3.Distance(body.localPosition, restBody) < 0.001f
            && Vector3.Distance(fist.localPosition, restFist) < 0.001f
            && dummyCollider.transform == dummy.transform
            && bodyRenderer.sharedMaterial.GetColor("_BaseColor") == materialColor,
            new { bodyError = Vector3.Distance(body.localPosition, restBody),
                fistError = Vector3.Distance(fist.localPosition, restFist) });

        Mouse(false, dummy.transform.position);
        yield return new WaitForSeconds(0.05f);
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("next_click_can_hit_again", reaction.HitCount == before + 2
            && health.CurrentHealth == 60,
            new { hits = reaction.HitCount - before });

        var misses = new[]
        {
            new { name = "out_of_range_misses", position = new Vector3(0f, 0f, 1.6f), aim = new Vector3(0f, 0f, 4f) },
            new { name = "behind_misses", position = new Vector3(0f, 0f, 2.6f), aim = new Vector3(0f, 0f, -2f) },
            new { name = "side_misses", position = new Vector3(0f, 0f, 2.6f), aim = new Vector3(5f, 0f, 2.6f) }
        };

        foreach (var item in misses)
        {
            Place(item.position, item.aim);
            yield return new WaitForSeconds(0.15f);
            before = reaction.HitCount;
            int previousHealth = health.CurrentHealth;
            Mouse(true, item.aim);
            yield return new WaitForSeconds(0.5f);
            Check(item.name, reaction.HitCount == before && health.CurrentHealth == previousHealth,
                new { hits = reaction.HitCount - before, damage = previousHealth - health.CurrentHealth });
        }

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        extraCollider = dummy.AddComponent<BoxCollider>();
        extraCollider.center = Vector3.up;
        extraCollider.size = new Vector3(0.6f, 1.4f, 0.6f);
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.15f);
        before = reaction.HitCount;
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("multiple_colliders_only_one_hit", reaction.HitCount == before + 1
            && health.CurrentHealth == 40,
            new { hits = reaction.HitCount - before });
        UnityEngine.Object.Destroy(extraCollider);
        yield return null;

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Verification-only blocker";
        wall.transform.position = new Vector3(0f, 1f, 3.3f);
        wall.transform.localScale = new Vector3(2f, 2f, 0.08f);
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.15f);
        before = reaction.HitCount;
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("wall_blocks_punch", reaction.HitCount == before && health.CurrentHealth == 40,
            new { hits = reaction.HitCount - before, health.CurrentHealth });
        UnityEngine.Object.Destroy(wall);
        yield return null;

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        dummyCollider.isTrigger = true;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.15f);
        before = reaction.HitCount;
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("trigger_volume_not_hittable", reaction.HitCount == before && health.CurrentHealth == 40,
            new { hits = reaction.HitCount - before });
        dummyCollider.isTrigger = false;

        Place(new Vector3(-4f, 0f, -4f), Vector3.zero);
        yield return new WaitForSeconds(0.15f);
        Vector3 moveStart = player.transform.position;
        Mouse(true, Vector3.zero);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
        yield return new WaitForSeconds(0.3f);
        Check("movement_works_during_punch", player.transform.position.x - moveStart.x > 0.7f,
            new { distanceX = player.transform.position.x - moveStart.x });
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState());
        yield return new WaitForSeconds(0.2f);

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        punch.enabled = false;
        yield return new WaitForSeconds(0.1f);
        before = reaction.HitCount;
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("disabled_attack_rejects_input", reaction.HitCount == before && !punch.IsAttacking
            && health.CurrentHealth == 40,
            new { hits = reaction.HitCount - before });
        punch.enabled = true;

        Check("invalid_damage_does_not_heal_or_hurt", !health.ApplyDamage(0)
            && !health.ApplyDamage(-20) && health.CurrentHealth == 40,
            new { health.CurrentHealth });

        Mouse(false, dummy.transform.position);
        yield return new WaitForSeconds(0.06f);
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("repeated_damage_reaches_low_health", health.CurrentHealth == 20
            && Mathf.Abs(fill.anchorMax.x - 0.2f) < 0.001f && healthLabel.text == "20 / 100",
            new { health.CurrentHealth, fillRatio = fill.anchorMax.x });

        Mouse(false, dummy.transform.position);
        yield return new WaitForSeconds(0.06f);
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("fifth_punch_defeats_dummy", health.CurrentHealth == 0 && health.IsDefeated
            && reaction.HitCount == 5,
            new { health.CurrentHealth, health.IsDefeated, reaction.HitCount });
        Check("five_real_punches_display_player_victory",
            GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>().Outcome
                == JujutsuDuel.Prototype.DuelOutcome.Victory
            && GameObject.Find("Prototype HUD/Duel Result/Outcome").GetComponent<TMPro.TMP_Text>().text == "VICTORY"
            && !reader.enabled && player.GetComponent<JujutsuDuel.Prototype.Health>().IsDamageStopped,
            "The stored scene result follows actual punch damage.");
        Check("defeated_hud", Mathf.Approximately(fill.anchorMax.x, 0f)
            && healthLabel.text == "0 / 100" && statusLabel.text == "DEFEATED",
            new { fillRatio = fill.anchorMax.x, label = healthLabel.text, status = statusLabel.text });
        properties.Clear();
        bodyRenderer.GetPropertyBlock(properties);
        Color defeatedColor = properties.GetColor("_BaseColor");
        Check("defeated_visual_stays_still", health.IsDefeated && !reaction.IsReacting
            && Vector3.Distance(body.localPosition, restBody) < 0.001f
            && properties.HasColor(Shader.PropertyToID("_BaseColor"))
            && Mathf.Abs(defeatedColor.r - defeatedColor.g) < 0.1f
            && defeatedColor.maxColorComponent < 0.5f,
            new { reaction.IsReacting, red = defeatedColor.r, green = defeatedColor.g });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Combat-defeated.png"));

        before = reaction.HitCount;
        Mouse(false, dummy.transform.position);
        yield return new WaitForSeconds(0.06f);
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.65f);
        Check("defeated_dummy_rejects_further_hits", health.CurrentHealth == 0
            && reaction.HitCount == before && !reaction.IsReacting && !health.ApplyDamage(1),
            new { health.CurrentHealth, additionalHits = reaction.HitCount - before });

        var boundaryObject = new GameObject("Verification-only health boundary");
        var boundaryHealth = boundaryObject.AddComponent<JujutsuDuel.Prototype.Health>();
        bool overkillApplied = boundaryHealth.ApplyDamage(int.MaxValue);
        Check("overkill_clamps_at_zero", overkillApplied && boundaryHealth.CurrentHealth == 0
            && boundaryHealth.IsDefeated && !boundaryHealth.ApplyDamage(1),
            new { boundaryHealth.CurrentHealth, boundaryHealth.IsDefeated });
        UnityEngine.Object.Destroy(boundaryObject);

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
        Check("all_basic_punches_leave_energy_full", energy.CurrentEnergy == energy.MaximumEnergy,
            new { energy.CurrentEnergy });
    }
    finally
    {
        if (wall != null) UnityEngine.Object.Destroy(wall);
        if (extraCollider != null) UnityEngine.Object.Destroy(extraCollider);
        dummyCollider.isTrigger = false;
        punch.enabled = true;
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Play-mode integration through synthetic Input System devices",
            checks = results
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Punch verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
