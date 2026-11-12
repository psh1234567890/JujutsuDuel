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
            smoke.deadline = Time.realtimeSinceStartup + 45f;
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
            Check("Gojo and Sukuna duel health", nav.player.CurrentHealth == 1000 && nav.opponent.CurrentHealth == 3000);
            Check("Gojo and Sukuna duel energy", Energy(nav.player).CurrentEnergy == 1000 && Energy(nav.opponent).CurrentEnergy == 4000);
            Place(nav.player, Vector3.zero);
            Place(nav.opponent, Vector3.forward * 5f);
            var hands = nav.player.GetComponentInChildren<GojoSpellHands>();
            Vector3 aim = nav.opponent.GetComponent<CharacterController>().bounds.center;
            Check("prepare Ao and Aka at duel costs", hands.ao.TryToggle(aim, true) && hands.aka.TryToggle(aim, true)
                && Energy(nav.player).CurrentEnergy == 985);
            Check("Aka preparation rejects early launch and fusion", !hands.aka.TryToggle(aim, true)
                && !hands.murasaki.TryToggle(aim, true));
            yield return new WaitForSeconds(0.65f);
            Check("completed Aka preparation can fuse", hands.murasaki.TryToggle(aim, true));
            yield return null;
            var purple = hands.murasaki.ActiveOrb;
            Check("launch fused Murasaki", hands.murasaki.TryToggle(aim, true));
            float hitDeadline = Time.time + 0.85f;
            yield return new WaitUntil(() => nav.opponent.CurrentHealth < 3000 || Time.time > hitDeadline);
            Check("Murasaki pierces Sukuna", nav.opponent.CurrentHealth == 2920 && purple != null && purple.IsAvailable);
            yield return new WaitForSeconds(0.12f);
            Check("Murasaki damages Sukuna once", nav.opponent.CurrentHealth == 2920);
            var motor = nav.player.GetComponent<PlayerMotor>();
            Vector3 before = nav.player.transform.position;
            Check("Ao dash starts without an orb", motor.TryAoDash(Vector3.right));
            for (int step = 0; step < 10; step++)
                motor.TickAerial(Vector3.zero, before + Vector3.forward * 20f, 0.02f, false, false, false, null);
            Check("Ao dash travels seven metres and costs five", Mathf.Abs(nav.player.transform.position.x - before.x - 7f) < 0.2f
                && Energy(nav.player).CurrentEnergy == 980 && !motor.TryAoDash(Vector3.right));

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
            Check("both domains start without charging yet", shrine.TryExpand() && voidDomain.TryExpand()
                && Energy(gojo).CurrentEnergy == 1000 && Energy(sukuna).CurrentEnergy == 4000);
            yield return new WaitForSeconds(1.75f);
            Check("overlap cancels both sure hits on completion", shrine.IsActive && voidDomain.IsActive
                && gojo.CurrentHealth == 1000 && !sukuna.ActionsLocked
                && Energy(gojo).CurrentEnergy == 950 && Energy(sukuna).CurrentEnergy == 3800);
            Place(gojo, Vector3.right * 15f);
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
            sukuna.ApplyDamage(749);
            Check("Shrine survives below the damage threshold", shrine.IsActive);
            sukuna.ApplyDamage(1);
            Check("Shrine collapses and the remaining Void locks Sukuna", !shrine.IsActive && voidDomain.IsActive
                && shrine.BurnoutSeconds > 0 && sukuna.ActionsLocked);
            Place(sukuna, Vector3.right * 14f);
            yield return null;
            yield return null;
            var sukunaRecovery = sukuna.GetComponent<DuelTechniqueRecovery>();
            Check("B repairs technique burnout at five seconds of healing cost", sukunaRecovery.TryRepair()
                && !sukunaRecovery.IsBurnedOut && Energy(sukuna).CurrentEnergy == 3740);
            Check("repaired Sukuna can cast again", shrine.TryExpand());
            yield return new WaitForSeconds(1.7f);
            Time.timeScale = 4f;
            float collapseBy = Time.time + 12.2f;
            yield return new WaitUntil(() => !voidDomain.IsActive || Time.time > collapseBy);
            Time.timeScale = 1f;
            Check("Shrine destroys the exposed barrier", shrine.IsActive && !voidDomain.IsActive
                && gojoRecovery.IsBurnedOut && !sukuna.ActionsLocked);
            Finish();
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
