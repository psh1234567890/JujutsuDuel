using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace JujutsuDuel.ChaseLab
{
    public sealed class ChaseTrial
    {
        public const float StepSeconds = 0.25f;
        public const int StepLimit = 120;
        public static readonly string[] Scenarios = { "Ground detour", "Over the wall", "Air turn and landing" };
        public static readonly string[] Algorithms = { "Dijkstra", "A*", "MT-D* Lite (static grid)" };

        private static readonly Vector3Int HunterStart = new Vector3Int(2, 0, 17);
        private static readonly Vector3Int[][] Waypoints =
        {
            new[] { Cell(7, 0, 8), Cell(7, 0, 3), Cell(19, 0, 3), Cell(19, 0, 12) },
            new[] { Cell(8, 0, 9), Cell(8, 4, 9), Cell(14, 4, 9), Cell(14, 0, 9), Cell(21, 0, 9) },
            new[] { Cell(20, 0, 3), Cell(20, 6, 3), Cell(16, 6, 3), Cell(16, 6, 16), Cell(16, 0, 16), Cell(8, 0, 16) }
        };

        private readonly ChasePathSearch search;
        private readonly List<int> targetRoute;
        private readonly List<int> route = new List<int>();
        private int lastGoal = -1;
        private int nextWaypoint;
        private int routeIndex;

        public int Hunter { get; private set; } = ChaseGrid.Id(HunterStart);
        public int Target => targetRoute[nextWaypoint];
        public int StepNumber { get; private set; }
        public bool Captured { get; private set; }
        public bool Finished => Captured || StepNumber == StepLimit;
        public int Searches { get; private set; }
        public int Expanded { get; private set; }
        public int Reused { get; private set; }
        public int LastCost { get; private set; }
        public int TravelCells { get; private set; }
        public int MaxHunterHeight { get; private set; }
        public double TotalMs { get; private set; }
        public double MaxMs { get; private set; }
        public float ElapsedSeconds => StepNumber * StepSeconds;
        public IReadOnlyList<int> Route => route;
        public IReadOnlyList<int> TargetRoute => targetRoute;
        public int RouteIndex => routeIndex;

        public ChaseTrial(ChaseGrid grid, int scenario, ChaseAlgorithm algorithm)
        {
            search = new ChasePathSearch(grid, algorithm);
            targetRoute = BuildTargetRoute(grid, scenario);
            Plan();
        }

        public void Advance()
        {
            if (Finished) return;
            StepNumber++;
            // Both agents move one meter per step. Gojo waits at the last waypoint.
            nextWaypoint = Math.Min(StepNumber, targetRoute.Count - 1);
            if (lastGoal != Target) Plan();
            if (ChaseGrid.Distance(Hunter, Target) > 1 && routeIndex < route.Count)
            {
                Hunter = route[routeIndex++];
                TravelCells++;
                MaxHunterHeight = Math.Max(MaxHunterHeight, ChaseGrid.Cell(Hunter).y);
            }
            // Same cell or an adjacent traversable cell. Fixed grid edges
            // represent clear space, so a wall cannot count as an approach.
            Captured = ChaseGrid.Distance(Hunter, Target) <= 1;
        }

        private void Plan()
        {
            lastGoal = Target;
            long before = Stopwatch.GetTimestamp();
            bool found = search.Find(Hunter, Target, route);
            double duration = (Stopwatch.GetTimestamp() - before) * 1000.0 / Stopwatch.Frequency;
            routeIndex = 1;
            LastCost = found ? route.Count - 1 : -1;
            Searches++;
            Expanded += search.Expanded;
            Reused += search.Reused;
            TotalMs += duration;
            MaxMs = Math.Max(MaxMs, duration);
        }

        private static List<int> BuildTargetRoute(ChaseGrid grid, int scenario)
        {
            Vector3Int[] waypoints = Waypoints[scenario];
            Vector3Int current = waypoints[0];
            var cells = new List<int> { ChaseGrid.Id(current) };
            for (int i = 1; i < waypoints.Length; i++)
            {
                Vector3Int direction = waypoints[i] - current;
                if ((direction.x != 0 ? 1 : 0) + (direction.y != 0 ? 1 : 0) + (direction.z != 0 ? 1 : 0) != 1)
                    throw new InvalidOperationException("Target waypoints must differ on one axis.");
                direction = Cell(Math.Sign(direction.x), Math.Sign(direction.y), Math.Sign(direction.z));
                while (current != waypoints[i])
                {
                    current += direction;
                    int node = ChaseGrid.Id(current);
                    if (Array.IndexOf(grid.Neighbors[cells[cells.Count - 1]], node) < 0)
                        throw new InvalidOperationException($"Target scenario {scenario + 1} crosses an obstacle at {current}.");
                    cells.Add(node);
                }
            }
            return cells;
        }

        public static string RunMatrix(ChaseGrid grid, string directory)
        {
            Directory.CreateDirectory(directory);
            // Warm up each implementation and its allocations before timing.
            for (int mode = 0; mode < Algorithms.Length; mode++)
            {
                var warmup = new ChaseTrial(grid, 1, (ChaseAlgorithm)mode);
                while (!warmup.Finished) warmup.Advance();
            }

            string path = Path.Combine(directory, "chase-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".csv");
            using (var writer = new StreamWriter(path))
            {
                writer.WriteLine("scenario,algorithm,approached,seconds,searches,expanded,reused,travel_cells,max_hunter_y,total_search_ms,max_search_ms");
                for (int scenario = 0; scenario < Scenarios.Length; scenario++)
                {
                    for (int mode = 0; mode < Algorithms.Length; mode++)
                    {
                        var run = new ChaseTrial(grid, scenario, (ChaseAlgorithm)mode);
                        while (!run.Finished) run.Advance();
                        writer.WriteLine(FormattableString.Invariant(
                            $"{Scenarios[scenario]},{Algorithms[mode]},{run.Captured},{run.ElapsedSeconds:F2},{run.Searches},{run.Expanded},{run.Reused},{run.TravelCells},{run.MaxHunterHeight},{run.TotalMs:F6},{run.MaxMs:F6}"));
                    }
                }
            }
            return path;
        }

        private static Vector3Int Cell(int x, int y, int z) => new Vector3Int(x, y, z);
    }
}
