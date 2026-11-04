// Opt-in QA observer only. Absent from release builds and inactive in normal play.
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Prototype
{
    public sealed class GojoTwoHitStandaloneSmoke : MonoBehaviour
    {
        [Serializable] private sealed class CheckItem { public string name; public bool passed; }
        [Serializable] private sealed class SmokeReport
        {
            public bool completed, passed;
            public int errors, hits, framesAdvanced;
            public string unityVersion, scene;
            public List<CheckItem> checks;
        }
        private readonly List<CheckItem> checks = new List<CheckItem>();
        private readonly HashSet<long> attackIds = new HashSet<long>();
        private string reportPath;
        private int errors, hits;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string prefix = "--two-hit-smoke-report=";
            foreach (var argument in Environment.GetCommandLineArgs())
            {
                if (!argument.StartsWith(prefix, StringComparison.Ordinal)) continue;
                var host = new GameObject("Opt-in standalone smoke observer");
                DontDestroyOnLoad(host);
                var observer = host.AddComponent<GojoTwoHitStandaloneSmoke>();
                observer.reportPath = Path.GetFullPath(argument.Substring(prefix.Length));
                observer.StartCoroutine(observer.Verify());
                break;
            }
        }

        private void Check(string name, bool passed) { checks.Add(new CheckItem { name = name, passed = passed }); }
        private void OnLog(string message, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++; }
        private void OnDamage(DamageResult damage)
        {
            if (damage.Attack.Kind != AttackKind.BasicPunch) return;
            hits++;
            attackIds.Add(damage.Attack.AttackId);
        }
        private static void Place(GameObject actor, Vector3 position, Vector3 direction)
        {
            var controller = actor.GetComponent<CharacterController>();
            controller.enabled = false;
            actor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            controller.enabled = true;
            Physics.SyncTransforms();
        }
        private GameObject Prepare()
        {
            var player = GameObject.Find("Player");
            var enemy = GameObject.Find("PracticeOpponent");
            player.GetComponent<PlayerInputReader>().enabled = false;
            enemy.GetComponent<PracticeOpponent>().enabled = false;
            var feedbacks = FindObjectsByType<GojoImpactFeedback>();
            Check("Standalone has exactly one impact-feedback owner", feedbacks.Length == 1);
            if (feedbacks.Length != 1) throw new InvalidOperationException("Expected exactly one impact-feedback owner.");
            var feedback = feedbacks[0];
            // Headless smoke does not test an audio output device.
            feedback.soundEnabled = false;
            return player;
        }
        private IEnumerator Verify()
        {
            bool completed = false;
            int frame = Time.frameCount;
            Application.logMessageReceived += OnLog;
            try
            {
                var player = Prepare();
                var enemy = GameObject.Find("PracticeOpponent");
                var combo = player.GetComponent<GojoTwoHitCombo>();
                var motion = player.GetComponentInChildren<GojoTwoHitMotion>();
                var health = player.GetComponent<Health>();
                var enemyHealth = enemy.GetComponent<Health>();
                var energy = player.GetComponent<CursedEnergy>();
                enemyHealth.Damaged += OnDamage;
                Check("Standalone loaded the separate two-hit scene", SceneManager.GetActiveScene().path == "Assets/Scenes/GojoTwoHitSparring.unity");
                Check("Standalone graph and avatar valid", motion.GraphReady && motion.animator.avatar.isHuman && motion.animator.avatar.isValid);
                Check("Standalone energy and HP restored", energy.CurrentEnergy == 1000 && health.CurrentHealth == 100 && enemyHealth.CurrentHealth == 100);
                Check("Standalone root motion remains off", !motion.animator.applyRootMotion);
                Place(player, new Vector3(0, 0, -0.6f), Vector3.forward);
                Place(enemy, new Vector3(0, 0, 0.6f), Vector3.back);
                yield return null;
                Vector3 hand = motion.animator.GetBoneTransform(HumanBodyBones.LeftHand).position;
                bool first = combo.RequestPunch(), second = combo.RequestPunch();
                bool third = combo.RequestPunch();
                float deadline = Time.realtimeSinceStartup + 10;
                float handMovement = 0;
                while ((combo.Stage != -1 || combo.Punch.IsAttacking) && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    handMovement = Mathf.Max(handMovement, Vector3.Distance(hand, motion.animator.GetBoneTransform(HumanBodyBones.LeftHand).position));
                }
                Check("Standalone accepts only first and one follow-up", first && second && !third && combo.StartedAttacks == 2);
                Check("Standalone resolves two distinct 20-damage hits", hits == 2 && attackIds.Count == 2 && enemyHealth.CurrentHealth == 60);
                Check("Standalone basic chain spends no energy", energy.CurrentEnergy == 1000);
                Check("Standalone evaluates moving bones", handMovement > 0.01f);
                Check("Standalone chain ends and restores time", !combo.Punch.IsAttacking && combo.Stage == -1 && Mathf.Approximately(Time.timeScale, 1));
                enemyHealth.Damaged -= OnDamage;
                health.ApplyDamage(9999);
                yield return null; yield return null;
                var result = GameObject.Find("Prototype HUD").GetComponent<DuelResult>();
                Check("Standalone reports defeat", result.Outcome == DuelOutcome.Defeat);
                bool restart = result.TryRestart();
                deadline = Time.realtimeSinceStartup + 10;
                while (GameObject.Find("Player") == player && Time.realtimeSinceStartup < deadline) yield return null;
                yield return null;
                var restored = Prepare();
                Check("Standalone R path recreates scene state", restart && restored != player && restored.GetComponent<Health>().CurrentHealth == 100
                    && restored.GetComponent<CursedEnergy>().CurrentEnergy == 1000 && restored.GetComponent<GojoTwoHitCombo>().Stage == -1);
                Check("Standalone recreated graph is valid", restored.GetComponentInChildren<GojoTwoHitMotion>().GraphReady);
                Check("Standalone actual frames advance", Time.frameCount - frame > 20);
                Check("Standalone has no observed runtime errors", errors == 0);
                completed = true;
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                bool passed = completed && errors == 0 && checks.TrueForAll(item => item.passed);
                var report = new SmokeReport { completed = completed, passed = passed, errors = errors, hits = hits,
                    framesAdvanced = Time.frameCount - frame, unityVersion = Application.unityVersion,
                    scene = SceneManager.GetActiveScene().path, checks = checks };
                Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
                Application.Quit(passed ? 0 : 2);
            }
        }
    }
}
#endif
