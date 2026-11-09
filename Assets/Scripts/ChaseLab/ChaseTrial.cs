using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace JujutsuDuel.ChaseLab
{
    public sealed class ChaseArena
    {
        public static readonly ChaseArena[] All =
        {
            new ChaseArena("Open arena", new Vector3Int(3, 0, 22), Array.Empty<Bounds>(),
                new Vector3Int(13, 0, 5), new Vector3Int(24, 0, 5), new Vector3Int(24, 6, 5),
                new Vector3Int(24, 6, 17), new Vector3Int(30, 6, 17), new Vector3Int(30, 3, 17),
                new Vector3Int(30, 3, 23)),
            new ChaseArena("Wall and low canopy", new Vector3Int(4, 0, 14), new[]
            {
                Box(15.5f, 0, 3.5f, 17.5f, 3.5f, 24.5f),
                Box(13.5f, 5, 8.5f, 19.5f, 11, 21.5f)
            },
                new Vector3Int(24, 0, 12), new Vector3Int(30, 0, 12), new Vector3Int(30, 0, 18),
                new Vector3Int(24, 0, 18), new Vector3Int(24, 4, 18), new Vector3Int(24, 4, 12),
                new Vector3Int(28, 4, 12), new Vector3Int(28, 0, 12), new Vector3Int(31, 0, 12)),
            new ChaseArena("Stacked air corridor", new Vector3Int(3, 0, 13), new[]
            {
                Box(10.5f, 0, 0.5f, 12.5f, 4.5f, 20.5f),
                Box(9.5f, 8.8f, 0.5f, 14.5f, 13, 20.5f),
                Box(21.5f, 0, 7.5f, 23.5f, 7.5f, 27.5f),
                Box(20.5f, 9, 7.5f, 25.5f, 13, 27.5f),
                Box(16.5f, 7, 9.5f, 19.5f, 11, 17.5f)
            },
                new Vector3Int(29, 0, 12), new Vector3Int(29, 7, 12), new Vector3Int(33, 7, 12),
                new Vector3Int(33, 7, 21), new Vector3Int(27, 7, 21), new Vector3Int(27, 4, 21),
                new Vector3Int(27, 4, 14), new Vector3Int(32, 4, 14), new Vector3Int(32, 7, 14),
                new Vector3Int(32, 7, 18))
        };

        public readonly string Name;
        public readonly Vector3Int Start;
        public readonly Bounds[] Obstacles;
        public readonly Vector3Int[] Waypoints;

        private ChaseArena(string name, Vector3Int start, Bounds[] obstacles, params Vector3Int[] waypoints)
        {
            Name = name;
            Start = start;
            Obstacles = obstacles;
            Waypoints = waypoints;
        }

        private static Bounds Box(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var box = new Bounds();
            box.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
            return box;
        }
    }

    public sealed class ChaseTrial
    {
        public const float StepSeconds = 0.25f;
        public const int Repeats = 7;
        private const int StepLimit = 160;
        private const float StepDistance = 1f;
        private const float ApproachDistance = 1f;
        private const float MotionEpsilon = 0.0001f;

        public static readonly string[] Modes = { "Dijkstra", "A*", "MT-D* Lite (static grid)", "Direct only (control)" };
        public const int DirectOnly = 3;

        private readonly ChaseGrid grid;
        private readonly ChasePathSearch search;
        private readonly List<int> targetRoute;
        private readonly List<int> route = new List<int>();
        private readonly List<double> searchSamples = new List<double>(StepLimit);
        private readonly List<(int Start, int Goal)> queries;
        private int lastGoal = -1;
        private int routeIndex;
        private int shortcutIndex;
        private bool direct;

        public Vector3 Hunter { get; private set; }
        public int Target => targetRoute[Math.Min(StepNumber, targetRoute.Count - 1)];
        public int StepNumber { get; private set; }
        public bool Captured { get; private set; }
        public bool Finished => Captured || StepNumber == StepLimit;
        public int Searches => searchSamples.Count;
        public int Expanded { get; private set; }
        public int Reused { get; private set; }
        public int DirectSteps { get; private set; }
        public int BlockedSteps { get; private set; }
        public int DetourSteps { get; private set; }
        public int StalledSteps { get; private set; }
        public float TravelMeters { get; private set; }
        public float MaxHunterHeight { get; private set; }
        public double TotalSearchMs { get; private set; }
        public double TotalUpdateMs { get; private set; }
        public float ElapsedSeconds => StepNumber * StepSeconds;
        public IReadOnlyList<int> TargetRoute => targetRoute;
        public IReadOnlyList<int> Route => route;
        public int RouteIndex => shortcutIndex;
        public bool HasDirectPath => direct;

        public ChaseTrial(ChaseGrid grid, ChaseArena arena, int mode,
            List<(int Start, int Goal)> queries = null)
        {
            this.grid = grid;
            this.queries = queries;
            if (mode != DirectOnly) search = new ChasePathSearch(grid, (ChaseAlgorithm)mode);
            targetRoute = BuildTargetRoute(grid, arena);
            int start = ChaseGrid.Id(arena.Start);
            if (grid.Neighbors[start].Length == 0)
                throw new InvalidOperationException($"Blocked hunter spawn in {arena.Name}.");
            Hunter = ChaseGrid.Position(start);
            direct = grid.CanTraverse(Hunter, ChaseGrid.Position(Target));
        }

        public void Advance()
        {
            if (Finished) return;
            long started = Stopwatch.GetTimestamp();
            StepNumber++;

            Vector3 destination = ChaseGrid.Position(Target);
            direct = grid.CanTraverse(Hunter, destination);
            Vector3 next = Move(destination);
            float distance = Vector3.Distance(Hunter, next);
            if (distance < MotionEpsilon) StalledSteps++;
            else if (direct || search == null) DirectSteps++;
            else DetourSteps++;

            Hunter = next;
            TravelMeters += distance;
            MaxHunterHeight = Mathf.Max(MaxHunterHeight, Hunter.y - ChaseGrid.FootOffset);
            Captured = (Hunter - destination).sqrMagnitude <= ApproachDistance * ApproachDistance
                && grid.CanTraverse(Hunter, destination);
            TotalUpdateMs += MillisecondsSince(started);
        }

        private Vector3 Move(Vector3 destination)
        {
            if (direct)
            {
                route.Clear();
                lastGoal = -1;
                return Vector3.MoveTowards(Hunter, destination, StepDistance);
            }

            BlockedSteps++;
            if (search == null)
            {
                // The control keeps pursuing in a straight line until the body reaches the obstacle.
                Vector3 attempted = Vector3.MoveTowards(Hunter, destination, StepDistance);
                return grid.CanTraverse(Hunter, attempted) ? attempted : Hunter;
            }

            if (lastGoal != Target) Plan();
            for (int i = route.Count - 1; i >= routeIndex; i--)
            {
                Vector3 waypoint = ChaseGrid.Position(route[i]);
                if (!grid.CanTraverse(Hunter, waypoint)) continue;

                shortcutIndex = i;
                Vector3 next = Vector3.MoveTowards(Hunter, waypoint, StepDistance);
                routeIndex = next == waypoint ? i + 1 : i;
                if (next != Hunter) return next;
            }
            return Hunter;
        }

        private void Plan()
        {
            lastGoal = Target;
            routeIndex = shortcutIndex = 0;
            int start = grid.Anchor(Hunter);
            queries?.Add((start, Target));
            long started = Stopwatch.GetTimestamp();
            search.Find(start, Target, route);
            double duration = MillisecondsSince(started);
            searchSamples.Add(duration);
            TotalSearchMs += duration;
            Expanded += search.Expanded;
            Reused += search.Reused;
        }

        private static List<int> BuildTargetRoute(ChaseGrid grid, ChaseArena arena)
        {
            Vector3Int current = arena.Waypoints[0];
            var cells = new List<int> { ChaseGrid.Id(current) };
            foreach (Vector3Int waypoint in arena.Waypoints)
            {
                Vector3Int delta = waypoint - current;
                Vector3Int direction = new Vector3Int(Math.Sign(delta.x), Math.Sign(delta.y), Math.Sign(delta.z));
                while (current != waypoint)
                {
                    current += direction;
                    int node = ChaseGrid.Id(current);
                    if (Array.IndexOf(grid.Neighbors[cells[cells.Count - 1]], node) < 0)
                        throw new InvalidOperationException($"Invalid target route in {arena.Name} at {current}.");
                    cells.Add(node);
                }
            }
            return cells;
        }

        public static ChaseTrial Run(ChaseGrid grid, ChaseArena arena, int mode,
            List<(int Start, int Goal)> queries = null)
        {
            var run = new ChaseTrial(grid, arena, mode, queries);
            while (!run.Finished) run.Advance();
            return run;
        }

        public static (string Pursuits, string Matched) RunMatrix(ChaseGrid[] grids, string directory)
        {
            Directory.CreateDirectory(directory);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string path = Path.Combine(directory, "chase-v2-" + stamp + ".csv");
            string matchedPath = Path.Combine(directory, "matched-v2-" + stamp + ".csv");
            using (var writer = new StreamWriter(path))
            {
                writer.WriteLine("scenario,mode,repeat,approached,sim_seconds,travel_m,max_hunter_y_m,target_y_at_approach_m,blocked_steps,direct_steps,detour_steps,stalled_steps,searches,expanded,reused,total_search_ms,p95_search_ms,total_update_ms");
                for (int scenario = 0; scenario < ChaseArena.All.Length; scenario++)
                {
                    ChaseArena arena = ChaseArena.All[scenario];
                    for (int mode = 0; mode < Modes.Length; mode++) Run(grids[scenario], arena, mode);

                    // Rotate order so every method runs in different positions after warmup.
                    for (int repeat = 0; repeat < Repeats; repeat++)
                    {
                        for (int slot = 0; slot < Modes.Length; slot++)
                        {
                            int mode = (slot + repeat) % Modes.Length;
                            var run = Run(grids[scenario], arena, mode);
                            string captureHeight = run.Captured ? ChaseGrid.Cell(run.Target).y.ToString() : "";
                            writer.WriteLine(FormattableString.Invariant(
                                $"{arena.Name},{Modes[mode]},{repeat + 1},{run.Captured},{run.ElapsedSeconds:F2},{run.TravelMeters:F3},{run.MaxHunterHeight:F3},{captureHeight},{run.BlockedSteps},{run.DirectSteps},{run.DetourSteps},{run.StalledSteps},{run.Searches},{run.Expanded},{run.Reused},{run.TotalSearchMs:F6},{run.P95SearchMs():F6},{run.TotalUpdateMs:F6}"));
                        }
                    }
                }
            }
            WriteMatchedQueries(grids, matchedPath);
            return (path, matchedPath);
        }

        private static void WriteMatchedQueries(ChaseGrid[] grids, string path)
        {
            using var writer = new StreamWriter(path);
            writer.WriteLine("scenario,mode,repeat,searches,path_cost_cells,expanded,reused,total_search_ms");
            for (int scenario = 0; scenario < ChaseArena.All.Length; scenario++)
            {
                ChaseArena arena = ChaseArena.All[scenario];
                ChaseGrid grid = grids[scenario];
                var queries = new List<(int Start, int Goal)>();
                // Take one deterministic trace from the A* pursuit, outside the timed runs.
                Run(grid, arena, (int)ChaseAlgorithm.AStar, queries);
                if (queries.Count == 0) continue;

                for (int mode = 0; mode < DirectOnly; mode++) Replay(mode, 0);
                for (int repeat = 0; repeat < Repeats; repeat++)
                    for (int slot = 0; slot < DirectOnly; slot++)
                        Replay((slot + repeat) % DirectOnly, repeat + 1);

                void Replay(int mode, int repeat)
                {
                    var planner = new ChasePathSearch(grid, (ChaseAlgorithm)mode);
                    var route = new List<int>();
                    int cost = 0;
                    int expanded = 0;
                    int reused = 0;
                    double milliseconds = 0;
                    foreach (var (start, goal) in queries)
                    {
                        long before = Stopwatch.GetTimestamp();
                        bool found = planner.Find(start, goal, route);
                        milliseconds += MillisecondsSince(before);
                        if (!found) throw new InvalidOperationException($"No replay path in {arena.Name}.");
                        cost += route.Count - 1;
                        expanded += planner.Expanded;
                        reused += planner.Reused;
                    }

                    if (repeat > 0)
                        writer.WriteLine(FormattableString.Invariant(
                            $"{arena.Name},{Modes[mode]},{repeat},{queries.Count},{cost},{expanded},{reused},{milliseconds:F6}"));
                }
            }
        }

        private double P95SearchMs()
        {
            if (Searches == 0) return 0;
            searchSamples.Sort();
            return searchSamples[(int)Math.Ceiling(0.95 * Searches) - 1];
        }

        private static double MillisecondsSince(long started) =>
            (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
    }
}
