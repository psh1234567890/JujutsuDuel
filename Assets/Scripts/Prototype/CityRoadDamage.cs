using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JujutsuDuel.Prototype
{
    internal sealed class CityRoadDamage : IDisposable
    {
        private const float TileSize = CityArena.RoadTileSize;
        private const int Border = (int)(CityArena.HalfSize / TileSize);
        private const int TilesPerSide = Border * 2 + 1;
        private const int ChunkWidth = CityArena.RoadTilesPerChunk;
        private const int ChunksPerSide = (TilesPerSide + ChunkWidth - 1) / ChunkWidth;
        private const int TilesPerChunk = ChunkWidth * ChunkWidth;
        private const byte Scored = 1;
        private const byte Crumbled = 2;
        private const int ShrineHits = 4;
        private static readonly byte[] Intact = new byte[TilesPerChunk];

        private readonly Transform streets;
        private readonly Material surface;
        private readonly StreetChunk[] chunks = new StreetChunk[ChunksPerSide * ChunksPerSide];
        private readonly MeshFilter[] rubble = new MeshFilter[TilesPerSide * TilesPerSide];
        private readonly MeshFilter[] scars = new MeshFilter[TilesPerSide * TilesPerSide];
        private Material scarSurface;

        internal event Action<int> Changed;

        internal CityRoadDamage(Transform streets, Material surface)
        {
            this.streets = streets;
            this.surface = surface;
            foreach (Transform child in streets)
            {
                if (!child.name.StartsWith("Streets ", StringComparison.Ordinal)
                    || !child.TryGetComponent(out MeshFilter filter)
                    || !child.TryGetComponent(out MeshRenderer renderer)
                    || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;

                int x = Mathf.RoundToInt((child.localPosition.x / TileSize + Border) / ChunkWidth);
                int z = Mathf.RoundToInt((child.localPosition.z / TileSize + Border) / ChunkWidth);
                if (x < 0 || x >= ChunksPerSide || z < 0 || z >= ChunksPerSide) continue;
                Bounds bounds = renderer.bounds;
                Vector3 ground = bounds.center;
                ground.y = streets.position.y;
                bounds.Encapsulate(ground);
                chunks[z * ChunksPerSide + x] = new StreetChunk(x, z, filter, bounds);
            }
        }

        internal byte[] State(int id) => id >= 0 && id < chunks.Length ? chunks[id]?.State : null;

        // A null suppression check means an instantaneous Purple blast.
        internal void Damage(Vector3 origin, float radius, Func<Vector3, bool> suppressed = null)
        {
            float radiusSquared = radius * radius;
            for (int id = 0; id < chunks.Length; id++)
            {
                StreetChunk chunk = chunks[id];
                if (chunk == null || chunk.Bounds.SqrDistance(origin) > radiusSquared) continue;
                byte[] next = null;
                for (int i = 0; i < TilesPerChunk; i++)
                {
                    if (chunk.State[i] == Crumbled || !chunk.IsRoadAt(i)) continue;
                    chunk.Tile(i, out int x, out int z);
                    Vector3 point = streets.TransformPoint(Center(x, z));
                    if ((point - origin).sqrMagnitude > radiusSquared || (suppressed != null && suppressed(point)))
                        continue;

                    byte stage = suppressed == null || ++chunk.Exposure[i] >= ShrineHits ? Crumbled : Scored;
                    if (stage == chunk.State[i]) continue;
                    next ??= (byte[])chunk.State.Clone();
                    next[i] = stage;
                }
                if (next != null && ApplyState(id, next)) Changed?.Invoke(id);
            }
        }

        internal bool ApplyState(int id, byte[] state)
        {
            if (State(id) == null || state == null || state.Length != TilesPerChunk) return false;
            StreetChunk chunk = chunks[id];
            for (int i = 0; i < state.Length; i++)
                if (state[i] != 0 && (state[i] > Crumbled || !chunk.IsRoadAt(i))) return false;

            bool changed = false, surfaceChanged = false;
            for (int i = 0; i < state.Length; i++)
            {
                byte stage = state[i], before = chunk.State[i];
                if (stage == before) continue;
                changed = true;
                surfaceChanged |= stage == Crumbled || before == Crumbled;
                chunk.State[i] = stage;
                chunk.Tile(i, out int x, out int z);
                UpdateVisual(x, z, stage);
            }
            if (surfaceChanged) chunk.Rebuild(streets);
            return changed;
        }

        internal void Restore()
        {
            for (int id = 0; id < chunks.Length; id++)
            {
                StreetChunk chunk = chunks[id];
                if (chunk == null) continue;
                Array.Clear(chunk.Exposure, 0, chunk.Exposure.Length);
                ApplyState(id, Intact);
            }
        }

        private void UpdateVisual(int x, int z, byte stage)
        {
            int tile = z * TilesPerSide + x;
            Vector3 center = Center(x, z);
            if (stage == Crumbled && rubble[tile] == null)
            {
                var size = new Vector3(TileSize * EdgeScale(x) * .82f, .72f, TileSize * EdgeScale(z) * .82f);
                rubble[tile] = CityRubble.Create(streets, center, size, tile, surface);
            }
            if (stage == Scored && scars[tile] == null) scars[tile] = CreateScars(tile, center, x, z);
            if (stage == 0)
            {
                ReleaseVisual(ref rubble[tile]);
                ReleaseVisual(ref scars[tile]);
                return;
            }
            if (rubble[tile] != null) rubble[tile].gameObject.SetActive(stage == Crumbled);
            if (scars[tile] != null) scars[tile].gameObject.SetActive(stage == Scored);
        }

        private MeshFilter CreateScars(int tile, Vector3 position, int x, int z)
        {
            if (scarSurface == null)
                scarSurface = new Material(surface) { name = "Shrine road scar", color = new Color(.13f, .08f, .07f) };

            const int slashCount = 5;
            var vertices = new List<Vector3>(slashCount * 4);
            var indices = new List<int>(slashCount * 6);
            var random = new System.Random(tile);
            var along = new Vector3(.86f, 0f, .51f);
            var across = new Vector3(-along.z, 0f, along.x);
            for (int i = 0; i < slashCount; i++)
            {
                var center = new Vector3((float)random.NextDouble() * 6f - 3f, .075f, (i - 2) * 2.6f);
                float length = 3.5f + (float)random.NextDouble() * 3.5f;
                int start = vertices.Count;
                vertices.Add(center - along * length);
                vertices.Add(center + across * .17f);
                vertices.Add(center + along * length);
                vertices.Add(center - across * .13f);
                indices.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }

            var obj = new GameObject("Shrine road scars", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(streets, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = new Vector3(EdgeScale(x), 1f, EdgeScale(z));
            var mesh = new Mesh { name = "Shrine road scars" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            var filter = obj.GetComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = scarSurface;
            return filter;
        }

        private static bool IsRoad(int x, int z) => x >= 0 && x < TilesPerSide && z >= 0 && z < TilesPerSide
            && ((x - Border) % CityArena.RoadTilesPerBlock == 0 || (z - Border) % CityArena.RoadTilesPerBlock == 0);

        private static float EdgeScale(int axis) => axis == 0 || axis == TilesPerSide - 1 ? .5f : 1f;

        private static float Center(int axis) => (axis - Border) * TileSize
            - Mathf.Sign(axis - Border) * (1f - EdgeScale(axis)) * TileSize * .5f;

        private static Vector3 Center(int x, int z) => new Vector3(Center(x), 0f, Center(z));

        private static void ReleaseVisual(ref MeshFilter filter)
        {
            if (filter == null) return;
            filter.gameObject.SetActive(false);
            Object.Destroy(filter.sharedMesh);
            Object.Destroy(filter.gameObject);
            filter = null;
        }

        public void Dispose()
        {
            foreach (StreetChunk chunk in chunks) chunk?.Dispose();
            foreach (MeshFilter filter in rubble)
                if (filter != null) Object.Destroy(filter.sharedMesh);
            foreach (MeshFilter filter in scars)
                if (filter != null) Object.Destroy(filter.sharedMesh);
            if (scarSurface != null) Object.Destroy(scarSurface);
        }

        private sealed class StreetChunk : IDisposable
        {
            private readonly MeshFilter filter;
            private readonly Mesh original;
            private readonly int minX, minZ, maxX, maxZ;
            private int[] indices, tileByTriangle;
            private List<int> visible;
            private Mesh damaged;
            internal readonly Bounds Bounds;
            internal readonly byte[] State = new byte[TilesPerChunk];
            internal readonly byte[] Exposure = new byte[TilesPerChunk];

            internal StreetChunk(int x, int z, MeshFilter filter, Bounds bounds)
            {
                this.filter = filter;
                original = filter.sharedMesh;
                Bounds = bounds;
                minX = x * ChunkWidth;
                minZ = z * ChunkWidth;
                maxX = Mathf.Min(TilesPerSide - 1, minX + ChunkWidth - 1);
                maxZ = Mathf.Min(TilesPerSide - 1, minZ + ChunkWidth - 1);
            }

            internal void Tile(int index, out int x, out int z)
            {
                x = minX + index % ChunkWidth;
                z = minZ + index / ChunkWidth;
            }

            internal bool IsRoadAt(int index)
            {
                Tile(index, out int x, out int z);
                return IsRoad(x, z);
            }

            private void PrepareTriangles(Transform streets)
            {
                indices = original.triangles;
                tileByTriangle = new int[indices.Length / 3];
                visible = new List<int>(indices.Length);
                Vector3[] vertices = original.vertices;
                Matrix4x4 toStreets = streets.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int triangle = 0, start = 0; start < indices.Length; triangle++, start += 3)
                {
                    Vector3 centroid = (vertices[indices[start]] + vertices[indices[start + 1]]
                        + vertices[indices[start + 2]]) / 3f;
                    tileByTriangle[triangle] = FindTile(toStreets.MultiplyPoint3x4(centroid));
                }
            }

            private int FindTile(Vector3 point)
            {
                int x = Mathf.Clamp(Mathf.FloorToInt(point.x / TileSize + Border + .5f), minX, maxX);
                int z = Mathf.Clamp(Mathf.FloorToInt(point.z / TileSize + Border + .5f), minZ, maxZ);
                if (IsRoad(x, z)) return (z - minZ) * ChunkWidth + x - minX;

                // A road side face can sit exactly on a boundary with a lot.
                for (int row = Mathf.Max(minZ, z - 1); row <= Mathf.Min(maxZ, z + 1); row++)
                for (int column = Mathf.Max(minX, x - 1); column <= Mathf.Min(maxX, x + 1); column++)
                {
                    if (IsRoad(column, row) && Mathf.Abs(Center(column) - point.x) <= TileSize * .501f
                        && Mathf.Abs(Center(row) - point.z) <= TileSize * .501f)
                        return (row - minZ) * ChunkWidth + column - minX;
                }
                return -1;
            }

            internal void Rebuild(Transform streets)
            {
                if (indices == null) PrepareTriangles(streets);
                visible.Clear();
                for (int triangle = 0, start = 0; start < indices.Length; triangle++, start += 3)
                {
                    int tile = tileByTriangle[triangle];
                    if (tile >= 0 && State[tile] == Crumbled) continue;
                    visible.Add(indices[start]);
                    visible.Add(indices[start + 1]);
                    visible.Add(indices[start + 2]);
                }
                if (visible.Count == indices.Length)
                {
                    Dispose();
                    return;
                }
                if (damaged == null)
                {
                    damaged = Object.Instantiate(original);
                    damaged.name = original.name + " (damaged)";
                }
                damaged.SetTriangles(visible, 0, false);
                filter.sharedMesh = damaged;
            }

            public void Dispose()
            {
                if (filter != null) filter.sharedMesh = original;
                if (damaged != null) Object.Destroy(damaged);
                damaged = null;
            }
        }
    }

    internal static class CityRubble
    {
        internal static MeshFilter Create(Transform parent, Vector3 center, Vector3 size, int seed, Material material)
        {
            const int fragmentCount = 24;
            var vertices = new List<Vector3>(fragmentCount * 12);
            var triangles = new int[fragmentCount * 12];
            var random = new System.Random(seed);
            for (int i = 0; i < fragmentCount; i++)
            {
                float x = ((float)random.NextDouble() - .5f) * size.x * .86f;
                float z = ((float)random.NextDouble() - .5f) * size.z * .86f;
                float halfWidth = size.x * (.012f + .045f * (float)random.NextDouble());
                float halfDepth = size.z * (.012f + .045f * (float)random.NextDouble());
                float height = size.y * (.16f + .84f * (float)random.NextDouble());
                var a = new Vector3(x - halfWidth, .006f, z - halfDepth);
                var b = new Vector3(x - halfWidth, .006f, z + halfDepth);
                var c = new Vector3(x + halfWidth, .006f, z + halfDepth);
                var d = new Vector3(x + halfWidth, .006f, z - halfDepth);
                var top = new Vector3(x + halfWidth * .35f, height, z - halfDepth * .2f);
                vertices.AddRange(new[] { a, b, top, b, c, top, c, d, top, d, a, top });
            }
            for (int i = 0; i < triangles.Length; i++) triangles[i] = i;

            var rubble = new GameObject("Blast rubble", typeof(MeshFilter), typeof(MeshRenderer));
            rubble.transform.SetParent(parent, false);
            rubble.transform.localPosition = center;
            var mesh = new Mesh { name = "Blast rubble" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            var filter = rubble.GetComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            rubble.GetComponent<MeshRenderer>().sharedMaterial = material;
            return filter;
        }
    }
}
