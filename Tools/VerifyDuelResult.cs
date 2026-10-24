// Fresh Play mode. Actual scene double KO plus isolated verdict ordering/configuration checks.
if (!Application.isPlaying)
{
    throw new InvalidOperationException("Enter Play mode first.");
}
var hud = GameObject.Find("Prototype HUD");
var result = hud.GetComponent<JujutsuDuel.Prototype.DuelResult>();
var player = GameObject.Find("Player");
var opponent = GameObject.Find("TargetDummy");
var playerHealth = player.GetComponent<JujutsuDuel.Prototype.Health>();
var opponentHealth = opponent.GetComponent<JujutsuDuel.Prototype.Health>();
var panel = hud.transform.Find("Duel Result").gameObject;
var title = panel.transform.Find("Outcome").GetComponent<TMPro.TMP_Text>();
var detail = panel.transform.Find("Detail").GetComponent<TMPro.TMP_Text>();
var checks = new System.Collections.Generic.List<object>();
var objects = new System.Collections.Generic.List<GameObject>();
string reportPath = System.IO.Path.GetFullPath("Logs/DuelResult-playtest.json");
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
void Reference(Component component, string field, UnityEngine.Object value)
{
    var settings = new SerializedObject(component);
    settings.FindProperty(field).objectReferenceValue = value;
    settings.ApplyModifiedPropertiesWithoutUndo();
}
JujutsuDuel.Prototype.Health fixturePlayer = null;
JujutsuDuel.Prototype.Health fixtureOpponent = null;
JujutsuDuel.Prototype.DuelResult fixtureResult = null;
GameObject fixturePanel = null;
TMPro.TMP_Text fixtureTitle = null;
TMPro.TMP_Text fixtureDetail = null;
void Fixture(string name)
{
    var root = Track(new GameObject("Verification-only result " + name));
    var first = new GameObject("Player HP");
    first.transform.SetParent(root.transform, false);
    fixturePlayer = first.AddComponent<JujutsuDuel.Prototype.Health>();
    var second = new GameObject("Opponent HP");
    second.transform.SetParent(root.transform, false);
    fixtureOpponent = second.AddComponent<JujutsuDuel.Prototype.Health>();
    fixturePanel = Track(UnityEngine.Object.Instantiate(panel, hud.transform, false));
    fixturePanel.name = "Verification-only banner " + name;
    fixturePanel.GetComponent<RectTransform>().anchoredPosition = new Vector2(10000f, 10000f);
    fixturePanel.SetActive(false);
    fixtureTitle = fixturePanel.transform.Find("Outcome").GetComponent<TMPro.TMP_Text>();
    fixtureDetail = fixturePanel.transform.Find("Detail").GetComponent<TMPro.TMP_Text>();
    fixtureResult = root.AddComponent<JujutsuDuel.Prototype.DuelResult>();
    Reference(fixtureResult, "playerHealth", fixturePlayer);
    Reference(fixtureResult, "opponentHealth", fixtureOpponent);
    Reference(fixtureResult, "resultPanel", fixturePanel);
    Reference(fixtureResult, "outcomeLabel", fixtureTitle);
    Reference(fixtureResult, "detailLabel", fixtureDetail);
}
System.Collections.IEnumerator Verify()
{
    bool completed = false;
    int startFrame = Time.frameCount;
    try
    {
        Check("fresh_scene_has_no_verdict_or_banner", result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting
            && !panel.activeSelf && playerHealth.CurrentHealth == 100 && opponentHealth.CurrentHealth == 100,
            result.Outcome.ToString());
        bool capturesInput = false;
        foreach (var graphic in panel.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
        {
            capturesInput |= graphic.raycastTarget;
        }
        Check("result_ui_has_size_and_cannot_capture_input", !capturesInput
            && panel.GetComponent<RectTransform>().rect.width > 0f
            && panel.GetComponent<RectTransform>().rect.height > 0f && title.font != null && detail.font != null,
            "Existing Canvas/font reused; banner intentionally hidden during combat.");
        playerHealth.ApplyDamage(999);
        opponentHealth.ApplyDamage(999);
        Check("verdict_waits_until_late_update", result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting
            && !panel.activeSelf, "Both real scene Health changes happen in the same frame.");
        // The initial CLI callback can occur after LateUpdate; wait for the first verdict pass.
        float deadline = Time.time + 1f;
        while (result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && Time.time < deadline)
        {
            yield return null;
        }
        Check("actual_scene_double_ko_displays_draw", result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Draw
            && panel.activeSelf && title.text == "DRAW" && detail.text == "DOUBLE KO",
            new { outcome = result.Outcome.ToString(), title = title.text, detail = detail.text });
        Check("both_actor_ko_rules_and_health_huds_still_work", !player.GetComponent<JujutsuDuel.Prototype.PlayerMotor>().enabled
            && !opponent.GetComponent<JujutsuDuel.Prototype.CombatMotion>().enabled
            && GameObject.Find("Prototype HUD/Player Health/Status").GetComponent<TMPro.TMP_Text>().text == "DEFEATED"
            && GameObject.Find("Prototype HUD/Dummy Health/Status").GetComponent<TMPro.TMP_Text>().text == "DEFEATED",
            "Result presentation does not replace individual KO handling.");
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Logs/Duel-result-draw.png"));

        Fixture("victory");
        fixtureOpponent.ApplyDamage(100);
        yield return null;
        Check("opponent_only_ko_is_victory", fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory
            && fixtureTitle.text == "VICTORY" && fixtureDetail.text == "PLAYER WINS" && fixturePanel.activeSelf,
            fixtureResult.Outcome.ToString());
        bool laterDamageApplied = fixturePlayer.ApplyDamage(100);
        yield return null;
        Check("latched_victory_freezes_remaining_hp_and_cannot_flip", !laterDamageApplied
            && fixturePlayer.CurrentHealth == 100 && fixturePlayer.IsDamageStopped
            && fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory && fixtureTitle.text == "VICTORY",
            fixtureResult.Outcome.ToString());
        fixtureResult.enabled = false;
        Check("disabled_result_hides_its_banner", !fixturePanel.activeSelf, "Observer disabled.");
        fixtureResult.enabled = true;
        Check("reenabling_result_preserves_latched_verdict", fixturePanel.activeSelf
            && fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Victory && fixtureTitle.text == "VICTORY",
            "Enable/disable does not start a new duel.");

        Fixture("defeat");
        fixturePlayer.ApplyDamage(100);
        yield return null;
        Check("player_only_ko_is_defeat", fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Defeat
            && fixtureTitle.text == "DEFEAT" && fixtureDetail.text == "DUMMY WINS", fixtureResult.Outcome.ToString());

        Fixture("reverse-order double KO");
        fixtureOpponent.ApplyDamage(100);
        fixturePlayer.ApplyDamage(100);
        yield return null;
        Check("same_frame_ko_order_does_not_change_draw", fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Draw
            && fixtureTitle.text == "DRAW" && fixtureDetail.text == "DOUBLE KO", fixtureResult.Outcome.ToString());

        Fixture("healthy");
        fixturePlayer.ApplyDamage(10);
        fixtureOpponent.ApplyDamage(10);
        yield return null;
        Check("nonlethal_damage_does_not_finish_duel", fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting
            && !fixturePanel.activeSelf, "Both targets retain 90 HP.");

        Fixture("missing configuration");
        Reference(fixtureResult, "playerHealth", null);
        fixtureOpponent.ApplyDamage(100);
        yield return null;
        Check("missing_actor_does_not_guess_a_verdict", fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting
            && !fixturePanel.activeSelf, fixtureResult.Outcome.ToString());
        Reference(fixtureResult, "playerHealth", fixtureOpponent);
        yield return null;
        Check("same_health_on_both_sides_does_not_guess_draw", fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting
            && !fixturePanel.activeSelf, fixtureResult.Outcome.ToString());

        Fixture("inactive actor");
        fixturePlayer.ApplyDamage(100);
        fixturePlayer.gameObject.SetActive(false);
        yield return null;
        Check("inactive_actor_defers_result_instead_of_disappearance_win",
            fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Fighting && !fixturePanel.activeSelf,
            fixtureResult.Outcome.ToString());
        fixturePlayer.gameObject.SetActive(true);
        yield return null;
        Check("reactivated_valid_actor_can_resolve_result", fixtureResult.Outcome == JujutsuDuel.Prototype.DuelOutcome.Defeat,
            fixtureResult.Outcome.ToString());
        Check("scene_verdict_remains_draw_during_isolated_fixtures", result.Outcome == JujutsuDuel.Prototype.DuelOutcome.Draw
            && title.text == "DRAW" && panel.activeSelf, result.Outcome.ToString());
        Check("frames_advance", Time.frameCount > startFrame + 5, new { frames = Time.frameCount - startFrame });
        completed = true;
    }
    finally
    {
        foreach (var item in objects)
        {
            if (item != null)
            {
                item.SetActive(false);
                UnityEngine.Object.Destroy(item);
            }
        }
        System.IO.File.WriteAllText(reportPath, Newtonsoft.Json.JsonConvert.SerializeObject(new
        { completed, method = "Actual scene same-frame double KO plus real cloned banner and isolated Health pairs", checks },
            Newtonsoft.Json.Formatting.Indented));
    }
}
player.GetComponent<JujutsuDuel.Prototype.PlayerInputReader>().StartCoroutine(Verify());
return new { started = true, reportPath };
