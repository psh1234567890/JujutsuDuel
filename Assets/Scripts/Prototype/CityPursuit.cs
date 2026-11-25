using System;
using System.Collections.Generic;
using JujutsuDuel.ChaseLab;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Prototype
{
    internal sealed class CityPursuit
    {
        private const float ReplanSeconds = .25f;
        private const float WaypointTolerance = .18f;
        private const float FlightClearance = .55f;
        private static GroundGrid city;
        private static Scene loadedScene;
        private static int loadedVersion;
        private readonly CharacterController body;
        private readonly List<int> path = new List<int>();
        private GroundGrid grid;
        private ChasePathSearch search;
        private int goal = -1, pathIndex;
        private float nextPlanAt;
        private bool loadedGrid;
        private int gridVersion;

        internal CityPursuit(CharacterController body) => this.body = body;

        internal Vector3 Direction(Vector3 target, float stopDistance, float stepDistance, out bool detouring)
        {
            Vector3 from = body.transform.position;
            target.y = from.y;
            Vector3 delta = target - from;
            detouring = !CanPass(from, target);
            if (!detouring)
            {
                path.Clear();
                goal = -1;
                return Advance(delta, stopDistance, stepDistance);
            }

            if (!loadedGrid || gridVersion != CityBreach.GeometryVersion)
            {
                grid = GridFor(body.gameObject.scene);
                loadedGrid = true;
                gridVersion = CityBreach.GeometryVersion;
                path.Clear();
                goal = -1;
                nextPlanAt = 0f;
                if (grid != null)
                    search = new ChasePathSearch(GroundGrid.Count, grid.Neighbors, GroundGrid.Distance,
                        ChaseAlgorithm.MovingTargetDStarLite);
            }
            if (grid == null) return Vector3.zero;

            int nextGoal = grid.Anchor(target);
            if (Time.time >= nextPlanAt && (nextGoal != goal || pathIndex >= path.Count))
            {
                nextPlanAt = Time.time + ReplanSeconds;
                goal = nextGoal;
                pathIndex = 0;
                int start = grid.Anchor(from, point => CanPass(from, point));
                if (start >= 0 && goal >= 0) search.Find(start, goal, path);
                else path.Clear();
            }

            for (int i = Mathf.Min(pathIndex + 4, path.Count - 1); i >= pathIndex; i--)
            {
                Vector3 waypoint = GroundGrid.Position(path[i]);
                waypoint.y = from.y;
                if (!CanPass(from, waypoint)) continue;
                pathIndex = i;
                Vector3 toWaypoint = waypoint - from;
                if (toWaypoint.sqrMagnitude <= WaypointTolerance * WaypointTolerance)
                {
                    pathIndex++;
                    return Vector3.zero;
                }
                return Advance(toWaypoint, 0f, stepDistance);
            }
            // Replan if collision or knockback invalidated the segment we were following.
            pathIndex = path.Count;
            return Vector3.zero;
        }

        internal bool TryFlightDetour(Vector3 target, out Vector3 waypoint)
        {
            Vector3 from = body.transform.position;
            waypoint = target;
            if (!Sweep(from, target, out RaycastHit obstruction)) return false;

            Bounds bounds = obstruction.collider.bounds;
            Vector3 scale = body.transform.lossyScale;
            float margin = body.radius * Mathf.Max(scale.x, scale.z) + FlightClearance;
            float edge = CityArena.HalfSize - margin;
            float bestDistance = float.PositiveInfinity;
            ConsiderFlightLane(from, target, 1, bounds.max.y + FlightClearance, CityArena.FlightCeiling,
                ref bestDistance, ref waypoint);
            ConsiderFlightLane(from, target, 0, bounds.min.x - margin, edge, ref bestDistance, ref waypoint);
            ConsiderFlightLane(from, target, 0, bounds.max.x + margin, edge, ref bestDistance, ref waypoint);
            ConsiderFlightLane(from, target, 2, bounds.min.z - margin, edge, ref bestDistance, ref waypoint);
            ConsiderFlightLane(from, target, 2, bounds.max.z + margin, edge, ref bestDistance, ref waypoint);
            if (float.IsPositiveInfinity(bestDistance))
            {
                // The horizontal city route can pass more than one obstruction.
                const float lookAhead = 2.5f;
                Vector3 bypass = Direction(target, 0f, lookAhead, out _) * lookAhead;
                waypoint = from + bypass;
                if (bypass.sqrMagnitude <= WaypointTolerance * WaypointTolerance)
                {
                    // The ground route can be blocked by a second building. Gain height
                    // in a clear column and evaluate the forward path again next tick.
                    float rise = Mathf.Min(lookAhead, CityArena.FlightCeiling - from.y);
                    Vector3 upper = from + Vector3.up * rise;
                    if (rise > WaypointTolerance && CanPass(from, upper)) waypoint = upper;
                }
            }
            return true;
        }

        private void ConsiderFlightLane(Vector3 from, Vector3 target, int axis, float lane, float limit,
            ref float bestDistance, ref Vector3 waypoint)
        {
            if (Mathf.Abs(lane) > limit) return;
            Vector3 entry = from, exit = target;
            entry[axis] = exit[axis] = lane;
            float distanceToEntry = Vector3.Distance(from, entry);
            float distance = distanceToEntry + Vector3.Distance(entry, exit) + Vector3.Distance(exit, target);
            if (distance >= bestDistance || !CanPass(from, entry) || !CanPass(entry, exit) || !CanPass(exit, target))
                return;

            bestDistance = distance;
            waypoint = distanceToEntry <= WaypointTolerance && CanPass(from, exit) ? exit : entry;
        }

        internal bool CanPass(Vector3 from, Vector3 to) => !Sweep(from, to, out _);

        private bool Sweep(Vector3 from, Vector3 to, out RaycastHit hit)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < .001f)
            {
                hit = default;
                return false;
            }

            Vector3 scale = body.transform.lossyScale;
            float lateralScale = Mathf.Max(scale.x, scale.z);
            float radius = Mathf.Max(.05f, (body.radius - body.skinWidth) * lateralScale);
            float halfSegment = Mathf.Max(0f, body.height * scale.y / 2f - body.radius * lateralScale);
            Vector3 center = from + body.transform.rotation * Vector3.Scale(body.center, scale);
            Vector3 ends = Vector3.up * halfSegment;
            return Physics.CapsuleCast(center - ends, center + ends, radius, delta / length,
                out hit, length, CityArena.GeometryMask, QueryTriggerInteraction.Ignore);
        }

        private static Vector3 Advance(Vector3 delta, float stopDistance, float stepDistance)
        {
            float length = delta.magnitude;
            if (length <= stopDistance) return Vector3.zero;
            return delta * (Mathf.Min(1f, (length - stopDistance) / Mathf.Max(.001f, stepDistance)) / length);
        }

        private static GroundGrid GridFor(Scene scene)
        {
            if (loadedScene == scene && loadedVersion == CityBreach.GeometryVersion) return city;
            loadedScene = scene;
            loadedVersion = CityBreach.GeometryVersion;
            city = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "City Structures") continue;
                city = new GroundGrid(root.GetComponentsInChildren<BoxCollider>());
                break;
            }
            return city;
        }

        // One ground graph per city geometry version. Capsule casts use the real fighter
        // dimensions while following the waypoints or leaving the route to go straight.
        private sealed class GroundGrid
        {
            private const float Spacing = 5f;
            private const float Clearance = 1.15f + Spacing * .5f;
            private const float Origin = -CityArena.HalfSize + Spacing;
            private const int Width = (int)(CityArena.Size / Spacing) - 1;
            internal const int Count = Width * Width;
            private readonly bool[] blocked = new bool[Count];
            private readonly int[][] adjacency = new int[Count][];

            internal GroundGrid(IEnumerable<BoxCollider> buildings)
            {
                foreach (BoxCollider building in buildings)
                {
                    if (!building.enabled) continue;
                    Bounds box = building.bounds;
                    if (box.min.y >= 3.25f) continue;
                    int left = Mathf.Max(0, Mathf.CeilToInt((box.min.x - Clearance - Origin) / Spacing));
                    int right = Mathf.Min(Width - 1, Mathf.FloorToInt((box.max.x + Clearance - Origin) / Spacing));
                    int back = Mathf.Max(0, Mathf.CeilToInt((box.min.z - Clearance - Origin) / Spacing));
                    int front = Mathf.Min(Width - 1, Mathf.FloorToInt((box.max.z + Clearance - Origin) / Spacing));
                    for (int z = back; z <= front; z++)
                        for (int x = left; x <= right; x++) blocked[z * Width + x] = true;
                }
            }

            internal static Vector3 Position(int node) =>
                new Vector3(Origin + (node % Width) * Spacing, 0f, Origin + (node / Width) * Spacing);

            internal static int Distance(int a, int b) =>
                Mathf.Abs(a % Width - b % Width) + Mathf.Abs(a / Width - b / Width);

            internal int[] Neighbors(int node)
            {
                if (adjacency[node] != null) return adjacency[node];
                int x = node % Width;
                int z = node / Width;
                var links = new List<int>(4);
                if (x > 0 && !blocked[node - 1]) links.Add(node - 1);
                if (x < Width - 1 && !blocked[node + 1]) links.Add(node + 1);
                if (z > 0 && !blocked[node - Width]) links.Add(node - Width);
                if (z < Width - 1 && !blocked[node + Width]) links.Add(node + Width);
                return adjacency[node] = links.ToArray();
            }

            internal int Anchor(Vector3 point, Func<Vector3, bool> accessible = null)
            {
                int column = Mathf.Clamp(Mathf.RoundToInt((point.x - Origin) / Spacing), 0, Width - 1);
                int row = Mathf.Clamp(Mathf.RoundToInt((point.z - Origin) / Spacing), 0, Width - 1);
                for (int ring = 0; ring <= 8; ring++)
                {
                    int best = -1;
                    float gap = float.PositiveInfinity;
                    for (int z = Mathf.Max(0, row - ring); z <= Mathf.Min(Width - 1, row + ring); z++)
                    for (int x = Mathf.Max(0, column - ring); x <= Mathf.Min(Width - 1, column + ring); x++)
                    {
                        if (Mathf.Max(Mathf.Abs(x - column), Mathf.Abs(z - row)) != ring) continue;
                        int node = z * Width + x;
                        if (blocked[node]) continue;
                        Vector3 candidate = Position(node);
                        candidate.y = point.y;
                        float distance = (candidate - point).sqrMagnitude;
                        if (distance >= gap || (accessible != null && !accessible(candidate))) continue;
                        gap = distance;
                        best = node;
                    }
                    if (best >= 0) return best;
                }
                return -1;
            }
        }
    }
}
