using System;
using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.ChaseLab
{
    public enum ChaseAlgorithm
    {
        Dijkstra,
        AStar,
        MovingTargetDStarLite
    }

    // The integer coordinates describe the foot position of the moving agent.
    public sealed class ChaseGrid
    {
        public const int Width = 36;
        public const int Height = 11;
        public const int Depth = 28;
        public const int Count = Width * Height * Depth;
        public const float FootOffset = 0.03f;

        private static readonly Vector3Int[] Directions =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.forward, Vector3Int.back,
            Vector3Int.up, Vector3Int.down
        };

        public readonly int[][] Neighbors = new int[Count][];
        private readonly Bounds[] blocked;
        private readonly bool[] open = new bool[Count];

        public ChaseGrid(ChaseArena arena, float bodyRadius, float bodyHeight)
        {
            blocked = new Bounds[arena.Obstacles.Length];
            for (int i = 0; i < blocked.Length; i++)
            {
                // Sweep a conservative body box by expanding obstacles around the foot point.
                const float margin = 0.01f;
                Bounds box = arena.Obstacles[i];
                blocked[i].SetMinMax(
                    box.min - new Vector3(bodyRadius + margin, bodyHeight + margin, bodyRadius + margin),
                    box.max + new Vector3(bodyRadius + margin, margin, bodyRadius + margin));
            }

            for (int id = 0; id < Count; id++)
            {
                Vector3Int cell = Cell(id);
                Vector3 position = Position(id);
                open[id] = cell.x >= 1 && cell.x < Width - 1 && cell.z >= 1 && cell.z < Depth - 1
                    && CanTraverse(position, position);
            }

            for (int id = 0; id < Count; id++)
            {
                if (!open[id])
                {
                    Neighbors[id] = Array.Empty<int>();
                    continue;
                }

                var adjacent = new List<int>(6);
                Vector3Int cell = Cell(id);
                foreach (Vector3Int direction in Directions)
                {
                    Vector3Int other = cell + direction;
                    if (other.x < 0 || other.x >= Width || other.y < 0 || other.y >= Height
                        || other.z < 0 || other.z >= Depth) continue;
                    int neighbor = Id(other);
                    if (open[neighbor] && CanTraverse(Position(id), Position(neighbor))) adjacent.Add(neighbor);
                }
                Neighbors[id] = adjacent.ToArray();
            }
        }

        public bool CanTraverse(Vector3 from, Vector3 to)
        {
            if (blocked.Length == 0) return true;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            var ray = new Ray(from, delta);
            foreach (Bounds box in blocked)
            {
                if (box.Contains(from) || box.Contains(to)) return false;
                if (distance > 0f && box.IntersectRay(ray, out float hit) && hit <= distance) return false;
            }
            return true;
        }

        public int Anchor(Vector3 position)
        {
            Vector3Int center = Vector3Int.RoundToInt(position - Vector3.up * FootOffset);
            float bestDistance = float.PositiveInfinity;
            int best = -1;
            for (int y = Math.Max(0, center.y - 1); y <= Math.Min(Height - 1, center.y + 1); y++)
            for (int z = Math.Max(1, center.z - 1); z <= Math.Min(Depth - 2, center.z + 1); z++)
            for (int x = Math.Max(1, center.x - 1); x <= Math.Min(Width - 2, center.x + 1); x++)
                Check(Id(new Vector3Int(x, y, z)));
            if (best >= 0) return best;

            for (int id = 0; id < Count; id++) Check(id);
            if (best < 0) throw new InvalidOperationException("No visible route anchor for the hunter.");
            return best;

            void Check(int id)
            {
                if (Neighbors[id].Length == 0) return;
                Vector3 point = Position(id);
                float distance = (point - position).sqrMagnitude;
                if (distance >= bestDistance || !CanTraverse(position, point)) return;
                bestDistance = distance;
                best = id;
            }
        }

        public static int Id(Vector3Int cell) => (cell.y * Depth + cell.z) * Width + cell.x;
        public static Vector3Int Cell(int id) => new Vector3Int(id % Width, id / (Width * Depth), (id / Width) % Depth);
        public static Vector3 Position(int id) => (Vector3)Cell(id) + Vector3.up * FootOffset;

        public static int Distance(int first, int second)
        {
            Vector3Int delta = Cell(first) - Cell(second);
            return Math.Abs(delta.x) + Math.Abs(delta.y) + Math.Abs(delta.z);
        }
    }

    public sealed class ChasePathSearch
    {
        private readonly Func<int, int[]> neighbors;
        private readonly Func<int, int, int> heuristic;
        private readonly ChaseAlgorithm algorithm;
        private readonly int[] rhs;
        private readonly int[] parent;
        private readonly bool[] settled;
        private readonly bool[] retained;
        private readonly List<int> subtree = new List<int>();
        private readonly List<QueueEntry> heap = new List<QueueEntry>();
        private int goal;

        public int Expanded { get; private set; }
        public int Reused { get; private set; }

        public ChasePathSearch(ChaseGrid grid, ChaseAlgorithm algorithm)
            : this(ChaseGrid.Count, node => grid.Neighbors[node], ChaseGrid.Distance, algorithm) { }

        internal ChasePathSearch(int count, Func<int, int[]> neighbors, Func<int, int, int> heuristic,
            ChaseAlgorithm algorithm)
        {
            this.neighbors = neighbors;
            this.heuristic = heuristic;
            rhs = new int[count];
            parent = new int[count];
            settled = new bool[count];
            retained = new bool[count];
            this.algorithm = algorithm;
            Array.Fill(rhs, int.MaxValue);
            Array.Fill(parent, -1);
        }

        public bool Find(int start, int target, List<int> path)
        {
            goal = target;
            Expanded = 0;
            Reused = 0;
            path.Clear();
            heap.Clear();

            if (algorithm == ChaseAlgorithm.MovingTargetDStarLite && settled[start])
            {
                Reroot(start);
            }
            else
            {
                Array.Clear(settled, 0, settled.Length);
                Array.Fill(rhs, int.MaxValue);
                Array.Fill(parent, -1);
                rhs[start] = 0;
                Enqueue(start);
            }

            while (!settled[goal] && heap.Count > 0)
            {
                QueueEntry next = Pop();
                if (settled[next.Node] || next.Cost != rhs[next.Node]) continue;
                settled[next.Node] = true;
                Expanded++;
                // Keep a valid frontier even when this expanded node is the current goal.
                RelaxNeighbors(next.Node);
            }

            if (!settled[goal]) return false;
            for (int node = goal; node != -1; node = parent[node])
                path.Add(node);
            path.Reverse();
            return true;
        }

        // Static positive-cost specialization of MT-D* Lite's OptimizedDeletion
        // (Sun, Yeoh and Koenig, AAMAS 2010). A settled node has g = rhs, and an
        // unsettled node has g = infinity. Retain the settled subtree rooted at
        // the hunter, normalize its costs and rebuild OPEN from its boundary
        // with the current goal's heuristic. Edges never change in this lab.
        private void Reroot(int start)
        {
            int offset = rhs[start];
            subtree.Clear();
            subtree.Add(start);
            retained[start] = true;
            for (int i = 0; i < subtree.Count; i++)
            {
                int node = subtree[i];
                foreach (int next in neighbors(node))
                {
                    if (settled[next] && !retained[next] && parent[next] == node)
                    {
                        retained[next] = true;
                        subtree.Add(next);
                    }
                }
            }

            for (int node = 0; node < rhs.Length; node++)
            {
                settled[node] = retained[node];
                rhs[node] = retained[node] ? rhs[node] - offset : int.MaxValue;
                if (!retained[node]) parent[node] = -1;
                retained[node] = false;
            }
            parent[start] = -1;
            Reused = subtree.Count;
            foreach (int node in subtree)
                RelaxNeighbors(node);
        }

        private void RelaxNeighbors(int node)
        {
            int cost = rhs[node] + 1;
            foreach (int neighbor in neighbors(node))
            {
                if (settled[neighbor] || cost >= rhs[neighbor]) continue;
                rhs[neighbor] = cost;
                parent[neighbor] = node;
                Enqueue(neighbor);
            }
        }

        private void Enqueue(int node)
        {
            int heuristic = algorithm == ChaseAlgorithm.Dijkstra ? 0 : this.heuristic(node, goal);
            var item = new QueueEntry(node, rhs[node], rhs[node] + heuristic);
            int index = heap.Count;
            heap.Add(item);
            while (index > 0)
            {
                int previous = (index - 1) / 2;
                if (!item.Before(heap[previous])) break;
                heap[index] = heap[previous];
                index = previous;
            }
            heap[index] = item;
        }

        private QueueEntry Pop()
        {
            QueueEntry result = heap[0];
            int length = heap.Count - 1;
            QueueEntry last = heap[length];
            heap.RemoveAt(length);
            if (length == 0) return result;
            int index = 0;
            while (2 * index + 1 < length)
            {
                int child = 2 * index + 1;
                if (child + 1 < length && heap[child + 1].Before(heap[child])) child++;
                if (!heap[child].Before(last)) break;
                heap[index] = heap[child];
                index = child;
            }
            heap[index] = last;
            return result;
        }

        private readonly struct QueueEntry
        {
            public readonly int Node;
            public readonly int Cost;
            private readonly int priority;

            public QueueEntry(int node, int cost, int priority)
            {
                Node = node;
                Cost = cost;
                this.priority = priority;
            }

            public bool Before(QueueEntry other)
            {
                if (priority != other.priority) return priority < other.priority;
                if (Cost != other.Cost) return Cost < other.Cost;
                return Node < other.Node;
            }
        }
    }
}
