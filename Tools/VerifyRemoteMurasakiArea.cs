// Fresh Play mode. Exercise the independent area attack before wiring field fusion.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}
var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var dummy = GameObject.Find("TargetDummy");
var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/RemoteMurasaki.prefab")
    .GetComponent<JujutsuDuel.Prototype.RemoteMurasaki>();
var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Prototype/Murasaki.mat");
Color originalColor = material.GetColor("_BaseColor");
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
var events = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
string reportPath = System.IO.Path.GetFullPath("Logs/RemoteMurasakiArea-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid report location.");
}
void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}
GameObject Track(GameObject item)
{
    objects.Add(item);
    return item;
}
JujutsuDuel.Prototype.Health Actor(string name, Vector3 position)
{
    var item = Track(new GameObject("Verification-only " + name));
    item.transform.position = position;
    var health = item.AddComponent<JujutsuDuel.Prototype.Health>();
    var collider = item.AddComponent<CapsuleCollider>();
    collider.center = Vector3.up;
    collider.height = 2f;
    collider.radius = 0.45f;
    health.Damaged += result => events.Add(result);
    return health;
}
JujutsuDuel.Prototype.RemoteMurasaki Blast(Vector3 position, Transform owner)
{
    var blast = UnityEngine.Object.Instantiate(prefab);
    Track(blast.gameObject);
    blast.transform.position = position;
    blast.Initialize(owner);
    Physics.SyncTransforms();
    return blast;
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    bool readerEnabled = reader.enabled;
    reader.enabled = false;
    int startFrame = Time.frameCount;
    try
    {
        var owner = Actor("owner", new Vector3(40f, 0f, 40f));
        var near = Actor("near", new Vector3(42f, 0f, 40f));
        var multiple = Actor("multiple colliders", new Vector3(38f, 0f, 40f));
        var extra = Track(new GameObject("Extra collider"));
        extra.transform.SetParent(multiple.transform, false);
        extra.AddComponent<SphereCollider>().center = Vector3.up;
        var outside = Actor("outside center radius", new Vector3(43.1f, 0f, 40f));
        var blocked = Actor("wall occluded", new Vector3(40f, 0f, 42f));
        var trigger = Actor("trigger only", new Vector3(40f, 0f, 38f));
        trigger.GetComponent<Collider>().isTrigger = true;
        var disabled = Actor("disabled health", new Vector3(42f, 0f, 42f));
        disabled.enabled = false;
        var defeated = Actor("defeated", new Vector3(38f, 0f, 42f));
        defeated.ApplyDamage(100);
        events.Clear();
        var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        wall.transform.position = new Vector3(40f, 1.4f, 41f);
        wall.transform.localScale = new Vector3(1.5f, 3f, 0.02f);
        var blast = Blast(new Vector3(40f, 1.4f, 40f), owner.transform);
        Check("prefab_has_no_physical_colliders", blast.GetComponentsInChildren<Collider>().Length == 0,
            "Core and warning ring do not block actors or projectiles.");
        Check("cannot_initialize_twice", !blast.Initialize(owner.transform), "No attack reset or new ID.");
        yield return new WaitForSeconds(0.12f);
        Check("warning_has_no_early_damage", !blast.IsDetonated && near.CurrentHealth == 100
            && multiple.CurrentHealth == 100 && events.Count == 0, new { near.CurrentHealth, events.Count });
        Check("warning_ring_matches_radius", blast.GetComponentInChildren<LineRenderer>().positionCount == 64
            && Mathf.Abs(blast.GetComponentInChildren<LineRenderer>().GetPosition(0).magnitude - 3f) < 0.001f,
            "Visible 3m ground-plane ring.");
        owner.transform.position += Vector3.back;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.3f);
        Check("single_pulse_hits_multiple_targets", blast.IsDetonated && near.CurrentHealth == 20
            && multiple.CurrentHealth == 20 && events.Count == 2,
            new { near = near.CurrentHealth, multiple = multiple.CurrentHealth, events.Count });
        Check("multiple_colliders_deduplicated", events.FindAll(e => e.Target == multiple).Count == 1,
            new { multiple.CurrentHealth });
        Check("owner_excluded_inside_radius", owner.CurrentHealth == 100, new { owner.CurrentHealth });
        Check("target_center_outside_radius_excluded", outside.CurrentHealth == 100,
            new { outside.CurrentHealth });
        Check("thin_wall_blocks_blast", blocked.CurrentHealth == 100, new { blocked.CurrentHealth });
        Check("trigger_only_target_excluded", trigger.CurrentHealth == 100, new { trigger.CurrentHealth });
        Check("disabled_and_defeated_excluded", disabled.CurrentHealth == 100 && defeated.CurrentHealth == 0,
            new { disabled = disabled.CurrentHealth, defeated = defeated.CurrentHealth });
        Check("shared_attack_id_and_remote_kind", events.Count == 2
            && events[0].Attack.AttackId == events[1].Attack.AttackId
            && events[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.RemoteMurasaki
            && events[0].Attack.Attacker == owner.transform && events[0].ActualDamage == 80,
            new { id = events[0].Attack.AttackId, kind = events[0].Attack.Kind.ToString() });
        Check("blast_stays_at_world_position", Vector3.Distance(blast.transform.position,
            new Vector3(40f, 1.4f, 40f)) < 0.001f, "Moving caster does not move the attack.");
        yield return new WaitForSeconds(0.1f);
        Check("lingering_visual_does_not_repeat_damage", events.Count == 2 && near.CurrentHealth == 20,
            new { events.Count, near.CurrentHealth });
        yield return new WaitForSeconds(0.2f);
        Check("effect_expires", blast == null, new { expired = blast == null });

        var unarmedTarget = Actor("unarmed probe", new Vector3(60f, 0f, 0f));
        var unarmed = UnityEngine.Object.Instantiate(prefab);
        Track(unarmed.gameObject);
        unarmed.transform.position = unarmedTarget.transform.position + Vector3.up * 1.4f;
        yield return new WaitForSeconds(0.4f);
        Check("uninitialized_prefab_cannot_attack", !unarmed.IsDetonated && unarmedTarget.CurrentHealth == 100,
            new { unarmedTarget.CurrentHealth });
        UnityEngine.Object.Destroy(unarmed.gameObject);
        var lifecycleOwner = Actor("lifecycle owner", new Vector3(70f, 0f, 0f));
        var lifecycleTarget = Actor("lifecycle target", new Vector3(72f, 0f, 0f));
        var cancelled = Blast(new Vector3(70f, 1.4f, 0f), lifecycleOwner.transform);
        cancelled.enabled = false;
        yield return new WaitForSeconds(0.4f);
        Check("disabled_effect_cannot_attack_later", cancelled == null && lifecycleTarget.CurrentHealth == 100,
            new { lifecycleTarget.CurrentHealth });
        cancelled = Blast(new Vector3(70f, 1.4f, 0f), lifecycleOwner.transform);
        lifecycleOwner.gameObject.SetActive(false);
        yield return new WaitForSeconds(0.4f);
        Check("disabled_owner_cancels_warning", cancelled == null && lifecycleTarget.CurrentHealth == 100,
            new { lifecycleTarget.CurrentHealth });

        var movingOut = Actor("exit warning", new Vector3(92f, 0f, 0f));
        var movingIn = Actor("enter warning", new Vector3(93.5f, 0f, 1f));
        var blastOwner = Actor("moving probe owner", new Vector3(90f, 0f, -4f));
        Blast(new Vector3(90f, 1.4f, 0f), blastOwner.transform);
        yield return new WaitForSeconds(0.1f);
        movingOut.transform.position = new Vector3(94f, 0f, 0f);
        movingIn.transform.position = new Vector3(92f, 0f, 1f);
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.3f);
        Check("warning_allows_exit_before_detonation", movingOut.CurrentHealth == 100,
            new { movingOut.CurrentHealth });
        Check("targets_are_sampled_at_detonation", movingIn.CurrentHealth == 20,
            new { movingIn.CurrentHealth });

        var sceneBlast = Blast(new Vector3(0f, 1.4f, 3f), player.transform);
        yield return new WaitForSeconds(0.12f);
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Remote-murasaki-warning.png"));
        yield return new WaitForSeconds(0.3f);
        Check("area_attack_uses_scene_health_and_hud", dummy.GetComponent<JujutsuDuel.Prototype.Health>()
            .CurrentHealth == 20 && dummy.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>().HitCount == 1
            && GameObject.Find("Prototype HUD/Dummy Health/Health Value").GetComponent<TMPro.TMP_Text>()
            .text == "20 / 100", "80 damage via common Health and HUD events; no fusion input yet.");
        Check("shared_material_not_modified", material.GetColor("_BaseColor") == originalColor,
            "Core flashes use MaterialPropertyBlock.");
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
        { completed, method = "Independent area attack in fresh Play mode; fusion input not connected", checks },
            Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Remote Murasaki area verification finished: " + reportPath);
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath };
