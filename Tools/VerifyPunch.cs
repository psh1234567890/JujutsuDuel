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
var dummyCollider = dummy.GetComponent<CapsuleCollider>();
var body = dummy.transform.Find("Visual");
var bodyRenderer = body.GetComponent<Renderer>();
var fist = player.transform.Find("Right Fist");
var camera = Camera.main;
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var results = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/Punch-playtest.json");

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
            && body.GetComponent<Collider>() == null,
            "Input, fist, dummy reaction and fixed root collider are connected.");

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        int before = reaction.HitCount;
        Mouse(true, dummy.transform.position);
        yield return null;
        Check("click_starts_windup", punch.IsAttacking && reaction.HitCount == before,
            new { punch.IsAttacking, hits = reaction.HitCount - before });
        Mouse(false, dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        var properties = new MaterialPropertyBlock();
        bodyRenderer.GetPropertyBlock(properties);
        Check("front_hit_and_feedback", reaction.HitCount == before + 1
            && reaction.IsReacting && fist.localPosition.z > restFist.z + 0.25f
            && body.localPosition != restBody
            && properties.GetColor("_BaseColor") != materialColor,
            new { hits = reaction.HitCount - before, reaction.IsReacting,
                fistZ = fist.localPosition.z, recoil = Vector3.Distance(body.localPosition, restBody) });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Punch-hit.png"));

        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.12f);
        Check("recovery_rejects_extra_click", reaction.HitCount == before + 1,
            new { hits = reaction.HitCount - before });
        yield return new WaitForSeconds(0.7f);
        Check("holding_does_not_repeat", reaction.HitCount == before + 1 && !punch.IsAttacking,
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
        Check("next_click_can_hit_again", reaction.HitCount == before + 2,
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
            Mouse(true, item.aim);
            yield return new WaitForSeconds(0.5f);
            Check(item.name, reaction.HitCount == before, new { hits = reaction.HitCount - before });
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
        Check("multiple_colliders_only_one_hit", reaction.HitCount == before + 1,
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
        Check("wall_blocks_punch", reaction.HitCount == before, new { hits = reaction.HitCount - before });
        UnityEngine.Object.Destroy(wall);
        yield return null;

        Place(new Vector3(0f, 0f, 2.6f), dummy.transform.position);
        dummyCollider.isTrigger = true;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.15f);
        before = reaction.HitCount;
        Mouse(true, dummy.transform.position);
        yield return new WaitForSeconds(0.5f);
        Check("trigger_volume_not_hittable", reaction.HitCount == before,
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
        Check("disabled_attack_rejects_input", reaction.HitCount == before && !punch.IsAttacking,
            new { hits = reaction.HitCount - before });
        punch.enabled = true;

        Place(new Vector3(0f, 0f, -4f), dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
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
