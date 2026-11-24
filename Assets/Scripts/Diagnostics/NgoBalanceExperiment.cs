#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JujutsuDuel.NgoPrototype;
using JujutsuDuel.Prototype;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace JujutsuDuel.Diagnostics
{
    // Opt-in, localhost QA only. Inputs go through the ordinary client path.
    // No gameplay state, damage, cooldown, energy or positions are written.
    internal sealed class NgoBalanceExperiment : MonoBehaviour
    {
        [Serializable] private sealed class Sample
        {
            public float time, distance;
            public int gojoHp, sukunaHp, gojoCe, sukunaCe;
            public bool gojoDefense, sukunaDefense, gojoDomain, sukunaDomain;
            public int summonHp;
        }
        [Serializable] private sealed class DamageTotal
        {
            public string target, technique;
            public int hits, damage;
        }
        [Serializable] private sealed class Report
        {
            public string character, role, policy, outcome;
            public bool completed;
            public float seconds;
            public int startHp, startEnemyHp, endHp, endEnemyHp, endCe, endEnemyCe;
            public int clicks, primary, secondary, special, defense, domain, healingTicks;
            public List<Sample> samples = new List<Sample>();
            public List<DamageTotal> damageTotals = new List<DamageTotal>();
        }
        private static Mouse ownedMouse;
        private string path, policy;
        private Keyboard keys;
        private Mouse mouse;
        private Report report;
        private float limit = 35f;
        private float nextAction, nextDefense, nextSample;
        private int alternation;
        private bool domainRequested;

        internal static bool OwnsInput(Mouse candidate) => ownedMouse != null && candidate == ownedMouse;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            const string prefix = "--ngo-balance-qa=";
            string output = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
            if (output == null) return;
            // Never attach an automated player to a public session.
            bool localHost = args.Contains("--ngo-host");
            bool localClient = args.Contains("--ngo-client") && args.Contains("--ngo-address=127.0.0.1");
            if (!Application.isBatchMode || (!localHost && !localClient)) { Application.Quit(2); return; }
            var lobby = FindAnyObjectByType<DuelNgoLobby>();
            if (lobby == null) { Application.Quit(2); return; }
            var runner = lobby.gameObject.AddComponent<NgoBalanceExperiment>();
            runner.path = Path.GetFullPath(output.Substring(prefix.Length));
            runner.policy = args.Contains("--balance-policy=close") ? "close" : "mixed";
            string duration = args.FirstOrDefault(a => a.StartsWith("--balance-seconds=", StringComparison.Ordinal));
            if (duration != null && float.TryParse(duration.Substring(18), out float parsed))
                runner.limit = Mathf.Clamp(parsed, 10f, 120f);
            runner.StartCoroutine(runner.Run(lobby));
        }

        private static DuelNgoFighter Find(bool own)
        {
            var manager = NetworkManager.Singleton;
            return manager == null || manager.SpawnManager == null ? null :
                manager.SpawnManager.PlayerObjects.Where(p => p != null && p.IsOwner == own)
                    .Select(p => p.GetComponent<DuelNgoFighter>()).FirstOrDefault();
        }

        private void Finish(string outcome, bool completed, float seconds,
            DuelNgoFighter local, DuelNgoFighter other, bool deferQuit = false)
        {
            report.outcome = outcome;
            report.completed = completed;
            report.seconds = seconds;
            if (local != null)
            {
                report.endHp = local.IsServer ? local.Health.CurrentHealth : local.HealthPoints.Value;
                report.endCe = local.IsServer ? local.Energy.CurrentEnergy : local.EnergyPoints.Value;
            }
            if (other != null)
            {
                report.endEnemyHp = other.IsServer ? other.Health.CurrentHealth : other.HealthPoints.Value;
                report.endEnemyCe = other.IsServer ? other.Energy.CurrentEnergy : other.EnergyPoints.Value;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            Debug.Log("[BALANCE QA] " + outcome + " " + report.character + " " + seconds.ToString("F1"));
            ownedMouse = null;
            if (!deferQuit) Application.Quit(completed ? 0 : 1);
        }

        private void RecordDamage(string target, DamageResult result)
        {
            if (!result.Applied) return;
            string kind = result.Attack.IsDomainSureHit ? "Domain/" + result.Attack.Kind : result.Attack.Kind.ToString();
            var entry = report.damageTotals.Find(item => item.target == target && item.technique == kind);
            if (entry == null)
            {
                entry = new DamageTotal { target = target, technique = kind };
                report.damageTotals.Add(entry);
            }
            entry.hits++;
            entry.damage += result.ActualDamage;
        }

        private IEnumerator Run(DuelNgoLobby lobby)
        {
            report = new Report { policy = policy };
            keys = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            ownedMouse = mouse;
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((Find(true) == null || Find(false) == null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (Find(true) == null || Find(false) == null)
            { Finish("connection-failure", false, 0f, null, null); yield break; }
            bool host = NetworkManager.Singleton.IsHost;
            report.role = host ? "host" : "client";
            if (host) lobby.StartRound();
            deadline = Time.realtimeSinceStartup + 15f;
            while ((Find(true) == null || Find(false) == null ||
                Find(true).Round.Value != DuelNgoFighter.RoundState.Active ||
                Find(false).Round.Value != DuelNgoFighter.RoundState.Active)
                && Time.realtimeSinceStartup < deadline) yield return null;
            var local = Find(true);
            var other = Find(false);
            if (local == null || other == null || local.Round.Value != DuelNgoFighter.RoundState.Active)
            { Finish("start-failure", false, 0f, local, other); yield break; }

            report.character = local.Gojo ? "Gojo" : "Sukuna";
            report.startHp = local.HealthPoints.Value;
            report.startEnemyHp = other.HealthPoints.Value;
            Action<DamageResult> localDamage = result => RecordDamage(local.Gojo ? "Gojo" : "Sukuna", result);
            Action<DamageResult> otherDamage = result => RecordDamage(other.Gojo ? "Gojo" : "Sukuna", result);
            if (host)
            {
                local.Health.Damaged += localDamage;
                other.Health.Damaged += otherDamage;
            }
            float start = Time.realtimeSinceStartup;
            var camera = Camera.main != null ? Camera.main.GetComponent<DuelNgoCamera>() : null;
            if (camera == null) { Finish("camera-missing", false, 0f, local, other); yield break; }
            Debug.Log("[BALANCE QA] START " + report.character + " " + policy);
            while (Time.realtimeSinceStartup - start < limit &&
                local != null && other != null && local.IsSpawned && other.IsSpawned &&
                local.Round.Value == DuelNgoFighter.RoundState.Active)
            {
                float elapsed = Time.realtimeSinceStartup - start;
                Vector3 delta = other.transform.position - local.PresentationPosition;
                float distance = delta.magnitude;
                if (elapsed >= nextSample)
                {
                    nextSample = elapsed + 1f;
                    var g = local.Gojo ? local : other;
                    var s = local.Gojo ? other : local;
                    report.samples.Add(new Sample { time = elapsed, distance = distance,
                        gojoHp = g.HealthPoints.Value, sukunaHp = s.HealthPoints.Value,
                        gojoCe = g.EnergyPoints.Value, sukunaCe = s.EnergyPoints.Value,
                        gojoDefense = g.Defending, sukunaDefense = s.Defending,
                        gojoDomain = g.DomainActive, sukunaDomain = s.DomainActive,
                        summonHp = s.SummonHealth });
                }
                // Use replicated actor positions and the normal orbit input.
                // No aim RPC or server mutation bypasses the actual game controls.
                var list = new List<Key>(5);
                Vector3 desired = delta + Vector3.up * .10f;
                Vector2 targetAngles = DuelCameraOrbit.NetworkAimAngles(desired);
                Vector2 currentAngles = DuelCameraOrbit.NetworkAimAngles(camera.LookDirection);
                float yawError = Mathf.DeltaAngle(currentAngles.x, targetAngles.x);
                float pitchError = targetAngles.y - currentAngles.y;
                float sensitivity = camera.IsFirstPerson ? .12f : .16f;
                Vector2 movement = new Vector2(Mathf.Clamp(yawError / sensitivity, -180f, 180f),
                    Mathf.Clamp(pitchError / sensitivity, -120f, 120f));
                if (Mathf.Abs(yawError) > 12f) list.Add(yawError > 0f ? Key.D : Key.A);
                float desiredRange = policy == "close" ? 1.25f : local.Gojo ? 5f : 4f;
                if (distance > desiredRange + .4f) list.Add(Key.W);
                else if (distance < desiredRange - .6f && policy != "close") list.Add(Key.S);
                if (delta.y > 1.2f) list.Add(Key.Space);
                else if (delta.y < -1.2f) list.Add(Key.LeftAlt);
                bool click = false;
                if (!local.Locked && elapsed >= nextAction && Mathf.Abs(yawError) < 18f)
                {
                    nextAction = elapsed + .28f;
                    if (policy == "close")
                    {
                        if (distance < 2.1f) { click = true; report.clicks++; }
                    }
                    else if (local.Gojo)
                    {
                        if (!domainRequested && elapsed > 10f && distance < 12f)
                        { list.Add(Key.G); report.domain++; domainRequested = true; nextAction = elapsed + 1f; }
                        else if (local.AoPhase.Value == (byte)SpellState.Holding)
                        { list.Add(Key.Q); report.primary++; nextAction = elapsed + .7f; }
                        else if (local.AkaPhase.Value == (byte)SpellState.Holding)
                        { list.Add(Key.E); report.secondary++; nextAction = elapsed + .7f; }
                        else if (distance <= 2f) { click = true; report.clicks++; }
                        else if (distance < 18f && local.BurnoutSeconds == 0)
                        {
                            if ((alternation++ & 1) == 0) { list.Add(Key.Q); report.primary++; }
                            else { list.Add(Key.E); report.secondary++; }
                            nextAction = elapsed + 1f;
                        }
                    }
                    else
                    {
                        if (!domainRequested && elapsed > 10f && distance < 12f)
                        { list.Add(Key.G); report.domain++; domainRequested = true; nextAction = elapsed + 1f; }
                        else if (other.Defending != local.Defending && elapsed >= nextDefense)
                        { list.Add(Key.C); report.defense++; nextDefense = elapsed + 1f; }
                        else if (distance < 1.6f && !local.Defending)
                        { list.Add(Key.E); report.secondary++; nextAction = elapsed + .65f; }
                        else if (distance < 2.1f) { click = true; report.clicks++; }
                        else if (distance < 22f && !local.Defending)
                        { list.Add(Key.Q); report.primary++; nextAction = elapsed + .65f; }
                    }
                }
                keys.MakeCurrent(); mouse.MakeCurrent();
                InputSystem.QueueStateEvent(keys, new KeyboardState(list.ToArray()));
                var state = new MouseState { delta = movement };
                if (click) state = state.WithButton(MouseButton.Left);
                InputSystem.QueueStateEvent(mouse, state);
                yield return null;
            }
            float duration = Time.realtimeSinceStartup - start;
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            InputSystem.QueueStateEvent(mouse, new MouseState());
            string result = local == null || other == null || !local.IsSpawned || !other.IsSpawned
                ? "disconnected" : local.Round.Value == DuelNgoFighter.RoundState.Active
                    ? "timeout" : local.Round.Value.ToString().ToLowerInvariant();
            // Capture at the cutoff before either peer shuts down. The host
            // report is authoritative; the client's snapshot is cross-check data.
            if (host)
            {
                if (local != null) local.Health.Damaged -= localDamage;
                if (other != null) other.Health.Damaged -= otherDamage;
            }
            bool completed = result != "disconnected";
            Finish(result, completed, duration, local, other, true);
            yield return new WaitForSecondsRealtime(host ? 3f : .5f);
            Application.Quit(completed ? 0 : 1);
        }

        private void OnDestroy()
        {
            if (ownedMouse == mouse) ownedMouse = null;
            if (keys != null && keys.added) InputSystem.RemoveDevice(keys);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        }
    }
}
#endif
