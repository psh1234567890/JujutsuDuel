if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode before running this verification.");
}

var player = GameObject.Find("Player");
var controller = player.GetComponent<CharacterController>();
var camera = Camera.main;
var runner = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var results = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Prototype-playtest.json");

if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Verification output must stay outside OneDrive.");
}

var gameViewType = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
var gameView = UnityEditor.EditorWindow.GetWindow(gameViewType);
var sizeIndex = gameViewType.GetProperty("selectedSizeIndex",
    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
    | System.Reflection.BindingFlags.NonPublic);

if (sizeIndex != null && sizeIndex.CanWrite)
{
    sizeIndex.SetValue(gameView, 0);
}

gameView.Focus();
var readerSettings = new UnityEditor.SerializedObject(runner);
var cameraSettings = new UnityEditor.SerializedObject(
    camera.GetComponent<JujutsuDuel.Prototype.PrototypeCamera>());
results.Add(new
{
    name = "scene_references",
    passed = readerSettings.FindProperty("viewCamera").objectReferenceValue == camera
        && readerSettings.FindProperty("aimMarker").objectReferenceValue != null
        && cameraSettings.FindProperty("target").objectReferenceValue == player.transform
});

var trainingHealth = GameObject.Find("TargetDummy").GetComponent<JujutsuDuel.Prototype.Health>();
results.Add(new
{
    name = "play_restart_restores_training_health",
    passed = trainingHealth.CurrentHealth == trainingHealth.MaximumHealth
        && !trainingHealth.IsDefeated
        && GameObject.Find("Prototype HUD/Dummy Health/Health Value")
            .GetComponent<TMPro.TMP_Text>().text == "100 / 100",
    health = trainingHealth.CurrentHealth
});

var trainingEnergy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var playerHealth = player.GetComponent<JujutsuDuel.Prototype.Health>();
results.Add(new
{
    name = "cleave_reference_is_ready_and_idle",
    passed = readerSettings.FindProperty("cleaveAttack").objectReferenceValue == player.GetComponent<JujutsuDuel.Prototype.CleaveAttack>()
        && !player.GetComponent<JujutsuDuel.Prototype.CleaveAttack>().IsAttacking
        && player.GetComponent<JujutsuDuel.Prototype.CleaveAttack>().enabled
});
results.Add(new
{
    name = "selected_profile_keeps_sukuna_reference_ready",
    passed = readerSettings.FindProperty("character").enumValueIndex >= 0
        && readerSettings.FindProperty("character").enumValueIndex <= 1
        && readerSettings.FindProperty("dismantleAttack").objectReferenceValue
            == player.GetComponent<JujutsuDuel.Prototype.DismantleAttack>()
        && player.GetComponent<JujutsuDuel.Prototype.DismantleAttack>().enabled
});
results.Add(new
{
    name = "defense_modes_restore_idle_references",
    passed = readerSettings.FindProperty("infinityDefense").objectReferenceValue == player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>()
        && readerSettings.FindProperty("domainAmplification").objectReferenceValue == player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>()
        && player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().enabled
        && player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().enabled
        && !player.GetComponent<JujutsuDuel.Prototype.InfinityDefense>().IsActive
        && !player.GetComponent<JujutsuDuel.Prototype.DomainAmplification>().IsActive
});
var sceneResult = GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>();
results.Add(new
{
    name = "play_restart_resets_restart_latch_and_keeps_hint_reference",
    passed = !sceneResult.IsRestarting
        && new SerializedObject(sceneResult).FindProperty("restartLabel").objectReferenceValue
            == GameObject.Find("Prototype HUD").transform.Find("Duel Result/Restart Hint").GetComponent<TMPro.TMP_Text>()
        && UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex >= 0
});
results.Add(new
{
    name = "play_restart_clears_match_stop_and_damage_freeze",
    passed = !playerHealth.IsDamageStopped && !trainingHealth.IsDamageStopped
        && !player.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
        && !GameObject.Find("TargetDummy").GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
});
results.Add(new
{
    name = "play_restart_clears_duel_result",
    passed = GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>().Outcome
        == JujutsuDuel.Prototype.DuelOutcome.Fighting
        && !GameObject.Find("Prototype HUD").transform.Find("Duel Result").gameObject.activeSelf
});
results.Add(new
{
    name = "play_restart_restores_actor_ko_controls",
    passed = player.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().enabled
        && GameObject.Find("TargetDummy").GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().enabled
        && runner.enabled && player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().enabled
        && player.GetComponent<JujutsuDuel.Prototype.PunchAttack>().enabled
        && player.GetComponent<JujutsuDuel.Prototype.CombatMotion>().enabled
});
results.Add(new
{
    name = "play_restart_restores_player_health_and_hud",
    passed = playerHealth != null && playerHealth.CurrentHealth == 100 && !playerHealth.IsDefeated
        && GameObject.Find("Prototype HUD/Player Health/Health Value")
            .GetComponent<TMPro.TMP_Text>().text == "100 / 100"
        && GameObject.Find("Prototype HUD/Player Health/Status")
            .GetComponent<TMPro.TMP_Text>().text == "PLAYER",
    health = playerHealth == null ? -1 : playerHealth.CurrentHealth
});
results.Add(new
{
    name = "play_restart_restores_energy",
    passed = trainingEnergy.CurrentEnergy == trainingEnergy.MaximumEnergy
        && GameObject.Find("Prototype HUD/Cursed Energy/Energy Value")
            .GetComponent<TMPro.TMP_Text>().text == "100 / 100",
    energy = trainingEnergy.CurrentEnergy
});

var ao = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("aoSpell").objectReferenceValue;
results.Add(new
{
    name = "play_restart_clears_ao",
    passed = ao.State == JujutsuDuel.Prototype.SpellState.Empty
        && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>().Length == 0
});

var aka = (JujutsuDuel.Prototype.HeldSpell)readerSettings.FindProperty("akaSpell").objectReferenceValue;
results.Add(new
{
    name = "play_restart_clears_aka_and_preserves_both_hand_references",
    passed = aka != null && aka != ao && aka.State == JujutsuDuel.Prototype.SpellState.Empty
        && new SerializedObject(aka).FindProperty("handAnchor").objectReferenceValue
            == player.transform.Find("Aka Hand Anchor")
});

var murasaki = player.GetComponent<JujutsuDuel.Prototype.MurasakiSpell>();
results.Add(new
{
    name = "play_restart_clears_murasaki_and_preserves_fusion_references",
    passed = murasaki != null && murasaki.State == JujutsuDuel.Prototype.SpellState.Empty
        && readerSettings.FindProperty("murasakiSpell").objectReferenceValue == murasaki
        && new SerializedObject(ao).FindProperty("fusionSpell").objectReferenceValue == murasaki
        && new SerializedObject(aka).FindProperty("fusionSpell").objectReferenceValue == murasaki
});

results.Add(new
{
    name = "play_restart_clears_dash_and_preserves_resource_reference",
    passed = !player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().IsDashing
        && new SerializedObject(player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>())
            .FindProperty("energy").objectReferenceValue == trainingEnergy
});

System.Collections.IEnumerator Verify()
{
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    int startFrame = Time.frameCount;

    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }

    void Reset(Vector3 position)
    {
        Keys();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(position, Quaternion.identity);
        controller.enabled = true;
        camera.transform.position = position + new Vector3(0f, 11f, -10f);
        camera.transform.LookAt(position + Vector3.up * 0.9f);
    }

    try
    {
        var cases = new[]
        {
            new { name = "W", keys = new[] { UnityEngine.InputSystem.Key.W }, direction = Vector3.forward },
            new { name = "A", keys = new[] { UnityEngine.InputSystem.Key.A }, direction = Vector3.left },
            new { name = "S", keys = new[] { UnityEngine.InputSystem.Key.S }, direction = Vector3.back },
            new { name = "D", keys = new[] { UnityEngine.InputSystem.Key.D }, direction = Vector3.right },
            new { name = "W+D", keys = new[] { UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.D }, direction = new Vector3(1f, 0f, 1f).normalized }
        };

        foreach (var item in cases)
        {
            Reset(new Vector3(-4f, 0f, -4f));
            yield return new WaitForSeconds(0.15f);
            Vector3 before = player.transform.position;
            float beforeTime = Time.time;
            Keys(item.keys);
            yield return new WaitForSeconds(0.6f);
            Vector3 movement = player.transform.position - before;
            movement.y = 0f;
            float speed = movement.magnitude / (Time.time - beforeTime);
            float directionDot = Vector3.Dot(movement.normalized, item.direction);
            results.Add(new
            {
                name = "movement_" + item.name,
                passed = Mathf.Abs(speed - 5.5f) < 0.65f && directionDot > 0.95f,
                speed,
                directionDot
            });
            Keys();
        }

        yield return new WaitForSeconds(0.15f);
        Vector3 stoppedAt = player.transform.position;
        yield return new WaitForSeconds(0.3f);
        float releaseDrift = Vector3.Distance(stoppedAt, player.transform.position);
        results.Add(new { name = "release_stops_movement", passed = releaseDrift < 0.03f, drift = releaseDrift });

        Reset(new Vector3(11.5f, 0f, -4f));
        yield return new WaitForSeconds(0.15f);
        Keys(UnityEngine.InputSystem.Key.D);
        yield return new WaitForSeconds(0.75f);
        results.Add(new
        {
            name = "wall_collision",
            passed = player.transform.position.x > 12f && player.transform.position.x < 12.4f,
            x = player.transform.position.x
        });
        Keys();

        Reset(new Vector3(0f, 0f, 1.8f));
        yield return new WaitForSeconds(0.15f);
        Keys(UnityEngine.InputSystem.Key.W);
        yield return new WaitForSeconds(0.6f);
        results.Add(new
        {
            name = "dummy_collision",
            passed = player.transform.position.z > 2.8f && player.transform.position.z < 3.2f,
            z = player.transform.position.z
        });
        Keys();

        Reset(new Vector3(0f, 0f, -4f));
        yield return new WaitForSeconds(0.2f);
        Vector3 desiredAim = new Vector3(4f, 0f, 2f);
        Vector3 screenPoint = camera.WorldToScreenPoint(desiredAim);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(screenPoint.x, screenPoint.y) });
        yield return new WaitForSeconds(0.4f);
        Vector3 aimDirection = desiredAim - player.transform.position;
        aimDirection.y = 0f;
        float facingDot = Vector3.Dot(player.transform.forward, aimDirection.normalized);
        float markerError = Vector3.Distance(GameObject.Find("AimMarker").transform.position,
            desiredAim + Vector3.up * 0.025f);
        results.Add(new { name = "mouse_aim", passed = facingDot > 0.98f && markerError < 0.1f, facingDot, markerError });

        Keys(UnityEngine.InputSystem.Key.D);
        yield return new WaitForSeconds(0.5f);
        Keys();
        yield return new WaitForSeconds(0.5f);
        float followError = Vector3.Distance(camera.transform.position,
            player.transform.position + new Vector3(0f, 11f, -10f));
        results.Add(new { name = "camera_follow", passed = followError < 0.15f, followError });
        results.Add(new { name = "grounded", passed = controller.isGrounded && Mathf.Abs(player.transform.position.y) < 0.15f, y = player.transform.position.y });
        results.Add(new { name = "frames_advance", passed = Time.frameCount > startFrame + 20, frames = Time.frameCount - startFrame });

        Reset(new Vector3(0f, 0f, -4f));
        yield return new WaitForSeconds(0.2f);
        screenPoint = camera.WorldToScreenPoint(new Vector3(0f, 0f, 4f));
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(screenPoint.x, screenPoint.y) });
        yield return new WaitForSeconds(0.2f);
    }
    finally
    {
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
    }

    string report = Newtonsoft.Json.JsonConvert.SerializeObject(new
    {
        scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
        method = "Play-mode integration checks through synthetic Input System devices",
        checks = results
    }, Newtonsoft.Json.Formatting.Indented);
    System.IO.File.WriteAllText(reportPath, report);
    Debug.Log("Prototype verification finished: " + reportPath);
}

runner.StartCoroutine(Verify());
return new { started = true, reportPath };
