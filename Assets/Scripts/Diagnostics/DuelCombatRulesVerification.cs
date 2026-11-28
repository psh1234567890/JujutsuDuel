#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Reflection;
using JujutsuDuel.Prototype;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Diagnostics
{
    internal sealed class DuelCombatRulesVerification : MonoBehaviour
    {
        private int checks;
        private int failures;
        private float deadline;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "--combat-rules-smoke") < 0)
                return;
            Application.runInBackground = true;
            var root = new GameObject(nameof(DuelCombatRulesVerification));
            DontDestroyOnLoad(root);
            var smoke = root.AddComponent<DuelCombatRulesVerification>();
            smoke.deadline = Time.realtimeSinceStartup + 100f;
            smoke.StartCoroutine(smoke.Run());
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup <= deadline) return;
            Check("verification deadline", false);
            Finish();
        }

        private IEnumerator Run()
        {
            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.GojoScene);
            yield return null;
            yield return null;
            var nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            Check("Gojo and Sukuna duel health", nav.player.CurrentHealth == 1000 && nav.opponent.CurrentHealth == 2000);
            Check("Gojo and Sukuna duel energy", Energy(nav.player).CurrentEnergy == 1000 && Energy(nav.opponent).CurrentEnergy == 4000);
            Place(nav.player, Vector3.zero);
            Place(nav.opponent, Vector3.forward * 5f);
            var hands = nav.player.GetComponentInChildren<GojoSpellHands>();
            Vector3 aim = nav.opponent.GetComponent<CharacterController>().bounds.center;
            Check("Ao starts its chant and rejects early fire", hands.ao.TryToggle(aim, true)
                && !hands.ao.TryToggle(aim, true)
                && Energy(nav.player).CurrentEnergy == 995);
            Check("Aka accepts a buffered press during Ao without spending early", hands.aka.TryToggle(aim, true)
                && hands.aka.State == SpellState.Empty && Energy(nav.player).CurrentEnergy == 995);
            var techniqueVoice = nav.player.transform.Find("Gojo spell chant")?.GetComponent<AudioSource>();
            Check("Ao voice uses the unmodified clip", techniqueVoice != null
                && techniqueVoice.clip == GojoSpellChant.ClipFor(AttackKind.Ao) && techniqueVoice.pitch == 1f);
            nav.player.ApplyDamage(20);
            Check("a light hit preserves the current chant", hands.ao.State == SpellState.Holding && !hands.ao.ReadyToRelease);
            yield return new WaitUntil(() => hands.aka.State == SpellState.Holding);
            Check("Buffered Aka starts after Ao and cannot fire or fuse early", hands.ao.ReadyToRelease
                && !hands.aka.TryToggle(aim, true) && !hands.murasaki.TryToggle(aim, true));
            nav.player.ApplyDamage(55);
            Check("a heavy hit stops Aka and clears its orb", hands.aka.State == SpellState.Empty
                && hands.ao.ReadyToRelease && techniqueVoice != null && !techniqueVoice.isPlaying);
            nav.player.Heal(75);
            Check("Aka can start a fresh chant after interruption", hands.aka.TryToggle(aim, true)
                && !hands.aka.ReadyToRelease);
            yield return new WaitUntil(() => hands.aka.ReadyToRelease);
            Check("completed ingredients can fuse", hands.murasaki.TryToggle(aim, true));
            Check("fused Murasaki starts a separate chant and cannot launch early",
                techniqueVoice != null && techniqueVoice.clip == GojoSpellChant.ClipFor(AttackKind.Murasaki)
                && !hands.murasaki.TryToggle(aim, true));
            float releaseAt = Time.time + GojoSpellChant.ClipFor(AttackKind.Murasaki).length + .06f;
            yield return new WaitUntil(() => Time.time >= releaseAt && !techniqueVoice.isPlaying);
            var purple = hands.murasaki.ActiveOrb;
            Check("launch fused Murasaki", hands.murasaki.TryToggle(aim, true));
            float hitDeadline = Time.time + 0.85f;
            yield return new WaitUntil(() => nav.opponent.CurrentHealth < 2000 || Time.time > hitDeadline);
            Check("Murasaki pierces Sukuna for 200", nav.opponent.CurrentHealth == 1800 && purple != null && purple.IsAvailable);
            yield return new WaitForSeconds(0.12f);
            Check("Murasaki damages Sukuna once", nav.opponent.CurrentHealth == 1800);
            var motor = nav.player.GetComponent<PlayerMotor>();
            Vector3 before = nav.player.transform.position;
            Check("Ao dash starts without an orb", motor.TryAerialDash(Vector3.right));
            for (int step = 0; step < 10; step++)
                motor.TickAerial(Vector3.zero, before + Vector3.forward * 20f, 0.02f, false, false, null);
            Check("Ao dash travels fourteen metres and costs five", Mathf.Abs(nav.player.transform.position.x - before.x - 14f) < 0.2f
                && Energy(nav.player).CurrentEnergy == 970 && !motor.TryAerialDash(Vector3.right));
            var localVoid = nav.GetComponent<DuelDomain>();
            Check("Unlimited Void radius is thirty metres", Mathf.Approximately(localVoid.Radius, 30f));
            var motion = nav.player.GetComponentInChildren<GojoTwoHitMotion>();
            Check("Gojo starts the imported domain cast", localVoid.TryExpand());
            yield return new WaitForSeconds(0.85f);
            Check("the runtime Gojo plays the domain hand sign", motion.ShowingDomainCast);
            var voice = localVoid.transform.Find("Unlimited Void chant")?.GetComponent<AudioSource>();
            Check("Gojo plays the full-speed chant without opening the barrier", voice != null && voice.isPlaying
                && Mathf.Abs(voice.clip.length - 3.6644f) < .01f && localVoid.BarrierGrowth(localVoid.CastProgress) == 0f);
            nav.player.GetComponent<CombatMotion>().TryKnockback(Vector3.right, 0.3f, 0.15f);
            yield return new WaitForSeconds(0.2f);
            Check("knockback cancels the domain hand sign before charging energy", !localVoid.IsCasting
                && !localVoid.IsActive && !motion.ShowingDomainCast && Energy(nav.player).CurrentEnergy == 970);
            Check("the interrupted chant stops", voice != null && !voice.isPlaying);
            Place(nav.player, Vector3.up * 3f);
            yield return new WaitForSeconds(.25f);
            Check("Gojo blends into the airborne stance", motion.AerialPoseWeight > .9f);
            yield return CheckDuelCombo(nav);

            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.SukunaScene);
            yield return null;
            yield return null;
            nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            Health sukuna = nav.player, gojo = nav.opponent;
            var shrine = nav.GetComponent<DuelDomain>();
            var voidDomain = new GameObject("Opposing Void").AddComponent<DuelDomain>();
            typeof(DuelDomain).GetField("lineMaterial", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(voidDomain, shrine.LineMaterial);
            voidDomain.ConfigureForNetwork(gojo, true, () => !sukuna.IsDefeated, () => new[] { sukuna }, true);
            Place(gojo, Vector3.zero);
            Place(sukuna, Vector3.right * 5f);
            float castStarted = Time.time;
            Check("Gojo starts chanting without charging energy", voidDomain.TryExpand()
                && Energy(gojo).CurrentEnergy == 1000 && Energy(sukuna).CurrentEnergy == 4000);
            float countercastAt = castStarted + voidDomain.CastSeconds - shrine.CastSeconds + .06f;
            yield return new WaitUntil(() => Time.time >= countercastAt);
            Check("Sukuna can start a countercast", shrine.TryExpand());
            yield return new WaitUntil(() => Time.time >= castStarted + DuelDomain.GojoChantSeconds - .2f);
            Check("the barrier stays closed until the chant ends", voidDomain.IsCasting && !voidDomain.IsActive
                && voidDomain.BarrierGrowth(voidDomain.CastProgress) == 0f);
            yield return new WaitUntil(() => Time.time >= castStarted + DuelDomain.GojoChantSeconds + .6f);
            float growth = voidDomain.BarrierGrowth(voidDomain.CastProgress);
            Check("the barrier expands for 1.2 seconds before sure hits begin", voidDomain.IsCasting && !voidDomain.IsActive
                && growth > .4f && growth < .7f && !sukuna.DomainEffectLocked && Energy(gojo).CurrentEnergy == 1000);
            yield return new WaitUntil(() => Time.time >= countercastAt + shrine.CastSeconds + .08f);
            Check("overlap cancels both sure hits on completion", shrine.IsActive && voidDomain.IsActive
                && gojo.CurrentHealth == 1000 && !sukuna.ActionsLocked
                && Energy(gojo).CurrentEnergy == 950 && Energy(sukuna).CurrentEnergy == 3800);
            Place(gojo, Vector3.right * (voidDomain.Radius + 5f));
            yield return new WaitForSeconds(0.27f);
            Check("Shrine hits outside the overlap", gojo.CurrentHealth <= 984 && gojo.CurrentHealth >= 976);
            var gojoRecovery = gojo.GetComponent<DuelTechniqueRecovery>();
            gojoRecovery.SetHealing(true);
            int healEnergy = Energy(gojo).CurrentEnergy;
            int beforeHealing = gojo.CurrentHealth;
            yield return new WaitForSeconds(0.42f);
            Check("healing spends energy and reduces net Shrine damage", Energy(gojo).CurrentEnergy == healEnergy - 1
                && beforeHealing - gojo.CurrentHealth >= 0 && beforeHealing - gojo.CurrentHealth <= 22);
            gojoRecovery.SetHealing(false);
            Place(gojo, Vector3.zero);
            sukuna.ApplyDamage(1);
            sukuna.ApplyDamage(AttackContext.Create(gojo.transform, AttackKind.BasicPunch, 199, Vector3.forward));
            Check("Shrine survives below the damage threshold", shrine.IsActive);
            sukuna.ApplyDamage(AttackContext.Create(gojo.transform, AttackKind.BasicPunch, 1, Vector3.forward));
            Check("Shrine collapses and the remaining Void locks Sukuna", !shrine.IsActive && voidDomain.IsActive
                && shrine.BurnoutSeconds > 0 && sukuna.ActionsLocked);
            Place(sukuna, Vector3.right * (voidDomain.Radius + 4f));
            yield return null;
            yield return null;
            var sukunaRecovery = sukuna.GetComponent<DuelTechniqueRecovery>();
            Check("B repairs technique burnout at five seconds of healing cost", sukunaRecovery.TryRepair()
                && !sukunaRecovery.IsBurnedOut && Energy(sukuna).CurrentEnergy == 3740);
            Check("repaired Sukuna can cast again", shrine.TryExpand());
            yield return new WaitForSeconds(shrine.CastSeconds + .1f);
            Time.timeScale = 4f;
            float collapseBy = Time.time + 12.2f;
            yield return new WaitUntil(() => !voidDomain.IsActive || Time.time > collapseBy);
            Time.timeScale = 1f;
            Check("Shrine destroys the exposed barrier", shrine.IsActive && !voidDomain.IsActive
                && gojoRecovery.IsBurnedOut && !sukuna.ActionsLocked);

            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.SukunaScene);
            yield return null;
            yield return null;
            nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            sukuna = nav.player;
            gojo = nav.opponent;
            var sukunaCombo = sukuna.GetComponent<GojoTwoHitCombo>();
            Check("Sukuna starts his six-hit duel chain", sukunaCombo.SixHitEnabled && sukunaCombo.RequestPunch());
            yield return CheckComboStages(sukunaCombo, new[] { "SukunaV22_MixamoJab", "SukunaV22_MixamoRightPunch",
                "SukunaV22_MixamoLeftKick", "SukunaV22_MixamoRightKick", "SukunaV22_MixamoLeftPunch", "SukunaV22_MixamoCross" });
            Place(sukuna, Vector3.zero);
            Place(gojo, new Vector3(0f, 4f, 4f));
            var dismantle = sukuna.GetComponent<DismantleAttack>();
            Check("Dismantle reaches forty metres and costs fifteen",
                Mathf.Approximately(dismantle.AimRange, 40f) && dismantle.TryFire(Vector3.back * 40f, true)
                && Energy(sukuna).CurrentEnergy == 3985);
            Check("Dismantle waits 0.9 seconds before reuse", dismantle.CooldownRemaining > .81f
                && dismantle.CooldownRemaining <= .91f && !dismantle.TryFire(Vector3.back * 40f, true));
            yield return new WaitForSeconds(.2f);
            sukuna.transform.rotation = Quaternion.identity;
            // Both controllers have a 0.45 m radius: leave a 0.40 m gap between their bodies.
            Place(gojo, Vector3.forward * 1.30f);
            int cleaveDamage = 0;
            void TrackCleave(DamageResult result)
            {
                if (result.Attack.Kind == AttackKind.Cleave) cleaveDamage += result.ActualDamage;
            }
            gojo.Damaged += TrackCleave;
            Check("Cleave keeps its existing 25 energy cost",
                sukuna.GetComponent<CleaveAttack>().TryCleave() && Energy(sukuna).CurrentEnergy == 3960);
            yield return new WaitForSeconds(.6f);
            gojo.Damaged -= TrackCleave;
            Check("Cleave deals eighty damage at contact range", cleaveDamage == 80);
            Place(gojo, new Vector3(0f, 4f, 4f));
            var summon = sukuna.GetComponent<MahoragaSummon>();
            Check("summon Mahoraga against an airborne Gojo for the existing 200 energy",
                summon.TrySummon(gojo) && Energy(sukuna).CurrentEnergy == 3760);
            Vector3 spawn = summon.Active != null ? summon.Active.transform.position : default;
            yield return new WaitForSeconds(.45f);
            Check("Mahoraga stays in place during its entrance", summon.Active != null
                && Vector3.Distance(summon.Active.transform.position, spawn) < .15f);
            float jumpDeadline = Time.time + 3f;
            yield return new WaitUntil(() => summon.Active == null || summon.Active.transform.position.y > 3f
                || Time.time > jumpDeadline);
            Check("Mahoraga jumps toward an airborne target", summon.Active != null && summon.Active.transform.position.y > 3f);
            Place(gojo, Vector3.forward * 4f);
            yield return new WaitForSeconds(1.5f);
            Check("Mahoraga returns to the ground after the jump", summon.Active != null && summon.Active.transform.position.y < 0.25f);
            Place(sukuna, Vector3.back * 30f);
            if (summon.Active != null) yield return CheckSpellInterceptions(summon.Active, gojo);
            yield return CheckShrinePlacementAndPursuit();
            yield return CheckSummonAtBarrier();
            yield return CheckGojoCountersSummon();
            yield return CheckAoAndAkaFlights();
            Finish();
        }

        private IEnumerator CheckShrinePlacementAndPursuit()
        {
            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.GojoScene);
            var nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            yield return new WaitUntil(() => !LocalDuelNavigation.BlocksInput(nav.player));
            Health gojo = nav.player, sukuna = nav.opponent;
            var shrine = sukuna.GetComponent<DuelDomain>();
            Place(sukuna, new Vector3(0f, 2.5f, 0f));
            Place(gojo, new Vector3(.9f, 2.5f, 0f));
            sukuna.transform.rotation = Quaternion.identity;
            Check("low airborne Shrine starts next to Gojo", shrine.TryExpand());
            yield return new WaitForSeconds(shrine.CastSeconds + .12f);
            Check("Shrine offsets its physical model away from nearby Gojo", shrine.IsActive
                && shrine.ShrineYaw >= 0f && Mathf.Abs(shrine.ShrinePosition.x - sukuna.transform.position.x) > 2f);
            Vector3 towardSukuna = Vector3.ProjectOnPlane(sukuna.transform.position - shrine.ShrinePosition,
                Vector3.up).normalized;
            Vector3 entrance = Quaternion.Euler(0f, shrine.ShrineYaw, 0f) * Vector3.back;
            Check("Offset Shrine entrance faces Sukuna", Vector3.Dot(entrance, towardSukuna) > .99f);
            var gojoMotor = gojo.GetComponent<PlayerMotor>();
            Vector3 from = gojo.transform.position;
            gojoMotor.TickAerial(Vector3.forward, from + Vector3.forward, .08f, false, false, null);
            Check("Gojo can move after Shrine appears", (gojo.transform.position - from).z > .5f);

            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.GojoScene);
            nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            yield return new WaitUntil(() => !LocalDuelNavigation.BlocksInput(nav.player));
            gojo = nav.player;
            sukuna = nav.opponent;
            shrine = sukuna.GetComponent<DuelDomain>();
            Place(sukuna, new Vector3(0f, 2.5f, 0f));
            Place(gojo, Vector3.forward * (shrine.Radius + 15f));
            sukuna.transform.rotation = Quaternion.identity;
            Check("unoccupied low Shrine starts", shrine.TryExpand());
            yield return new WaitForSeconds(shrine.CastSeconds + .12f);
            Vector3 start = sukuna.transform.position;
            Check("Sukuna stands on the unoccupied Shrine roof", shrine.IsActive && start.y > 4f
                && !PlayerMotor.IsAboveSurface(start));
            Vector3 roofEntrance = Quaternion.Euler(0f, shrine.ShrineYaw, 0f) * Vector3.back;
            Check("Shrine directly below Sukuna follows his cast heading", Vector3.Dot(roofEntrance, Vector3.forward) > .99f);
            var ai = sukuna.GetComponent<PracticeOpponent>();
            var motor = sukuna.GetComponent<PlayerMotor>();
            ai.enabled = true;
            bool dashed = false;
            float until = Time.time + 2.75f;
            while (Time.time < until)
            {
                dashed |= motor.IsDashing || motor.DashedThisTick;
                yield return null;
            }
            Check("Sukuna leaves the roof and chases a fighter outside the Shrine",
                sukuna.transform.position.z - start.z > 16f && sukuna.transform.position.y < start.y);
            Check("Sukuna uses a dash while pursuing", dashed);

            shrine.StopDuelCast();
            ai.enabled = false;
            Place(sukuna, Vector3.zero);
            sukuna.transform.rotation = Quaternion.Euler(0f, 65f, 0f);
            Check("Ground Shrine starts while Sukuna faces away from world forward", shrine.TryExpand());
            yield return new WaitForSeconds(shrine.CastSeconds + .12f);
            Vector3 towardCaster = Vector3.ProjectOnPlane(sukuna.transform.position - shrine.ShrinePosition,
                Vector3.up).normalized;
            Vector3 groundEntrance = Quaternion.Euler(0f, shrine.ShrineYaw, 0f) * Vector3.back;
            Check("Ground Shrine entrance faces Sukuna", shrine.IsActive
                && Vector3.Dot(groundEntrance, towardCaster) > .99f
                && Vector3.Dot(towardCaster, sukuna.transform.forward) > .95f);
        }

        private IEnumerator CheckSummonAtBarrier()
        {
            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.GojoScene);
            var nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            yield return new WaitUntil(() => !LocalDuelNavigation.BlocksInput(nav.player));
            Health gojo = nav.player, sukuna = nav.opponent;
            var barrier = nav.GetComponent<DuelDomain>();
            Place(gojo, Vector3.zero);
            Place(sukuna, Vector3.forward * (barrier.Radius + .4f));
            sukuna.transform.rotation = Quaternion.identity;
            Check("Void starts with Sukuna just outside its boundary", barrier.TryExpand());
            yield return new WaitForSeconds(Mathf.Max(0f, barrier.CastSeconds - .4f));
            var summoner = sukuna.GetComponent<MahoragaSummon>();
            Check("Mahoraga can summon during expansion near the barrier", summoner.TrySummon(gojo));
            yield return new WaitForSeconds(.85f);
            if (summoner.Active == null) yield break;

            var body = summoner.Active.GetComponent<CharacterController>();
            Vector3 at = summoner.Active.transform.position;
            float radius = body.bounds.extents.x;
            Vector3 segment = Vector3.up * Mathf.Max(0f, body.bounds.extents.y - radius);
            Check("Mahoraga's capsule clears the closed barrier", barrier.IsActive && !barrier.Contains(body.bounds.center)
                && !barrier.CrossesBarrier(
                body.bounds.center - segment, body.bounds.center + segment, radius));
            yield return new WaitForSeconds(.6f);
            Check("Mahoraga waits at the blocked boundary instead of retrying",
                Vector3.Distance(at, summoner.Active.transform.position) < .06f);
            Place(summoner.Active.Health, new Vector3(0f, 0f, 5f));
            yield return new WaitForSeconds(.12f);
            Check("Mahoraga inside Void still loses its actions before adapting", summoner.Active.Health.ActionsLocked);
        }

        private IEnumerator CheckGojoCountersSummon()
        {
            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.SukunaScene);
            var nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            yield return new WaitUntil(() => !LocalDuelNavigation.BlocksInput(nav.player));
            Health sukuna = nav.player, gojo = nav.opponent;
            Place(sukuna, Vector3.zero);
            sukuna.transform.rotation = Quaternion.identity;
            var summoner = sukuna.GetComponent<MahoragaSummon>();
            Check("Sukuna can summon against AI Gojo", summoner.TrySummon(gojo));
            if (summoner.Active == null) yield break;

            Vector3 spawn = summoner.Active.transform.position;
            Place(gojo, spawn + Vector3.right * 2.1f);
            var opponent = gojo.GetComponent<PracticeOpponent>();
            opponent.enabled = true;
            float start = Time.time;
            float furthest = gojo.transform.position.x;
            bool preparedSpell = false;
            var spells = gojo.GetComponents<HeldSpell>();
            while (Time.time - start < 3f && (!preparedSpell || furthest - spawn.x <= 3.3f))
            {
                furthest = Mathf.Max(furthest, gojo.transform.position.x);
                foreach (HeldSpell spell in spells) preparedSpell |= spell.State == SpellState.Holding;
                yield return null;
            }
            Check("Gojo makes room against a nearby Mahoraga", furthest - spawn.x > 3.3f);
            Check("Gojo follows the retreat with a technique", preparedSpell);
        }

        private IEnumerator CheckAoAndAkaFlights()
        {
            yield return SceneManager.LoadSceneAsync(LocalDuelMenu.GojoScene);
            var nav = FindAnyObjectByType<LocalDuelNavigation>();
            DisableInputs(nav);
            yield return new WaitUntil(() => !LocalDuelNavigation.BlocksInput(nav.player));
            Health gojo = nav.player;
            Place(gojo, Vector3.zero);
            Place(nav.opponent, Vector3.back * 12f);
            var near = MakeFlightTarget(new Vector3(4f, 0f, 0f));
            var far = MakeFlightTarget(new Vector3(8f, 0f, 0f));
            var origin = Vector3.up * 1.4f;
            var prefabField = typeof(HeldSpell).GetField("orbPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
            SpellOrb bluePrefab = null, redPrefab = null;
            foreach (HeldSpell spell in gojo.GetComponents<HeldSpell>())
            {
                var prefab = (SpellOrb)prefabField.GetValue(spell);
                if (prefab.Kind == AttackKind.Ao) bluePrefab = prefab;
                if (prefab.Kind == AttackKind.Aka) redPrefab = prefab;
            }

            var red = Instantiate(redPrefab, origin, Quaternion.identity);
            red.Initialize(gojo.transform);
            red.Launch(Vector3.right, true, 16f);
            yield return new WaitForSeconds(.4f);
            Check("Aka pierces two fighters and hits each once", near.CurrentHealth == 420 && far.CurrentHealth == 420
                && red == null);

            var blue = Instantiate(bluePrefab, origin, Quaternion.identity);
            blue.Initialize(gojo.transform);
            var visual = blue.transform.Find("Visual");
            float heldScale = visual.localScale.x;
            blue.Launch(Vector3.right, true, 16f);
            yield return new WaitUntil(() => blue == null || blue.IsPersistent);
            Check("Ao pierces both fighters and starts a field at the selected endpoint", blue != null
                && Mathf.Abs(blue.transform.position.x - 16f) < .1f && near.CurrentHealth == 380 && far.CurrentHealth == 380);
            if (blue == null) yield break;
            yield return null;
            Check("Ao visuals grow only after release", visual.localScale.x > heldScale * 2.3f);
            Check("Ao field uses the expanded radius and pull rate", blue.ConfiguredPullRadius == 30f
                && blue.ConfiguredPullSpeed == 9f);

            Place(near, Vector3.right * 16f + Vector3.forward * 20f);
            Place(far, Vector3.right * 16f);
            int pulses = 0;
            long exposure = 0;
            bool sameExposure = true;
            far.Damaged += result =>
            {
                if (result.Attack.Kind != AttackKind.Ao || result.ActualDamage != 6) return;
                if (pulses == 0) exposure = result.Attack.ExposureId;
                else sameExposure &= exposure == result.Attack.ExposureId;
                pulses++;
            };
            yield return new WaitForSeconds(.67f);
            Check("Expanded Ao pulls a fighter beyond its old radius", near.transform.position.z < 16f);
            Check("Only the Ao core applies repeated contact damage", pulses >= 2 && sameExposure
                && far.CurrentHealth == 380 - 6 * pulses && near.CurrentHealth == 380);

            Place(near, Vector3.back * 16f);
            Place(far, Vector3.back * 18f);
            Place(gojo, new Vector3(0f, 0f, 6f));
            red = Instantiate(redPrefab, gojo.transform.position + origin, Quaternion.identity);
            red.Initialize(gojo.transform);
            bool fused = false;
            red.RemoteFusionCreated += _ => fused = true;
            red.Launch(Vector3.right, true, 50f);
            float until = Time.time + .85f;
            yield return new WaitUntil(() => fused || red == null || Time.time > until);
            Check("Ao bends an off-axis Aka into a remote fusion", fused && !blue.IsAvailable);
        }

        private static Health MakeFlightTarget(Vector3 position)
        {
            var target = new GameObject("Spell flight test target");
            target.transform.position = position;
            var body = target.AddComponent<CharacterController>();
            body.radius = .45f;
            body.height = 2f;
            body.center = Vector3.up;
            var health = target.AddComponent<Health>();
            health.SetDuelMaximum(500);
            Physics.SyncTransforms();
            return health;
        }

        private IEnumerator CheckSpellInterceptions(MahoragaCombat mahoraga, Health gojo)
        {
            var field = typeof(HeldSpell).GetField("orbPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
            SpellOrb bluePrefab = null, redPrefab = null;
            foreach (var spell in gojo.GetComponents<HeldSpell>())
            {
                var prefab = field?.GetValue(spell) as SpellOrb;
                if (prefab == null) continue;
                if (prefab.Kind == AttackKind.Ao) bluePrefab = prefab;
                if (prefab.Kind == AttackKind.Aka) redPrefab = prefab;
            }
            Check("interception uses the playable Ao and Aka prefabs", bluePrefab != null && redPrefab != null);
            if (bluePrefab == null || redPrefab == null) yield break;

            Place(gojo, Vector3.forward * 50f);
            var blueExposure = AttackContext.Create(gojo.transform, AttackKind.Ao, 1, Vector3.right);
            var redExposure = AttackContext.Create(gojo.transform, AttackKind.Aka, 1, Vector3.right);
            mahoraga.Health.ApplyDamage(blueExposure);
            mahoraga.Health.ApplyDamage(redExposure);
            for (int stage = 0; stage < MahoragaAdaptation.OrbMastery; stage++)
                mahoraga.Adaptation.Tick(MahoragaAdaptation.StageSeconds);
            Check("Mahoraga completes Ao and Aka adaptation", mahoraga.WheelTurns >= 6 &&
                mahoraga.FilterDamage(blueExposure) == 0 && mahoraga.FilterDamage(redExposure) == 0);

            Place(gojo, Vector3.zero);
            Place(mahoraga.Health, new Vector3(6f, 0f, 2f));
            var blue = Instantiate(bluePrefab, Vector3.up * 1.4f, Quaternion.identity);
            blue.Initialize(gojo.transform);
            blue.Launch(Vector3.right, true, 6f);
            yield return new WaitForSeconds(.45f);
            Check("Ao remains as an active field before the strike", blue != null && blue.IsPersistent);
            float blueHitBy = Time.time + 1.8f;
            yield return new WaitUntil(() => blue == null || Time.time > blueHitBy);
            Check("adapted Mahoraga destroys Ao before field expiry", blue == null);

            Place(gojo, Vector3.forward * 50f);
            yield return new WaitForSeconds(1.3f);
            Place(gojo, Vector3.zero);
            Place(mahoraga.Health, new Vector3(6f, 0f, 1.8f));
            var red = Instantiate(redPrefab, Vector3.up * 1.4f, Quaternion.identity);
            bool normalEnd = false;
            red.FlightResolved += _ => normalEnd = true;
            red.Initialize(gojo.transform);
            red.Launch(Vector3.right, true, 12f);
            float redHitBy = Time.time + .65f;
            yield return new WaitUntil(() => red == null || Time.time > redHitBy);
            Check("adapted Mahoraga parries a 12-metre Aka before normal flight ends", red == null && !normalEnd);
        }

        private IEnumerator CheckDuelCombo(LocalDuelNavigation nav)
        {
            Place(nav.player, Vector3.zero);
            Place(nav.opponent, Vector3.forward * 1.45f);
            nav.player.transform.rotation = Quaternion.identity;
            var combo = nav.player.GetComponent<GojoTwoHitCombo>();
            var punch = nav.player.GetComponent<PunchAttack>();
            var flash = nav.player.GetComponent<BlackFlashPunch>();
            var energy = Energy(nav.player);
            int enemyBefore = nav.opponent.CurrentHealth;
            int energyBefore = energy.CurrentEnergy;
            Check("Gojo starts the six-hit duel chain", combo.SixHitEnabled && combo.RequestPunch());
            Check("early right-click infusion charges once", flash.TryFocus() && !flash.TimingMatched
                && !flash.TryFocus() && energy.CurrentEnergy == energyBefore - 2);
            yield return CheckComboStages(combo, new[] { "GojoV10_MixamoJab", "GojoV10_MixamoRightPunch",
                "GojoV10_MixamoLeftKick", "GojoV10_MixamoRightKick", "GojoV10_MixamoUppercut", "GojoV10_MixamoCross" });
            Check("all six strikes land with one infused hit", enemyBefore - nav.opponent.CurrentHealth == 177);

            var recovery = nav.player.GetComponent<DuelTechniqueRecovery>();
            for (int repair = 0; repair < 3; repair++)
            {
                recovery.BeginBurnout();
                Check("Gojo brain repair " + (repair + 1), recovery.TryRepair());
            }
            Check("third repair disables the domain and reduces output", recovery.DomainLocked
                && recovery.OutputPercent == 50 && !nav.GetComponent<DuelDomain>().TryExpand());
            enemyBefore = nav.opponent.CurrentHealth;
            Check("new first strike after the chain", combo.RequestPunch() && combo.Stage == 0);
            yield return new WaitUntil(() => punch.AttackElapsed >= punch.WindupDuration - 0.045f);
            Check("timed infusion arms Black Flash", flash.TryFocus() && flash.TimingMatched);
            yield return new WaitUntil(() => !punch.IsAttacking);
            Check("Black Flash applies damage and restores 25 output points",
                enemyBefore - nav.opponent.CurrentHealth == 50 && recovery.OutputPercent == 75);
            Check("next infusion window is wider", combo.RequestPunch()
                && Mathf.Abs(flash.WindowSeconds - 0.091f) < 0.001f);
        }

        private IEnumerator CheckComboStages(GojoTwoHitCombo combo, string[] clipNames)
        {
            var punch = combo.Punch;
            int[] firstFrames = { 5, 3, 8, 8, 4, 11 };
            int[] removedEndFrames = { 5, 4, 25, 25, 6, 10 };
            for (int stage = 0; stage < clipNames.Length; stage++)
            {
                int expectedStage = stage;
                float startsBy = Time.time + 1.5f;
                yield return new WaitUntil(() => combo.Stage == expectedStage && punch.IsAttacking || Time.time > startsBy);
                var clip = combo.CurrentClip;
                bool valid = combo.Stage == stage && punch.IsAttacking && clip.name == clipNames[stage];
                Check("combo plays " + clipNames[stage], valid);
                if (!valid) yield break;

                float start = firstFrames[stage] / clip.frameRate;
                float end = clip.length - removedEndFrames[stage] / clip.frameRate;
                float contact = clip.length * combo.DuelContact(stage);
                float playback = stage == 2 || stage == 3 ? 1.8f : 1.5f;
                Check("trimmed full-body strike timing for " + clip.name, combo.ActivePlaybackSpeed == playback
                    && combo.ActiveRecoverySpeed == playback
                    && Mathf.Abs(punch.WindupDuration * playback + start - contact) < .001f
                    && Mathf.Abs(punch.RecoveryDuration * playback + contact - end) < .001f
                    && Mathf.Abs(combo.SourceTime - Mathf.Min(end, start + punch.AttackElapsed * playback)) < .001f);
                if (stage == clipNames.Length - 1) break;
                yield return new WaitUntil(() => !punch.IsAttacking
                    || punch.WindupDuration + punch.RecoveryDuration - punch.AttackElapsed <= 0.27f);
                Check("queues the next strike after " + clip.name, combo.RequestPunch());
            }
            yield return new WaitUntil(() => !punch.IsAttacking);
        }

        private static CursedEnergy Energy(Health health) => health.GetComponent<CursedEnergy>();

        private static void DisableInputs(LocalDuelNavigation nav)
        {
            foreach (var fighter in new[] { nav.player, nav.opponent })
            {
                if (fighter.TryGetComponent(out PlayerInputReader input)) input.enabled = false;
                if (fighter.TryGetComponent(out PracticeOpponent opponent)) opponent.enabled = false;
                if (fighter.TryGetComponent(out SimpleDomain simple)) simple.enabled = false;
            }
        }

        private static void Place(Health fighter, Vector3 position)
        {
            var controller = fighter.GetComponent<CharacterController>();
            controller.enabled = false;
            fighter.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private void Check(string label, bool pass)
        {
            checks++;
            if (!pass) failures++;
            Debug.Log($"[Combat Rules] {(pass ? "PASS" : "FAIL")} {label}");
        }

        private void Finish()
        {
            Debug.Log($"[Combat Rules] RESULT passed={checks - failures} total={checks}");
            enabled = false;
            StopAllCoroutines();
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
#endif
