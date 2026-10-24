// Fresh Play mode. Real spell lifecycle plus isolated physics/movement edge cases.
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
var playerController = player.GetComponent<CharacterController>();
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var reaction = dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var ao = (JujutsuDuel.Prototype.HeldSpell)new SerializedObject(reader)
    .FindProperty("aoSpell").objectReferenceValue;
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/AoOrb.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
string reportPath = System.IO.Path.GetFullPath("Logs/AoPull-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid output location.");
}

void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}

object Position(Vector3 point)
{
    return new { x = point.x, y = point.y, z = point.z };
}

float HorizontalDistance(Vector3 a, Vector3 b)
{
    return Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
}

GameObject Track(GameObject item)
{
    objects.Add(item);
    return item;
}

GameObject Actor(string name, Vector3 position, bool character = false, bool movable = true)
{
    var item = Track(new GameObject("Verification-only " + name));
    item.transform.position = position;
    item.AddComponent<JujutsuDuel.Prototype.Health>();
    if (character)
    {
        var controller = item.AddComponent<CharacterController>();
        controller.height = 2f;
        controller.radius = 0.45f;
        controller.center = Vector3.up;
        controller.stepOffset = 0f;
        controller.minMoveDistance = 0f;
        controller.skinWidth = 0.01f;
    }
    else
    {
        var capsule = item.AddComponent<CapsuleCollider>();
        capsule.height = 2f;
        capsule.radius = 0.45f;
        capsule.center = Vector3.up;
        if (movable)
        {
            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }
    }
    return item;
}

GameObject Wall(Vector3 position, Vector3 scale)
{
    var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
    wall.name = "Verification-only pull blocker";
    wall.transform.position = position;
    wall.transform.localScale = scale;
    return wall;
}

System.Collections.IEnumerator Verify()
{
    bool completed = false;
    bool readerEnabled = reader.enabled;
    int startFrame = Time.frameCount;
    reader.enabled = false;
    try
    {
        var configured = new SerializedObject(prefab);
        Check("ao_pull_settings", configured.FindProperty("pullRadius").floatValue == 3f
            && configured.FindProperty("pullSpeed").floatValue == 3f
            && configured.FindProperty("persistenceDuration").floatValue == 3f,
            "Ao radius=3m, speed=3m/s, duration=3s; provisional values.");
        Check("dummy_keeps_capsule_and_gains_kinematic_body", dummy.GetComponent<CapsuleCollider>() != null
            && dummy.GetComponent<Rigidbody>() != null && dummy.GetComponent<Rigidbody>().isKinematic
            && !dummy.GetComponent<Rigidbody>().useGravity, "No automatic movement or gravity.");
        foreach (string name in new[] { "AkaOrb", "MurasakiOrb" })
        {
            var other = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Prototype/" + name + ".prefab")
                .GetComponent<JujutsuDuel.Prototype.SpellOrb>());
            Check(name + "_has_no_pull", other.FindProperty("pullRadius").floatValue == 0f
                && other.FindProperty("pullSpeed").floatValue == 0f,
                "Other spell prefabs retain disabled attraction.");
        }

        Vector3 dummyStart = dummy.transform.position;
        Vector3 playerStart = player.transform.position;
        int energyStart = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy;
        ao.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.25f);
        Check("held_ao_does_not_pull", Vector3.Distance(dummy.transform.position, dummyStart) < 0.001f,
            Position(dummy.transform.position));
        ao.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        Check("flying_ao_does_not_pull", ao.State == JujutsuDuel.Prototype.SpellState.Flying
            && Vector3.Distance(dummy.transform.position, dummyStart) < 0.001f,
            new { state = ao.State.ToString(), position = Position(dummy.transform.position) });
        float deadline = Time.time + 2f;
        while (ao.State == JujutsuDuel.Prototype.SpellState.Flying && Time.time < deadline)
        {
            yield return null;
        }
        var sceneField = ao.ActiveOrb;
        Vector3 fieldPosition = sceneField.transform.position;
        float hitAt = Time.time;
        yield return new WaitForSeconds(0.08f);
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Ao-pull-dummy.png"));
        yield return new WaitForSeconds(0.52f);
        Check("persistent_ao_pulls_actual_dummy", ao.State == JujutsuDuel.Prototype.SpellState.Persistent
            && HorizontalDistance(dummy.transform.position, fieldPosition)
                < HorizontalDistance(dummyStart, fieldPosition) - 0.35f,
            new { before = Position(dummyStart), after = Position(dummy.transform.position),
                field = Position(fieldPosition) });
        Check("pull_is_horizontal_and_field_stays_fixed", Mathf.Abs(dummy.transform.position.y - dummyStart.y)
            < 0.001f && Vector3.Distance(sceneField.transform.position, fieldPosition) < 0.001f,
            new { dummy = Position(dummy.transform.position), field = Position(sceneField.transform.position) });
        Check("pull_does_not_repeat_damage_or_energy_cost", health.CurrentHealth == 60
            && reaction.HitCount == 1
            && player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>().CurrentEnergy == energyStart - 25,
            new { health.CurrentHealth, reaction.HitCount });
        Check("owner_not_pulled", Vector3.Distance(player.transform.position, playerStart) < 0.001f,
            Position(player.transform.position));
        Check("target_does_not_overshoot_center", Vector3.Dot(
            Vector3.ProjectOnPlane(dummyStart - fieldPosition, Vector3.up),
            Vector3.ProjectOnPlane(dummy.transform.position - fieldPosition, Vector3.up)) >= -0.001f,
            new { distance = HorizontalDistance(dummy.transform.position, fieldPosition) });
        while (sceneField != null && Time.time - hitAt < 3.5f)
        {
            yield return null;
        }
        Vector3 expiredPosition = dummy.transform.position;
        yield return new WaitForSeconds(0.2f);
        Check("expiry_stops_pull_and_keeps_single_hit", sceneField == null && ao.ActiveOrb == null
            && Vector3.Distance(dummy.transform.position, expiredPosition) < 0.001f
            && health.CurrentHealth == 60 && reaction.HitCount == 1,
            new { health.CurrentHealth, reaction.HitCount, position = Position(expiredPosition) });

        // Fixtures outside the arena isolate range, blockers and duplicate colliders.
        var owner = Actor("field owner", new Vector3(40f, 0f, 36f));
        var impactWall = Wall(new Vector3(40f, 1.4f, 40f), new Vector3(2f, 3f, 0.1f));
        var orb = UnityEngine.Object.Instantiate(prefab);
        Track(orb.gameObject);
        orb.transform.position = new Vector3(40f, 1.4f, 39f);
        orb.Initialize(owner.transform);
        Physics.SyncTransforms();
        orb.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.15f);
        Check("fixture_uses_real_impact_persistence", orb != null && orb.IsPersistent,
            new { persistent = orb != null && orb.IsPersistent });
        UnityEngine.Object.Destroy(impactWall);
        yield return null;
        Vector3 origin = new Vector3(orb.transform.position.x, 0f, orb.transform.position.z);
        owner.GetComponent<Rigidbody>().position = origin + new Vector3(1.7f, 0f, -1.8f);
        Vector3 ownerInRangeStart = owner.GetComponent<Rigidbody>().position;
        var near = Actor("single collider", origin + Vector3.right * 2.6f);
        var multiple = Actor("multiple colliders", origin + Vector3.left * 2.6f);
        var extra = Track(new GameObject("Extra capsule"));
        extra.transform.SetParent(multiple.transform, false);
        var extraCollider = extra.AddComponent<CapsuleCollider>();
        extraCollider.height = 1.8f;
        extraCollider.radius = 0.4f;
        extraCollider.center = Vector3.up;
        var far = Actor("out of range", origin + Vector3.forward * 3.5f);
        var dead = Actor("defeated", origin + new Vector3(0f, 0f, -2.6f));
        dead.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(100);
        var disabled = Actor("disabled health", origin + new Vector3(2f, 0f, 2f));
        disabled.GetComponent<JujutsuDuel.Prototype.Health>().enabled = false;
        var fixedTarget = Actor("immovable target", origin + new Vector3(-2f, 0f, 2f), false, false);
        Physics.SyncTransforms();
        Vector3 nearStart = near.transform.position;
        Vector3 multipleStart = multiple.transform.position;
        Vector3 farStart = far.transform.position;
        Vector3 deadStart = dead.transform.position;
        Vector3 disabledStart = disabled.transform.position;
        Vector3 fixedStart = fixedTarget.transform.position;
        float sampleStart = Time.fixedTime;
        yield return new WaitForSeconds(0.2f);
        float nearTravel = Vector3.Distance(nearStart, near.transform.position);
        float multipleTravel = Vector3.Distance(multipleStart, multiple.transform.position);
        float expectedTravel = 3f * (Time.fixedTime - sampleStart);
        Check("multiple_colliders_pull_once_per_target", nearTravel > 0.3f
            && Mathf.Abs(nearTravel - multipleTravel) < 0.07f,
            new { nearTravel, multipleTravel });
        Check("pull_speed_uses_physics_time", Mathf.Abs(nearTravel - expectedTravel) < 0.08f,
            new { nearTravel, expectedTravel });
        Check("movable_healthy_owner_inside_range_is_excluded", Vector3.Distance(ownerInRangeStart,
            owner.transform.position) < 0.001f
            && owner.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100,
            Position(owner.transform.position));
        Check("out_of_range_target_not_pulled", Vector3.Distance(farStart, far.transform.position) < 0.001f,
            Position(far.transform.position));
        Check("defeated_target_not_pulled", Vector3.Distance(deadStart, dead.transform.position) < 0.001f,
            Position(dead.transform.position));
        Check("disabled_health_not_pulled", Vector3.Distance(disabledStart, disabled.transform.position) < 0.001f,
            Position(disabled.transform.position));
        Check("immovable_target_not_teleported", Vector3.Distance(fixedStart, fixedTarget.transform.position)
            < 0.001f, Position(fixedTarget.transform.position));
        Check("unhit_targets_take_no_damage", near.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth
            == 100 && multiple.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100,
            "Attraction never calls ApplyDamage.");

        var behindWall = Actor("occluded target", origin + Vector3.forward * 2.5f);
        var wall = Wall(origin + new Vector3(0f, 1.4f, 1.2f), new Vector3(3f, 3f, 0.02f));
        Physics.SyncTransforms();
        Vector3 behindStart = behindWall.transform.position;
        yield return new WaitForSeconds(0.2f);
        Check("thin_wall_blocks_attraction", Vector3.Distance(behindStart, behindWall.transform.position)
            < 0.001f, Position(behindWall.transform.position));
        UnityEngine.Object.Destroy(wall);
        UnityEngine.Object.Destroy(far);
        yield return null;
        yield return new WaitForSeconds(0.2f);
        Check("clearing_wall_allows_pull", Vector3.Distance(behindStart, behindWall.transform.position) > 0.3f,
            Position(behindWall.transform.position));

        foreach (var actor in new[] { near, multiple, dead, disabled, fixedTarget, behindWall })
        {
            UnityEngine.Object.Destroy(actor);
        }
        yield return null;

        // Collider geometry blocks motion even if its top does not block the center sight ray.
        var lowWall = Wall(origin + new Vector3(0f, 0.1f, -1.2f), new Vector3(2f, 0.2f, 0.02f));
        var blockedBody = Actor("swept body", origin + Vector3.back * 2.6f);
        Vector3 blockedBodyStart = blockedBody.transform.position;
        var character = Actor("character controller", origin + new Vector3(2.6f, 0f, -0.6f), true);
        Vector3 characterStart = character.transform.position;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.65f);
        Check("kinematic_sweep_does_not_cross_low_thin_wall", blockedBody.transform.position.z
            <= lowWall.GetComponent<Collider>().bounds.min.z - 0.15f
            && Vector3.Distance(blockedBodyStart, blockedBody.transform.position) > 0.3f,
            new { target = Position(blockedBody.transform.position), wallZ = lowWall.transform.position.z });
        Check("character_controller_can_be_pulled_horizontally", Vector3.Distance(characterStart,
            character.transform.position) > 0.3f && Mathf.Abs(character.transform.position.y) < 0.001f,
            Position(character.transform.position));
        var characterController = character.GetComponent<CharacterController>();
        characterController.enabled = false;
        Vector3 disabledControllerStart = character.transform.position;
        yield return new WaitForSeconds(0.1f);
        Check("disabled_controller_not_teleported", Vector3.Distance(disabledControllerStart,
            character.transform.position) < 0.001f, Position(character.transform.position));
        var ownerProbe = Actor("owner lifecycle target", origin + Vector3.forward * 2.5f);
        owner.SetActive(false);
        Physics.SyncTransforms();
        Vector3 ownerDisabledStart = ownerProbe.transform.position;
        yield return new WaitForSeconds(0.15f);
        Check("inactive_owner_stops_attraction", Vector3.Distance(ownerDisabledStart, ownerProbe.transform.position)
            < 0.001f, Position(ownerProbe.transform.position));
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        foreach (var item in objects)
        {
            if (item != null) UnityEngine.Object.Destroy(item);
        }
        reader.enabled = readerEnabled;
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Real spell requests and isolated Play-mode physics probes",
            completed,
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Ao pull verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
