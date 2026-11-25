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
    // A graphical loopback playtest with external decisions for each player.
    [DefaultExecutionOrder(-500)]
    internal sealed class NgoAgentDuel : MonoBehaviour
    {
        private const string Argument = "--ngo-agent-qa=";
        private const float CommandTimeout = 180f;
        private const int MaxTurns = 80;

        [Serializable]
        private sealed class Command
        {
            public int step;
            public string[] keys;
            public float dx, dy;
            public float holdSeconds = 2f;
            public bool left, right, quit;
        }

        [Serializable]
        private sealed class Turn
        {
            public int startTick, endTick;
            public bool quit;
        }

        [Serializable]
        private sealed class Observation
        {
            public int step, boundaryTick, observedServerTick, hp, enemyHp, ce, enemyCe, summonHp;
            public string role, character, round, ao, aka;
            public float hostGameSeconds;
            public Vector3 rootPosition, presentationPosition, enemyRootPosition, enemyPresentationPosition;
            public bool defending, domain, enemyDomain, locked;
            public MovementSample[] movementSamples;
        }

        [Serializable]
        private struct MovementSample
        {
            public int tick;
            public Vector3 position;
        }

        [Serializable]
        private struct CombatEvent
        {
            public int tick, damage;
            public string actor, action, result;
        }

        private static readonly Key[] AllowedKeys =
        {
            Key.W, Key.A, Key.S, Key.D, Key.Space, Key.LeftAlt, Key.Q, Key.E, Key.F,
            Key.C, Key.G, Key.H, Key.R, Key.B, Key.X, Key.V, Key.N, Key.LeftShift
        };

        private static NgoAgentDuel current;
        internal static bool Requested => Environment.GetCommandLineArgs()
            .Any(arg => arg.StartsWith(Argument, StringComparison.Ordinal));
        internal static bool Active => current != null;
        internal static bool OwnsInput(Mouse mouse) => Active && mouse != null && mouse == current.mouse;
        internal static Keyboard VirtualKeyboard => Active ? current.keyboard : null;
        internal static Mouse VirtualMouse => Active ? current.mouse : null;

        private readonly List<MovementSample> samples = new List<MovementSample>();
        private readonly List<CombatEvent> events = new List<CombatEvent>();
        private Keyboard keyboard;
        private Mouse mouse;
        private NetworkManager manager;
        private string folder, role, peer;
        private bool host, paused, captured;
        private float previousScale, started;
        private int ServerTick => manager.ServerTime.Tick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            string arg = args.FirstOrDefault(value => value.StartsWith(Argument, StringComparison.Ordinal));
            if (arg == null) return;

            bool host = args.Contains("--ngo-host");
            bool client = args.Contains("--ngo-client");
            var lobby = FindAnyObjectByType<DuelNgoLobby>();
            if (lobby == null || Application.isBatchMode || host == client
                || (client && !args.Contains("--ngo-address=127.0.0.1"))
                || args.Any(value => value.StartsWith("--ngo-balance-qa=", StringComparison.Ordinal))
                || arg.Length == Argument.Length)
            {
                Debug.LogError("[AGENT QA] Expected one graphical loopback role and an output directory.");
                Application.Quit(2);
                return;
            }

            var runner = lobby.gameObject.AddComponent<NgoAgentDuel>();
            current = runner;
            runner.folder = Path.GetFullPath(arg.Substring(Argument.Length));
            runner.host = host;
            runner.role = host ? "host" : "client";
            runner.peer = host ? "client" : "host";
            Directory.CreateDirectory(runner.folder);
            Application.runInBackground = true;
            // Both graphical players must receive their own virtual input in the background.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            runner.StartCoroutine(runner.Run(lobby));
        }

        internal static void RecordMovement(int tick, Vector3 position)
        {
            if (!Active) return;
            if (current.samples.Count == 120) current.samples.RemoveAt(0);
            current.samples.Add(new MovementSample { tick = tick, position = position });
        }

        internal static void RecordAction(DuelNgoFighter fighter, string action, string result)
        {
            if (!Active || !current.host) return;
            current.events.Add(new CombatEvent
            {
                tick = current.ServerTick, actor = fighter.Gojo ? "Gojo" : "Sukuna", action = action, result = result
            });
        }

        internal static void RecordSummon(DuelNgoFighter caster, Health summon)
        {
            RecordAction(caster, "Mahoraga", "summoned");
            var runner = current;
            summon.Damaged += hit => runner.RecordDamage("Mahoraga", hit);
        }

        private void RecordDamage(string target, DamageResult hit)
        {
            events.Add(new CombatEvent
            {
                tick = ServerTick, actor = target, action = hit.Attack.Kind.ToString(),
                result = hit.Attack.IsDomainSureHit ? "sure-hit damage" : "damage", damage = hit.ActualDamage
            });
        }

        private DuelNgoFighter Find(bool own)
        {
            return manager.SpawnManager?.PlayerObjects.Where(player => player != null && player.IsOwner == own)
                .Select(player => player.GetComponent<DuelNgoFighter>()).FirstOrDefault();
        }

        private void Input(Key[] keys, Command command = null)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            var state = new MouseState();
            if (command != null)
            {
                state.delta = new Vector2(Mathf.Clamp(command.dx, -1200f, 1200f), Mathf.Clamp(command.dy, -650f, 650f));
                if (command.left) state = state.WithButton(MouseButton.Left);
                if (command.right) state = state.WithButton(MouseButton.Right);
            }
            InputSystem.QueueStateEvent(mouse, state);
        }

        private void SetPaused(bool pause)
        {
            if (!host || paused == pause) return;
            if (pause) previousScale = Time.timeScale;
            paused = pause;
            Time.timeScale = pause ? 0f : previousScale;
        }

        private bool Ready(DuelNgoFighter local, DuelNgoFighter enemy) =>
            local != null && enemy != null && local.IsSpawned && enemy.IsSpawned && manager.IsConnectedClient;

        private string FilePath(string name) => Path.Combine(folder, name);
        private static string CommandName(string player, int step) => player + "-command-" + step + ".json";

        private void Write(string name, string value)
        {
            string path = FilePath(name);
            File.WriteAllText(path + ".tmp", value);
            File.Move(path + ".tmp", path);
        }

        private T Read<T>(string name) where T : class
        {
            try
            {
                var info = new FileInfo(FilePath(name));
                return info.Exists && info.Length <= 4096 ? JsonUtility.FromJson<T>(File.ReadAllText(info.FullName)) : null;
            }
            catch (Exception error) when (error is IOException || error is ArgumentException)
            {
                Debug.LogWarning("[AGENT QA] Invalid file " + name + ": " + error.Message);
                return null;
            }
        }

        private IEnumerator Capture(int step, Turn boundary, DuelNgoFighter local, DuelNgoFighter enemy)
        {
            captured = false;
            yield return new WaitForEndOfFrame();
            if (!Ready(local, enemy)) yield break;
            var observation = new Observation
            {
                step = step, role = role, boundaryTick = boundary.endTick, observedServerTick = ServerTick,
                hostGameSeconds = host ? Time.time - started : 0f,
                character = local.Gojo ? "Gojo" : "Sukuna", round = local.Round.Value.ToString(),
                hp = local.HealthPoints.Value, enemyHp = enemy.HealthPoints.Value,
                ce = local.EnergyPoints.Value, enemyCe = enemy.EnergyPoints.Value, summonHp = local.SummonHealth,
                rootPosition = local.transform.position, presentationPosition = local.PresentationPosition,
                enemyRootPosition = enemy.transform.position, enemyPresentationPosition = enemy.PresentationPosition,
                ao = ((SpellState)local.AoPhase.Value).ToString(), aka = local.AkaStatus.ToString(),
                defending = local.Defending, domain = local.DomainActive, enemyDomain = enemy.DomainActive,
                locked = local.Locked, movementSamples = samples.ToArray()
            };

            // Publish the image before its matching observation announces the completed capture.
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            if (screen == null) yield break;
            try
            {
                string path = FilePath(role + "-" + step + ".png");
                File.WriteAllBytes(path + ".tmp", screen.EncodeToPNG());
                File.Move(path + ".tmp", path);
            }
            finally { Destroy(screen); }

            Write(role + "-" + step + ".json", JsonUtility.ToJson(observation, true));
            if (host)
            {
                var lines = events.Select(item => JsonUtility.ToJson(item)).ToArray();
                File.AppendAllLines(FilePath("combat.jsonl"), lines);
                events.Clear();
            }
            captured = true;
        }

        private IEnumerator Run(DuelNgoLobby lobby)
        {
            manager = NetworkManager.Singleton;
            float deadline = Time.realtimeSinceStartup + 30f;
            while ((Find(true) == null || Find(false) == null) && Time.realtimeSinceStartup < deadline)
                yield return null;

            var local = Find(true);
            var enemy = Find(false);
            if (!Ready(local, enemy)) { Finish("connection-failed", 1); yield break; }
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            Input(Array.Empty<Key>());
            if (host)
            {
                lobby.StartRound();
                SetPaused(true);
            }

            // StartRound respawns both actors. Resolve the round's instances after replication.
            deadline = Time.realtimeSinceStartup + 15f;
            do
            {
                local = Find(true);
                enemy = Find(false);
                if (Ready(local, enemy) && local.Round.Value == DuelNgoFighter.RoundState.Active
                    && enemy.Round.Value == DuelNgoFighter.RoundState.Active) break;
                yield return null;
            } while (Time.realtimeSinceStartup < deadline);
            if (!Ready(local, enemy) || local.Round.Value != DuelNgoFighter.RoundState.Active
                || enemy.Round.Value != DuelNgoFighter.RoundState.Active)
            { Finish("round-start-failed", 1); yield break; }
            if (host)
            {
                local.Health.Damaged += hit => RecordDamage(local.Gojo ? "Gojo" : "Sukuna", hit);
                enemy.Health.Damaged += hit => RecordDamage(enemy.Gojo ? "Gojo" : "Sukuna", hit);
            }
            started = Time.time;

            for (int step = 0; step <= MaxTurns; step++)
            {
                string boundaryName = "boundary-" + step + ".json";
                if (host) Write(boundaryName, JsonUtility.ToJson(new Turn { endTick = ServerTick }));
                deadline = Time.realtimeSinceStartup + 10f;
                while (!File.Exists(FilePath(boundaryName)) && Ready(local, enemy) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Turn boundary = Read<Turn>(boundaryName);
                if (boundary == null || !Ready(local, enemy)) { Finish("boundary-missing", 1); yield break; }

                // NGO advances on unscaled time while the host physics and spell clocks are frozen.
                yield return new WaitForSecondsRealtime(.55f);
                yield return Capture(step, boundary, local, enemy);
                if (!Ready(local, enemy)) { Finish("disconnected", 1); yield break; }
                if (!captured) { Finish("capture-failed", 1); yield break; }
                if (local.Round.Value != DuelNgoFighter.RoundState.Active || step == MaxTurns)
                {
                    while (!File.Exists(FilePath(peer + "-" + step + ".json")) && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Finish(step == MaxTurns && local.Round.Value == DuelNgoFighter.RoundState.Active
                        ? "turn-limit" : local.Round.Value.ToString(), 0);
                    yield break;
                }

                int next = step + 1;
                string command = CommandName(role, next);
                string remoteCommand = CommandName(peer, next);
                string turnName = "turn-" + next + ".json";
                deadline = Time.realtimeSinceStartup + CommandTimeout;
                while (Ready(local, enemy) && Time.realtimeSinceStartup < deadline
                    && (host ? !File.Exists(FilePath(command)) || !File.Exists(FilePath(remoteCommand))
                        : !File.Exists(FilePath(turnName))))
                    yield return null;

                if (!Ready(local, enemy)) { Finish("disconnected", 1); yield break; }
                Command action = Read<Command>(command);
                if (action == null || action.step != next || Time.realtimeSinceStartup >= deadline)
                { Finish("missing-or-invalid-command", 1); yield break; }

                Turn turn;
                if (host)
                {
                    Command guest = Read<Command>(remoteCommand);
                    if (guest == null || guest.step != next) { Finish("invalid-client-command", 1); yield break; }
                    int begin = ServerTick + 12;
                    turn = new Turn { startTick = begin, endTick = begin + (int)manager.NetworkConfig.TickRate * 2,
                        quit = action.quit || guest.quit };
                    Write(turnName, JsonUtility.ToJson(turn));
                }
                else turn = Read<Turn>(turnName);

                if (turn == null) { Finish("invalid-turn", 1); yield break; }
                if (turn.quit) { Finish("stopped", 0); yield break; }
                while (ServerTick < turn.startTick && Ready(local, enemy)) yield return null;
                if (!Ready(local, enemy)) { Finish("disconnected", 1); yield break; }

                var keys = (action.keys ?? Array.Empty<string>())
                    .Select(name => Enum.TryParse(name, true, out Key key) ? key : Key.None)
                    .Where(key => Array.IndexOf(AllowedKeys, key) >= 0).Distinct().ToArray();
                samples.Clear();
                SetPaused(false);
                Input(keys, action);
                yield return null;

                // Keep the movement keys down and release click/delta one frame after the edge.
                Input(keys);
                float hold = float.IsFinite(action.holdSeconds) ? Mathf.Clamp(action.holdSeconds, .1f, 2f) : 2f;
                int releaseTick = turn.startTick + Mathf.CeilToInt(hold * manager.NetworkConfig.TickRate);
                while (ServerTick < releaseTick && Ready(local, enemy)) yield return null;
                Input(Array.Empty<Key>());
                while (ServerTick < turn.endTick && Ready(local, enemy)) yield return null;
                SetPaused(true);
            }
        }

        private void Finish(string status, int exitCode)
        {
            SetPaused(false);
            Write(role + "-result.txt", status);
            Debug.Log("[AGENT QA] " + role + " " + status);
            Application.Quit(exitCode);
        }

        private void OnDestroy()
        {
            SetPaused(false);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (current == this) current = null;
        }
    }
}
#endif
