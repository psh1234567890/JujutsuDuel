// Fresh Play mode: real Q/E requests, then isolated swept-contact and consumption edge cases.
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
var inputSettings = new SerializedObject(reader);
var ao = (JujutsuDuel.Prototype.HeldSpell)inputSettings.FindProperty("aoSpell").objectReferenceValue;
var aka = (JujutsuDuel.Prototype.HeldSpell)inputSettings.FindProperty("akaSpell").objectReferenceValue;
var energy = player.GetComponent<JujutsuDuel.Prototype.CursedEnergy>();
var dummy = GameObject.Find("TargetDummy");
var health = dummy.GetComponent<JujutsuDuel.Prototype.Health>();
var aoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/AoOrb.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var akaPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/AkaOrb.prefab")
    .GetComponent<JujutsuDuel.Prototype.SpellOrb>();
var previousKeyboard = UnityEngine.InputSystem.Keyboard.current;
var previousMouse = UnityEngine.InputSystem.Mouse.current;
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
var damageEvents = new System.Collections.Generic.List<JujutsuDuel.Prototype.DamageResult>();
string reportPath = System.IO.Path.GetFullPath("Logs/RemoteFusion-playtest.json");
if (reportPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
{
    throw new InvalidOperationException("Invalid report location.");
}
void Check(string name, bool passed, object evidence)
{
    checks.Add(new { name, passed, evidence });
}
int BlastCount()
{
    return UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.RemoteMurasaki>().Length;
}
GameObject Track(GameObject item)
{
    objects.Add(item);
    return item;
}
void ClearFixtures()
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
    foreach (var blast in UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.RemoteMurasaki>())
    {
        blast.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(blast.gameObject);
    }
}
GameObject Wall(Vector3 position)
{
    var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
    wall.name = "Verification-only fusion wall";
    wall.transform.position = position;
    wall.transform.localScale = new Vector3(4f, 3f, 0.02f);
    Physics.SyncTransforms();
    return wall;
}
JujutsuDuel.Prototype.SpellOrb Spawn(JujutsuDuel.Prototype.SpellOrb prefab, Transform owner, Vector3 position)
{
    var orb = UnityEngine.Object.Instantiate(prefab);
    Track(orb.gameObject);
    orb.transform.position = position;
    orb.Initialize(owner);
    return orb;
}
JujutsuDuel.Prototype.SpellOrb fixtureField = null;
Transform fixtureOwner = null;
System.Collections.IEnumerator Field()
{
    var owner = Track(new GameObject("Verification-only fusion owner"));
    owner.transform.position = new Vector3(40f, 0f, 36f);
    fixtureOwner = owner.transform;
    var wall = Wall(new Vector3(40f, 1.4f, 40f));
    fixtureField = Spawn(aoPrefab, fixtureOwner, new Vector3(40f, 1.4f, 39f));
    fixtureField.Launch(Vector3.forward);
    yield return new WaitForSeconds(0.15f);
    UnityEngine.Object.Destroy(wall);
    yield return null;
    if (fixtureField == null || !fixtureField.IsPersistent)
    {
        throw new InvalidOperationException("The real Ao field fixture failed to persist.");
    }
}
JujutsuDuel.Prototype.SpellOrb FastAka(Transform owner, Vector3 position)
{
    var orb = Spawn(akaPrefab, owner, position);
    var settings = new SerializedObject(orb);
    settings.FindProperty("speed").floatValue = 6000f;
    settings.ApplyModifiedPropertiesWithoutUndo();
    return orb;
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    bool readerEnabled = reader.enabled;
    int startFrame = Time.frameCount;
    var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
    var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
    keyboard.MakeCurrent();
    mouse.MakeCurrent();
    System.Action<JujutsuDuel.Prototype.DamageResult> record = result => damageEvents.Add(result);
    health.Damaged += record;
    void Keys(params UnityEngine.InputSystem.Key[] keys)
    {
        keyboard.MakeCurrent();
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
    }
    void Aim(Vector3 position)
    {
        mouse.MakeCurrent();
        position.y = 0f;
        Vector3 screen = Camera.main.WorldToScreenPoint(position);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
            new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(screen.x, screen.y) });
    }
    System.Collections.IEnumerator Tap(UnityEngine.InputSystem.Key key)
    {
        Keys(key);
        yield return null;
        Keys();
        yield return null;
    }
    try
    {
        Aim(dummy.transform.position);
        yield return new WaitForSeconds(0.1f);
        yield return Tap(UnityEngine.InputSystem.Key.Q);
        yield return Tap(UnityEngine.InputSystem.Key.Q);
        float deadline = Time.time + 2f;
        while (ao.State == JujutsuDuel.Prototype.SpellState.Flying && Time.time < deadline) yield return null;
        var field = ao.ActiveOrb;
        Check("q_q_produces_persistent_ao", field != null && field.IsPersistent
            && health.CurrentHealth == 60 && energy.CurrentEnergy == 75,
            new { health.CurrentHealth, energy.CurrentEnergy });
        Check("field_contact_zone_is_visible_and_colliderless", field.GetComponentInChildren<LineRenderer>().enabled
            && field.GetComponentsInChildren<Collider>().Length == 0,
            "Blue ring shows the provisional 0.6m contact zone.");
        Vector3 fieldPosition = field.transform.position;
        yield return new WaitForSeconds(0.1f);
        Aim(fieldPosition);
        yield return Tap(UnityEngine.InputSystem.Key.E);
        yield return Tap(UnityEngine.InputSystem.Key.E);
        deadline = Time.time + 2f;
        while (BlastCount() == 0 && Time.time < deadline) yield return null;
        var result = UnityEngine.Object.FindFirstObjectByType<JujutsuDuel.Prototype.RemoteMurasaki>();
        Check("q_q_then_e_e_creates_one_remote_warning", result != null && BlastCount() == 1
            && !result.IsDetonated && health.CurrentHealth == 60, new { blasts = BlastCount(), health.CurrentHealth });
        Check("fusion_consumes_both_hands_without_additional_cost", ao.ActiveOrb == null && aka.ActiveOrb == null
            && ao.State == JujutsuDuel.Prototype.SpellState.Empty && aka.State == JujutsuDuel.Prototype.SpellState.Empty
            && energy.CurrentEnergy == 50, new { ao = ao.State.ToString(), aka = aka.State.ToString(), energy.CurrentEnergy });
        Check("remote_attack_origin_is_ao_position", result != null
            && Vector3.Distance(result.transform.position, fieldPosition) < 0.001f, "World position preserved.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Remote-fusion-warning.png"));
        yield return new WaitForSeconds(0.5f);
        Check("fusion_applies_area_damage_without_separate_aka_hit", health.IsDefeated && damageEvents.Count == 2
            && damageEvents[0].Attack.Kind == JujutsuDuel.Prototype.AttackKind.Ao
            && damageEvents[1].Attack.Kind == JujutsuDuel.Prototype.AttackKind.RemoteMurasaki
            && damageEvents[1].ActualDamage == 60, new { health.CurrentHealth, events = damageEvents.Count });
        yield return new WaitForSeconds(0.3f);
        Check("result_expires_and_no_ingredients_remain", BlastCount() == 0
            && UnityEngine.Object.FindObjectsByType<JujutsuDuel.Prototype.SpellOrb>().Length == 0,
            new { blasts = BlastCount() });
        Keys();
        reader.enabled = false;

        yield return Field();
        var first = FastAka(fixtureOwner, fixtureField.transform.position + Vector3.right * 0.7f);
        var second = FastAka(fixtureOwner, first.transform.position);
        first.Launch(Vector3.right);
        Check("overlap_consumption_is_immediate", !fixtureField.IsAvailable && !first.IsAvailable
            && !fixtureField.IsPersistent && BlastCount() == 1, new { blasts = BlastCount() });
        second.Launch(Vector3.right);
        Check("same_frame_second_aka_cannot_reuse_consumed_ao", BlastCount() == 1 && second.IsAvailable,
            new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        var fast = FastAka(fixtureOwner, fixtureField.transform.position - Vector3.forward * 3f);
        fast.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.1f);
        Check("swept_contact_catches_high_speed_aka", BlastCount() == 1 && fixtureField == null && fast == null,
            new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        var other = Track(new GameObject("Verification-only other owner"));
        other.transform.position = fixtureOwner.position;
        fast = FastAka(other.transform, fixtureField.transform.position - Vector3.forward * 2f);
        fast.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.1f);
        Check("other_owner_field_cannot_fuse", fixtureField.IsPersistent && BlastCount() == 0,
            new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        var held = Spawn(akaPrefab, fixtureOwner, fixtureField.transform.position);
        yield return new WaitForSeconds(0.1f);
        Check("held_aka_touch_does_not_fuse", !held.IsLaunched && fixtureField.IsPersistent && BlastCount() == 0,
            new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        fast = FastAka(fixtureOwner, fixtureField.transform.position - Vector3.forward * 2f);
        Wall(fixtureField.transform.position - Vector3.forward * 0.35f);
        fast.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.1f);
        Check("wall_blocks_even_if_contact_volume_extends_through_it", fixtureField.IsPersistent
            && BlastCount() == 0 && fast == null, new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        fast = FastAka(fixtureOwner, fixtureField.transform.position - Vector3.forward * 2f);
        var fastSettings = new SerializedObject(fast);
        fastSettings.FindProperty("maximumDistance").floatValue = 0.5f;
        fastSettings.ApplyModifiedPropertiesWithoutUndo();
        fast.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.1f);
        Check("field_beyond_remaining_range_does_not_fuse", fixtureField.IsPersistent && BlastCount() == 0
            && fast == null, new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        fast = FastAka(fixtureOwner, fixtureField.transform.position + new Vector3(2f, 0f, -3f));
        fast.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.1f);
        Check("off_path_field_is_not_auto_targeted", fixtureField.IsPersistent && BlastCount() == 0,
            new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        typeof(JujutsuDuel.Prototype.SpellOrb).GetField("persistentUntil",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .SetValue(fixtureField, Time.time);
        fast = FastAka(fixtureOwner, fixtureField.transform.position + Vector3.right * 0.7f);
        fast.Launch(Vector3.right);
        Check("expiry_wins_even_before_ao_update", BlastCount() == 0 && fast.IsAvailable,
            new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        fixtureField.enabled = false;
        fast = FastAka(fixtureOwner, fixtureField.transform.position - Vector3.forward * 2f);
        fast.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.1f);
        Check("disabled_field_cannot_fuse", BlastCount() == 0, new { blasts = BlastCount() });
        ClearFixtures(); yield return null;

        yield return Field();
        fast = FastAka(fixtureOwner, fixtureField.transform.position - Vector3.forward * 2f);
        fastSettings = new SerializedObject(fast);
        fastSettings.FindProperty("remoteFusionPrefab").objectReferenceValue = null;
        fastSettings.ApplyModifiedPropertiesWithoutUndo();
        fast.Launch(Vector3.forward);
        yield return new WaitForSeconds(0.1f);
        Check("missing_result_prefab_does_not_consume_field", fixtureField.IsPersistent && BlastCount() == 0,
            new { blasts = BlastCount() });
        ClearFixtures(); yield return null;
        Check("frames_advance", Time.frameCount > startFrame + 30,
            new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        health.Damaged -= record;
        ClearFixtures();
        reader.enabled = readerEnabled;
        UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, method = "Q/Q/E/E through real Input System and isolated contact/race geometry probes", checks },
            Newtonsoft.Json.Formatting.Indented));
        Debug.Log("Remote fusion verification finished: " + reportPath);
    }
}
reader.StartCoroutine(Verify());
return new { started = true, reportPath };
