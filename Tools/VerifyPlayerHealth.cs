// Fresh Play mode. Damage the scene player using real projectiles from a temporary opponent.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}
var player = GameObject.Find("Player");
var reader = player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>();
var health = player.GetComponent<JujutsuDuel.Prototype.Health>();
var reaction = player.GetComponent<JujutsuDuel.Prototype.DummyHitReaction>();
var motion = player.GetComponent<JujutsuDuel.Prototype.CombatMotion>();
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var dummyHealth = GameObject.Find("TargetDummy").GetComponent<JujutsuDuel.Prototype.Health>();
var panel = GameObject.Find("Prototype HUD/Player Health");
var binding = panel.GetComponent<JujutsuDuel.Prototype.DummyHealthBar>();
var label = panel.transform.Find("Health Value").GetComponent<TMPro.TMP_Text>();
var status = panel.transform.Find("Status").GetComponent<TMPro.TMP_Text>();
var fill = panel.transform.Find("Track/Fill").GetComponent<RectTransform>();
var body = player.transform.Find("Visual").GetComponent<Renderer>();
var material = body.sharedMaterial;
Color materialColor = material.GetColor("_BaseColor");
var objects = new System.Collections.Generic.List<GameObject>();
var events = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
var checks = new System.Collections.Generic.List<object>();
string reportPath = System.IO.Path.GetFullPath("Logs/PlayerHealth-playtest.json");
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
JujutsuDuel.Prototype.SpellOrb Fire(string prefabName, Transform owner, Vector3 position, Vector3 direction)
{
    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/" + prefabName + ".prefab")
        .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
    var orb = UnityEngine.Object.Instantiate(prefab);
    Track(orb.gameObject);
    orb.transform.position = position;
    orb.Initialize(owner);
    orb.Launch(direction);
    return orb;
}
void RemoveFixtures()
{
    foreach (var item in objects)
    {
        if (item != null)
        {
            item.SetActive(false);
            UnityEngine.Object.Destroy(item);
        }
    }
    objects.Clear();
}
void Record(JujutsuDuel.Prototype.DamageResult result)
{
    events.Add(result);
}
System.Collections.IEnumerator Verify()
{
    bool originalReaderEnabled = reader.enabled;
    bool completed = false;
    int startFrame = Time.frameCount;
    reader.enabled = false;
    health.Damaged += Record;
    try
    {
        Check("fresh_player_health_and_hud", health.CurrentHealth == 100 && health.MaximumHealth == 100
            && label.text == "100 / 100" && status.text == "PLAYER" && fill.anchorMax.x == 1f,
            new { health.CurrentHealth, label = label.text, status = status.text });
        var settings = new SerializedObject(binding);
        Check("player_binding_and_motion_use_scene_player", settings.FindProperty("targetHealth").objectReferenceValue == health
            && motion != null && reaction != null, "Existing generic Health, CombatMotion and reaction components reused.");
        bool raycasts = false;
        foreach (var graphic in panel.GetComponentsInChildren<UnityEngine.UI.Graphic>())
        {
            raycasts |= graphic.raycastTarget;
        }
        var panelRect = panel.GetComponent<RectTransform>();
        Check("new_hud_is_visible_and_does_not_capture_input", !raycasts && panelRect.rect.width > 0f
            && panelRect.rect.height > 0f && panelRect.anchorMin == Vector2.zero
            && panelRect.anchoredPosition == new Vector2(24f, 24f), "Bottom-left health panel; existing energy HUD retained.");
        Check("dummy_hud_remains_independent", dummyHealth.CurrentHealth == 100
            && GameObject.Find("Prototype HUD/Dummy Health/Status").GetComponent<TMPro.TMP_Text>().text == "DUMMY",
            new { dummyHealth.CurrentHealth });

        player.transform.rotation = Quaternion.LookRotation(Vector3.back);
        player.GetComponent<JujutsuDuel.Prototype.PunchAttack>().TryPunch();
        yield return new WaitForSeconds(0.5f);
        Check("player_punch_does_not_damage_own_new_health", health.CurrentHealth == 100 && events.Count == 0,
            new { health.CurrentHealth, events = events.Count });
        foreach (string spell in new[] { "AoOrb", "AkaOrb", "MurasakiOrb" })
        {
            var selfOrb = Fire(spell, player.transform, player.transform.position + Vector3.up * 1.4f
                + Vector3.right * 0.05f, Vector3.right);
            yield return new WaitForSeconds(0.15f);
            Check(spell + "_ignores_owners_character_controller", health.CurrentHealth == 100
                && events.Count == 0 && selfOrb != null, new { health.CurrentHealth });
            RemoveFixtures();
            yield return null;
        }
        var remotePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/RemoteMurasaki.prefab")
            .GetComponent<JujutsuDuel.Prototype.RemoteMurasaki>();
        var selfBlast = UnityEngine.Object.Instantiate(remotePrefab, player.transform.position, Quaternion.identity);
        Track(selfBlast.gameObject);
        selfBlast.Initialize(player.transform);
        yield return new WaitForSeconds(0.5f);
        Check("own_remote_blast_excludes_scene_player", health.CurrentHealth == 100 && events.Count == 0,
            new { health.CurrentHealth });
        RemoveFixtures();
        yield return null;

        var enemy = Track(new GameObject("Verification-only enemy caster"));
        enemy.transform.position = player.transform.position - Vector3.right * 6f;
        var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        wall.transform.position = player.transform.position + new Vector3(-3f, 1.4f, 0f);
        wall.transform.localScale = new Vector3(0.02f, 3f, 4f);
        Physics.SyncTransforms();
        var blocked = Fire("AkaOrb", enemy.transform, enemy.transform.position + Vector3.up * 1.4f, Vector3.right);
        yield return new WaitForSeconds(0.6f);
        Check("incoming_spell_still_stops_at_wall", blocked == null && health.CurrentHealth == 100
            && events.Count == 0, new { health.CurrentHealth });
        UnityEngine.Object.Destroy(wall);
        yield return null;

        var ao = Fire("AoOrb", enemy.transform, enemy.transform.position + Vector3.up * 1.4f, Vector3.right);
        float deadline = Time.time + 2f;
        while (health.CurrentHealth == 100 && Time.time < deadline) yield return null;
        Check("enemy_ao_hits_actual_player_for_40", health.CurrentHealth == 60 && events.Count == 1
            && events[0].Attack.Attacker == enemy.transform && events[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Ao
            && events[0].ActualDamage == 40 && ao != null && ao.IsPersistent,
            new { health.CurrentHealth, events = events.Count });
        Check("player_damage_updates_hud_and_visual_reaction", label.text == "60 / 100"
            && Mathf.Abs(fill.anchorMax.x - 0.6f) < 0.001f && reaction.HitCount == 1 && reaction.IsReacting,
            new { label = label.text, reaction.HitCount, reaction.IsReacting });
        Vector3 beforePull = player.transform.position;
        float originalDistance = Vector3.Distance(beforePull, new Vector3(ao.transform.position.x,
            beforePull.y, ao.transform.position.z));
        yield return new WaitForSeconds(0.7f);
        float pulledDistance = Vector3.Distance(player.transform.position, new Vector3(ao.transform.position.x,
            player.transform.position.y, ao.transform.position.z));
        Check("opponents_persistent_ao_pulls_player_controller", pulledDistance < originalDistance - 0.1f
            && Mathf.Abs(player.transform.position.y - beforePull.y) < 0.01f,
            new { originalDistance, pulledDistance, position = Position(player.transform.position) });
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Player-health-damaged.png"));
        yield return new WaitForSeconds(2.5f);
        Check("player_pull_expires_without_extra_damage_or_energy", ao == null && health.CurrentHealth == 60
            && events.Count == 1 && energy.CurrentEnergy == 100 && !reaction.IsReacting,
            new { health.CurrentHealth, energy.CurrentEnergy });

        binding.enabled = false;
        Vector3 beforePush = player.transform.position;
        enemy.transform.position = beforePush - Vector3.forward * 6f;
        Fire("AkaOrb", enemy.transform, enemy.transform.position + Vector3.up * 1.4f, Vector3.forward);
        yield return new WaitForSeconds(0.9f);
        Check("enemy_aka_hits_actual_player_for_40", health.CurrentHealth == 20 && events.Count == 2
            && events[1].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Aka
            && events[1].Attack.Attacker == enemy.transform && events[1].ActualDamage == 40,
            new { health.CurrentHealth, events = events.Count });
        Check("aka_pushes_player_controller_3m", Mathf.Abs(player.transform.position.z - beforePush.z - 3f) < 0.05f
            && Mathf.Abs(player.transform.position.y - beforePush.y) < 0.01f && !motion.IsKnockedBack,
            Position(player.transform.position));
        Check("disabled_hud_does_not_disable_damage", label.text == "60 / 100" && health.CurrentHealth == 20,
            new { label = label.text, health.CurrentHealth });
        binding.enabled = true;
        Check("reenabled_hud_refreshes_latest_hp", label.text == "20 / 100"
            && Mathf.Abs(fill.anchorMax.x - 0.2f) < 0.001f && status.text == "PLAYER", label.text);
        var duplicate = health.ApplyDamage(events[1].Attack);
        Check("real_player_attack_id_cannot_apply_twice", !duplicate.Applied && events.Count == 2
            && health.CurrentHealth == 20 && reaction.HitCount == 2, new { health.CurrentHealth });

        enemy.transform.position = player.transform.position - Vector3.forward * 6f;
        Fire("MurasakiOrb", enemy.transform, enemy.transform.position + Vector3.up * 1.4f, Vector3.forward);
        yield return new WaitForSeconds(0.8f);
        Check("murasaki_overkill_reports_only_remaining_player_hp", health.IsDefeated && events.Count == 3
            && events[2].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Murasaki
            && events[2].Attack.RequestedDamage == 80 && events[2].ActualDamage == 20,
            new { health.CurrentHealth, actualDamage = events[2].ActualDamage });
        Check("real_incoming_spells_display_player_defeat",
            GameObject.Find("Prototype HUD").GetComponent<JujutsuDuel.Prototype.DuelResult>().Outcome
                == JujutsuDuel.Prototype.DuelOutcome.Defeat
            && GameObject.Find("Prototype HUD/Duel Result/Outcome").GetComponent<TMPro.TMP_Text>().text == "DEFEAT",
            "The stored scene result follows real projectile damage.");
        Check("defeat_stops_surviving_opponent_without_removing_hp", dummyHealth.CurrentHealth == 100
            && dummyHealth.IsDamageStopped && !dummyHealth.IsDefeated
            && dummyHealth.GetComponent<JujutsuDuel.Prototype.CombatantDefeat>().IsStopped
            && !dummyHealth.GetComponent<JujutsuDuel.Prototype.CombatMotion>().enabled,
            "The winning actor also stops after the result.");
        var properties = new MaterialPropertyBlock();
        body.GetPropertyBlock(properties);
        Check("player_defeat_updates_only_its_hud_and_visual", label.text == "0 / 100" && status.text == "DEFEATED"
            && fill.anchorMax.x == 0f && reaction.HitCount == 3 && !reaction.IsReacting
            && properties.GetColor("_BaseColor") == new Color(0.22f, 0.25f, 0.30f), status.text);
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Player-health-defeated.png"));
        Fire("AkaOrb", enemy.transform, enemy.transform.position + Vector3.up * 1.4f, Vector3.forward);
        yield return new WaitForSeconds(0.8f);
        Check("defeated_player_rejects_later_damage_and_motion", health.CurrentHealth == 0 && events.Count == 3
            && reaction.HitCount == 3 && !motion.IsKnockedBack, new { health.CurrentHealth, events = events.Count });
        binding.enabled = false;
        binding.enabled = true;
        Check("hud_reenable_preserves_defeated_state", status.text == "DEFEATED" && label.text == "0 / 100", status.text);
        Check("player_damage_does_not_change_dummy_or_shared_material", dummyHealth.CurrentHealth == 100
            && body.sharedMaterial == material && material.GetColor("_BaseColor") == materialColor,
            new { dummyHealth.CurrentHealth });
        Check("frames_advance", Time.frameCount > startFrame + 60, new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        health.Damaged -= Record;
        binding.enabled = true;
        reader.enabled = originalReaderEnabled;
        RemoveFixtures();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, method = "Real prefab attacks against the scene player's CharacterController, Health, motion, visual and uGUI", checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath };
