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
        public const int Width = 24;
        public const int Height = 7;
        public const int Depth = 20;
        public const int Count = Width * Height * Depth;
        public const float FootOffset = 0.03f;

        public static readonly Bounds[] Obstacles =
        {
            new Bounds(new Vector3(11.5f, 1.35f, 9.5f), new Vector3(1f, 2.7f, 10f)),
            new Bounds(new Vector3(18.5f, 4.7f, 10f), new Vector3(5f, 1f, 6f))
        };

        private static readonly Vector3Int[] Directions =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.forward, Vector3Int.back,
            Vector3Int.up, Vector3Int.down
        };

        public readonly int[][] Neighbors = new int[Count][];

        public ChaseGrid(float bodyRadius, float bodyHeight)
        {
            var open = new bool[Count];
            for (int id = 0; id < Count; id++)
            {
                Vector3Int cell = Cell(id);
                open[id] = cell.x >= 1 && cell.x < Width - 1 && cell.z >= 1 && cell.z < Depth - 1
                    && HasClearance(cell, bodyRadius, bodyHeight);
            }

            for (int id = 0; id < Count; id++)
            {
                var adjacent = new List<int>(6);
                if (open[id])
                {
                    Vector3Int cell = Cell(id);
                    foreach (Vector3Int direction in Directions)
                    {
                        Vector3Int other = cell + direction;
                        if (other.x < 0 || other.x >= Width || other.y < 0 || other.y >= Height
                            || other.z < 0 || other.z >= Depth) continue;
                        int neighbor = Id(other);
                        if (open[neighbor]) adjacent.Add(neighbor);
                    }
                }
                Neighbors[id] = adjacent.ToArray();
            }
        }

        private static bool HasClearance(Vector3 foot, float radius, float height)
        {
            foreach (Bounds box in Obstacles)
            {
                if (foot.x + radius > box.min.x && foot.x - radius < box.max.x
                    && foot.z + radius > box.min.z && foot.z - radius < box.max.z
                    && foot.y + FootOffset + height > box.min.y && foot.y + FootOffset < box.max.y)
                    return false;
            }
            return true;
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
        private readonly ChaseGrid grid;
        private readonly ChaseAlgorithm algorithm;
        private readonly int[] rhs = new int[ChaseGrid.Count];
        private readonly int[] parent = new int[ChaseGrid.Count];
        private readonly bool[] settled = new bool[ChaseGrid.Count];
        private readonly bool[] retained = new bool[ChaseGrid.Count];
        private readonly List<int> subtree = new List<int>();
        private readonly List<QueueEntry> heap = new List<QueueEntry>();
        private int goal;

        public int Expanded { get; private set; }
        public int Reused { get; private set; }

        public ChasePathSearch(ChaseGrid grid, ChaseAlgorithm algorithm)
        {
            this.grid = grid;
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
                foreach (int next in grid.Neighbors[node])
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
            foreach (int neighbor in grid.Neighbors[node])
            {
                if (settled[neighbor] || cost >= rhs[neighbor]) continue;
                rhs[neighbor] = cost;
                parent[neighbor] = node;
                Enqueue(neighbor);
            }
        }

        private void Enqueue(int node)
        {
            int heuristic = algorithm == ChaseAlgorithm.Dijkstra ? 0 : ChaseGrid.Distance(node, goal);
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
