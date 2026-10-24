// Fresh Play mode: actual Aka requests and isolated collision/motion integration probes.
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
var aka = (JujutsuDuel.Prototype.HeldSpell)new SerializedObject(reader)
    .FindProperty("akaSpell").objectReferenceValue;
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/AkaOrb.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
string reportPath = System.IO.Path.GetFullPath("Logs/AkaKnockback-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid output location.");
}

void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}

object Position(Vector3 value)
{
    return new { x = value.x, y = value.y, z = value.z };
}

GameObject Track(GameObject item)
{
    objects.Add(item);
    return item;
}

GameObject Actor(string name, Vector3 position, bool character = false, bool movable = true)
{
    var actor = Track(new GameObject("Verification-only " + name));
    actor.transform.position = position;
    actor.AddComponent<JujutsuDuel.Prototype.Health>();
    if (character)
    {
        var controller = actor.AddComponent<CharacterController>();
        controller.height = 2f;
        controller.radius = 0.45f;
        controller.center = Vector3.up;
        controller.stepOffset = 0f;
        controller.skinWidth = 0.01f;
        controller.minMoveDistance = 0f;
    }
    else
    {
        var collider = actor.AddComponent<CapsuleCollider>();
        collider.height = 2f;
        collider.radius = 0.45f;
        collider.center = Vector3.up;
        if (movable)
        {
            var body = actor.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }
    }
    actor.AddComponent<JujutsuDuel.Prototype.CombatMotion>();
    return actor;
}

GameObject Wall(Vector3 position, Vector3 scale)
{
    var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
    wall.name = "Verification-only knockback wall";
    wall.transform.position = position;
    wall.transform.localScale = scale;
    return wall;
}

JujutsuDuel.Prototype.SpellOrb Fire(GameObject target, int requestedDamage = 40)
{
    var owner = Track(new GameObject("Verification-only Aka owner"));
    owner.transform.position = target.transform.position - Vector3.forward * 3f;
    var orb = UnityEngine.Object.Instantiate(prefab);
    Track(orb.gameObject);
    orb.transform.position = owner.transform.position + Vector3.up * 1.4f;
    var settings = new SerializedObject(orb);
    settings.FindProperty("damage").intValue = requestedDamage;
    settings.ApplyModifiedPropertiesWithoutUndo();
    orb.Initialize(owner.transform);
    Physics.SyncTransforms();
    orb.Launch(Vector3.forward);
    return orb;
}

System.Collections.IEnumerator Verify()
{
    bool completed = false;
    bool readerEnabled = reader.enabled;
    float originalFixedStep = Time.fixedDeltaTime;
    int startFrame = Time.frameCount;
    reader.enabled = false;
    try
    {
        var settings = new SerializedObject(prefab);
        Check("aka_knockback_settings", settings.FindProperty("knockbackDistance").floatValue == 3f
            && Mathf.Approximately(settings.FindProperty("knockbackDuration").floatValue, 0.2f)
            && settings.FindProperty("persistenceDuration").floatValue == 0f,
            "Temporary 3m / 0.2s burst; Aka still disappears on impact.");
        foreach (string name in new[] { "AoOrb", "MurasakiOrb" })
        {
            var other = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Prototype/" + name + ".prefab").GetComponent<JujutsuDuel.Prototype.SpellOrb>());
            Check(name + "_has_no_knockback", other.FindProperty("knockbackDistance").floatValue == 0f,
                "Other spells do not start a knockback burst.");
        }

        Vector3 start = dummy.transform.position;
        Vector3 sourceAtImpact = Vector3.zero;
        Vector3 targetAtImpact = Vector3.zero;
        int hits = 0;
        void Hit(JujutsuDuel.Prototype.DamageResult result)
        {
            hits++;
            sourceAtImpact = player.transform.position;
            targetAtImpact = dummy.transform.position;
        }
        health.Damaged += Hit;
        aka.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.15f);
        Check("held_aka_does_not_push", Vector3.Distance(start, dummy.transform.position) < 0.001f
            && health.CurrentHealth == 100, Position(dummy.transform.position));
        aka.TryToggle(dummy.transform.position);
        yield return new WaitForSeconds(0.2f);
        Check("flying_aka_does_not_push", aka.State == JujutsuDuel.Prototype.SpellState.Flying
            && Vector3.Distance(start, dummy.transform.position) < 0.001f,
            Position(dummy.transform.position));
        float deadline = Time.time + 2f;
        while (hits == 0 && Time.time < deadline) yield return null;
        yield return new WaitForSeconds(0.06f);
        float partialDistance = Vector3.Distance(start, dummy.transform.position);
        Check("accepted_hit_starts_gradual_knockback", hits == 1 && health.CurrentHealth == 60
            && partialDistance > 0.1f && partialDistance < 2.5f,
            new { partialDistance, health.CurrentHealth });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Aka-knockback.png"));
        playerController.enabled = false;
        player.transform.position += Vector3.right * 4f;
        playerController.enabled = true;
        yield return new WaitForSeconds(0.25f);
        Vector3 displacement = dummy.transform.position - targetAtImpact;
        Vector3 expectedDirection = Vector3.ProjectOnPlane(targetAtImpact - sourceAtImpact, Vector3.up).normalized;
        Check("pushes_three_metres_away_from_caster_at_impact", Mathf.Abs(displacement.magnitude - 3f)
            < 0.04f && Vector3.Dot(displacement.normalized, expectedDirection) > 0.995f,
            new { displacement = Position(displacement), expected = Position(expectedDirection) });
        Check("knockback_keeps_height_and_single_damage_cost", Mathf.Abs(dummy.transform.position.y - start.y)
            < 0.001f && health.CurrentHealth == 60 && hits == 1 && reaction.HitCount == 1
            && energy.CurrentEnergy == 75 && aka.State == JujutsuDuel.Prototype.SpellState.Empty,
            new { health.CurrentHealth, reaction.HitCount, energy.CurrentEnergy });
        Vector3 stopped = dummy.transform.position;
        yield return new WaitForSeconds(0.15f);
        Check("burst_expires_without_drift", Vector3.Distance(stopped, dummy.transform.position) < 0.001f
            && !dummy.GetComponent<JujutsuDuel.Prototype.CombatMotion>().IsKnockedBack,
            Position(dummy.transform.position));
        health.Damaged -= Hit;

        var diagonal = Actor("diagonal", new Vector3(40f, 0f, 20f));
        var diagonalMotion = diagonal.GetComponent<JujutsuDuel.Prototype.CombatMotion>();
        Vector3 diagonalStart = diagonal.transform.position;
        diagonalMotion.TryKnockback(new Vector3(1f, 9f, 1f), 3f, 0.2f);
        yield return new WaitForSeconds(0.3f);
        Check("diagonal_is_normalized_and_horizontal", Mathf.Abs(Vector3.Distance(diagonalStart,
            diagonal.transform.position) - 3f) < 0.04f && Mathf.Abs(diagonal.transform.position.y) < 0.001f,
            Position(diagonal.transform.position - diagonalStart));
        Check("invalid_request_does_not_start_motion", !diagonalMotion.TryKnockback(Vector3.zero, 3f, 0.2f)
            && !diagonalMotion.TryKnockback(Vector3.forward, 0f, 0.2f)
            && !diagonalMotion.TryKnockback(Vector3.forward, 3f, 0f) && !diagonalMotion.IsKnockedBack,
            "Zero direction/distance/duration rejected.");

        var blocked = Actor("swept rigidbody", new Vector3(40f, 0f, 30f));
        var wall = Wall(new Vector3(40f, 1f, 31.2f), new Vector3(3f, 2f, 0.02f));
        Physics.SyncTransforms();
        blocked.GetComponent<JujutsuDuel.Prototype.CombatMotion>().TryKnockback(Vector3.forward, 100f, 0.02f);
        yield return new WaitForSeconds(0.1f);
        Check("fast_burst_cannot_cross_thin_wall", blocked.transform.position.z > 30.2f
            && blocked.transform.position.z <= wall.GetComponent<Collider>().bounds.min.z - 0.44f
            && !blocked.GetComponent<JujutsuDuel.Prototype.CombatMotion>().IsKnockedBack,
            Position(blocked.transform.position));
        UnityEngine.Object.Destroy(wall);
        var character = Actor("character controller", new Vector3(45f, 0f, 30f), true);
        wall = Wall(new Vector3(45f, 1f, 31.2f), new Vector3(3f, 2f, 0.02f));
        Physics.SyncTransforms();
        var characterMotion = character.GetComponent<JujutsuDuel.Prototype.CombatMotion>();
        characterMotion.TryKnockback(Vector3.forward, 3f, 0.2f);
        yield return new WaitForSeconds(0.3f);
        Check("character_controller_push_respects_wall", character.transform.position.z > 30.2f
            && character.transform.position.z < 30.8f && Mathf.Abs(character.transform.position.y) < 0.001f
            && !characterMotion.IsKnockedBack, Position(character.transform.position));
        UnityEngine.Object.Destroy(wall);
        yield return null;
        characterMotion.TryKnockback(Vector3.right, 3f, 0.2f);
        yield return new WaitForSeconds(0.04f);
        character.GetComponent<CharacterController>().enabled = false;
        Vector3 controllerOff = character.transform.position;
        yield return new WaitForSeconds(0.3f);
        character.GetComponent<CharacterController>().enabled = true;
        yield return new WaitForSeconds(0.04f);
        Check("disabled_controller_cancels_without_resume", Vector3.Distance(controllerOff,
            character.transform.position) < 0.001f && !characterMotion.IsKnockedBack,
            Position(character.transform.position));

        var lifecycle = Actor("lifecycle", new Vector3(50f, 0f, 30f));
        var motion = lifecycle.GetComponent<JujutsuDuel.Prototype.CombatMotion>();
        motion.TryKnockback(Vector3.forward, 3f, 0.2f);
        yield return new WaitForSeconds(0.04f);
        motion.enabled = false;
        Vector3 disabledAt = lifecycle.transform.position;
        yield return new WaitForSeconds(0.3f);
        motion.enabled = true;
        yield return new WaitForSeconds(0.04f);
        Check("disabled_motion_cancels_without_resume", Vector3.Distance(disabledAt,
            lifecycle.transform.position) < 0.001f && !motion.IsKnockedBack,
            Position(lifecycle.transform.position));
        motion.TryKnockback(Vector3.forward, 3f, 0.2f);
        yield return new WaitForSeconds(0.04f);
        lifecycle.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(100);
        Vector3 defeatedAt = lifecycle.transform.position;
        yield return new WaitForSeconds(0.25f);
        Check("defeat_stops_motion", Vector3.Distance(defeatedAt, lifecycle.transform.position) < 0.001f
            && !motion.IsKnockedBack, Position(lifecycle.transform.position));

        var fixedTarget = Actor("fixed health", new Vector3(55f, 0f, 30f), false, false);
        Check("fixed_health_not_teleported", !fixedTarget.GetComponent<JujutsuDuel.Prototype.CombatMotion>()
            .TryKnockback(Vector3.forward, 3f, 0.2f), Position(fixedTarget.transform.position));
        var noDamage = Actor("zero damage", new Vector3(40f, 0f, 45f));
        var defeated = Actor("already defeated", new Vector3(45f, 0f, 45f));
        var disabledHealth = Actor("disabled health", new Vector3(50f, 0f, 45f));
        var duplicate = Actor("multi collider", new Vector3(55f, 0f, 45f));
        defeated.GetComponent<JujutsuDuel.Prototype.Health>().ApplyDamage(100);
        disabledHealth.GetComponent<JujutsuDuel.Prototype.Health>().enabled = false;
        var extra = Track(new GameObject("Extra target collider"));
        extra.transform.SetParent(duplicate.transform, false);
        var extraCollider = extra.AddComponent<BoxCollider>();
        extraCollider.center = Vector3.up;
        extraCollider.size = new Vector3(0.8f, 1.8f, 0.8f);
        Fire(noDamage, 0);
        Fire(defeated);
        Fire(disabledHealth);
        Fire(duplicate);
        yield return new WaitForSeconds(0.6f);
        Check("zero_damage_does_not_push", noDamage.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth
            == 100 && Mathf.Abs(noDamage.transform.position.z - 45f) < 0.001f, Position(noDamage.transform.position));
        Check("defeated_hit_does_not_push", Mathf.Abs(defeated.transform.position.z - 45f) < 0.001f,
            Position(defeated.transform.position));
        Check("disabled_health_hit_does_not_push", Mathf.Abs(disabledHealth.transform.position.z - 45f)
            < 0.001f, Position(disabledHealth.transform.position));
        Check("multiple_colliders_get_one_damage_and_one_burst", duplicate.GetComponent<JujutsuDuel.Prototype.Health>()
            .CurrentHealth == 60 && Mathf.Abs(duplicate.transform.position.z - 48f) < 0.04f,
            Position(duplicate.transform.position));

        var behindWall = Actor("wall blocked hit", new Vector3(60f, 0f, 45f));
        Wall(new Vector3(60f, 1.4f, 43.5f), new Vector3(3f, 3f, 0.02f));
        Fire(behindWall);
        yield return new WaitForSeconds(0.4f);
        Check("blocked_shot_deals_no_damage_or_push", behindWall.GetComponent<JujutsuDuel.Prototype.Health>()
            .CurrentHealth == 100 && Mathf.Abs(behindWall.transform.position.z - 45f) < 0.001f,
            Position(behindWall.transform.position));

        var longStep = Actor("long physics step", new Vector3(65f, 0f, 30f));
        Time.fixedDeltaTime = 0.25f;
        longStep.GetComponent<JujutsuDuel.Prototype.CombatMotion>().TryKnockback(Vector3.forward, 3f, 0.2f);
        yield return new WaitForFixedUpdate();
        yield return null;
        Check("long_physics_step_clamps_final_distance", Mathf.Abs(longStep.transform.position.z - 33f)
            < 0.04f, Position(longStep.transform.position));
        Time.fixedDeltaTime = originalFixedStep;

        // A 3m/s push exactly cancels a 3m/s pull during the burst, then the pull continues.
        var aoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/AoOrb.prefab")
            .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
        var fieldOwner = Track(new GameObject("Verification-only Ao owner"));
        fieldOwner.transform.position = new Vector3(75f, 0f, -4f);
        wall = Wall(new Vector3(75f, 1.4f, 0f), new Vector3(2f, 3f, 0.02f));
        var field = UnityEngine.Object.Instantiate(aoPrefab);
        Track(field.gameObject);
        field.transform.position = new Vector3(75f, 1.4f, -1f);
        field.Initialize(fieldOwner.transform);
        Physics.SyncTransforms();
        field.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.15f);
        UnityEngine.Object.Destroy(wall);
        yield return null;
        var combined = Actor("combined pull push", new Vector3(75f, 0f, field.transform.position.z + 2f));
        Vector3 combinedStart = combined.transform.position;
        Physics.SyncTransforms();
        combined.GetComponent<JujutsuDuel.Prototype.CombatMotion>().TryKnockback(Vector3.forward, 0.6f, 0.2f);
        yield return new WaitForSeconds(0.1f);
        Check("ao_pull_and_knockback_sum_in_one_step", Vector3.Distance(combinedStart,
            combined.transform.position) < 0.04f, Position(combined.transform.position));
        yield return new WaitForSeconds(0.3f);
        Check("ao_pull_continues_after_burst", combined.transform.position.z < combinedStart.z - 0.3f
            && combined.GetComponent<JujutsuDuel.Prototype.Health>().CurrentHealth == 100,
            Position(combined.transform.position));
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        Time.fixedDeltaTime = originalFixedStep;
        foreach (var item in objects)
        {
            if (item != null) UnityEngine.Object.Destroy(item);
        }
        reader.enabled = readerEnabled;
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
            method = "Actual Aka lifecycle and isolated Play-mode motion/physics probes",
            completed,
            checks
        }, Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Aka knockback verification finished: " + reportPath);
    }
}

reader.StartCoroutine(Verify());
return new { started = true, reportPath };
