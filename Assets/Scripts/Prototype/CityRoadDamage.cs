using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JujutsuDuel.Prototype
{
    internal sealed class CityRoadDamage : IDisposable
    {
        // The streets around Block 8-8 run along both edges of a 100 m city block.
        private const int TilesPerSide = 5;
        private const float TileSize = 25f;
        private const byte Scored = 1;
        private const byte Crumbled = 2;
        private const int ShrineHits = 4;

        private readonly Transform streets;
        private readonly Material surface;
        private readonly List<StreetMesh> meshes = new List<StreetMesh>();
        private readonly MeshFilter[] rubble = new MeshFilter[TilesPerSide * TilesPerSide];
        private readonly MeshFilter[] scars = new MeshFilter[TilesPerSide * TilesPerSide];
        private readonly byte[] shrineExposure = new byte[TilesPerSide * TilesPerSide];
        private Material scarSurface;
        internal readonly byte[] State = new byte[TilesPerSide * TilesPerSide];

        internal CityRoadDamage(Transform streets, Material surface)
        {
            this.streets = streets;
            this.surface = surface;
        }

        internal bool Blast(Vector3 origin, float radius)
        {
            var next = (byte[])State.Clone();
            for (int i = 0; i < next.Length; i++)
            {
                if (!IsRoad(i) || next[i] == Crumbled) continue;
                Vector3 center = Center(i);
                if ((streets.TransformPoint(center) - origin).sqrMagnitude <= radius * radius)
                    next[i] = Crumbled;
            }
            return ApplyState(next);
        }

        internal bool Erode(Vector3 origin, float radius, Func<Vector3, bool> suppressed)
        {
            float radiusSquared = radius * radius;
            var next = (byte[])State.Clone();
            for (int i = 0; i < next.Length; i++)
            {
                if (!IsRoad(i) || next[i] == Crumbled) continue;
                Vector3 point = streets.TransformPoint(Center(i));
                if ((point - origin).sqrMagnitude >= radiusSquared || suppressed(point)) continue;
                next[i] = ++shrineExposure[i] >= ShrineHits ? Crumbled : Scored;
            }
            return ApplyState(next);
        }

        internal bool ApplyState(byte[] state)
        {
            if (state == null || state.Length != State.Length) return false;
            int changed = 0;
            int changedSurface = 0;
            for (int i = 0; i < state.Length; i++)
            {
                if (state[i] != 0 && (state[i] > Crumbled || !IsRoad(i))) return false;
                if (State[i] != state[i]) changed |= 1 << i;
                if ((State[i] == Crumbled) != (state[i] == Crumbled)) changedSurface |= 1 << i;
            }
            if (changed == 0) return false;
            Array.Copy(state, State, state.Length);

            if (changedSurface != 0)
            {
                if (meshes.Count == 0) FindMeshes();
                foreach (StreetMesh mesh in meshes)
                    if ((mesh.Tiles & changedSurface) != 0) mesh.Rebuild(State);
            }

            for (int i = 0; i < State.Length; i++)
            {
                if ((changed & (1 << i)) == 0) continue;
                if (State[i] == Crumbled && rubble[i] == null)
                {
                    var size = new Vector3(TileSize * .82f, .72f, TileSize * .82f);
                    rubble[i] = CityRubble.Create(streets, Center(i), size, i, surface);
                }
                if (State[i] == Scored && scars[i] == null) scars[i] = CreateScars(i);
                if (rubble[i] != null) rubble[i].gameObject.SetActive(State[i] == Crumbled);
                if (scars[i] != null) scars[i].gameObject.SetActive(State[i] == Scored);
            }
            return true;
        }

        internal void Restore()
        {
            Array.Clear(shrineExposure, 0, shrineExposure.Length);
            ApplyState(new byte[State.Length]);
        }

        private MeshFilter CreateScars(int tile)
        {
            if (scarSurface == null)
            {
                scarSurface = new Material(surface) { name = "Shrine road scar", color = new Color(.13f, .08f, .07f) };
            }

            const int slashCount = 5;
            var vertices = new List<Vector3>(slashCount * 4);
            var indices = new List<int>(slashCount * 6);
            var random = new System.Random(tile);
            Vector3 along = new Vector3(.86f, 0f, .51f);
            Vector3 across = new Vector3(-along.z, 0f, along.x);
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
            obj.transform.localPosition = Center(tile);
            var mesh = new Mesh { name = "Shrine road scars" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            var filter = obj.GetComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = scarSurface;
            return filter;
        }

        private void FindMeshes()
        {
            // Preserve the baked meshes. Only clone chunks containing tiles we can remove.
            var pilot = new Bounds(streets.TransformPoint(new Vector3(50f, 0f, 50f)),
                new Vector3(125f, 24f, 125f));
            foreach (Transform child in streets)
            {
                if (!child.name.StartsWith("Streets ", StringComparison.Ordinal)
                    || !child.TryGetComponent(out MeshFilter filter)
                    || !child.TryGetComponent(out MeshRenderer renderer)
                    || !renderer.bounds.Intersects(pilot) || filter.sharedMesh == null
                    || !filter.sharedMesh.isReadable) continue;

                var mesh = new StreetMesh(filter, streets);
                if (mesh.Tiles != 0) meshes.Add(mesh);
            }
        }

        private static bool IsRoad(int index)
        {
            int x = index % TilesPerSide, z = index / TilesPerSide;
            return x == 0 || z == 0 || x == TilesPerSide - 1 || z == TilesPerSide - 1;
        }

        private static Vector3 Center(int index) =>
            new Vector3((index % TilesPerSide) * TileSize, 0f, (index / TilesPerSide) * TileSize);

        public void Dispose()
        {
            foreach (StreetMesh mesh in meshes) mesh.Dispose();
            foreach (MeshFilter filter in rubble)
                if (filter != null) Object.Destroy(filter.sharedMesh);
            foreach (MeshFilter filter in scars)
                if (filter != null) Object.Destroy(filter.sharedMesh);
            if (scarSurface != null) Object.Destroy(scarSurface);
        }

        private sealed class StreetMesh : IDisposable
        {
            private readonly MeshFilter filter;
            private readonly Mesh original;
            private readonly int[] indices;
            private readonly int[] tileByTriangle;
            private readonly List<int> visible;
            private Mesh damaged;
            internal int Tiles { get; }

            internal StreetMesh(MeshFilter filter, Transform streets)
            {
                this.filter = filter;
                original = filter.sharedMesh;
                indices = original.triangles;
                tileByTriangle = new int[indices.Length / 3];
                visible = new List<int>(indices.Length);
                Vector3[] vertices = original.vertices;
                Matrix4x4 toStreets = streets.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                int tiles = 0;
                for (int triangle = 0, start = 0; start < indices.Length; triangle++, start += 3)
                {
                    Vector3 centroid = (vertices[indices[start]] + vertices[indices[start + 1]]
                        + vertices[indices[start + 2]]) / 3f;
                    Vector3 point = toStreets.MultiplyPoint3x4(centroid);
                    int x = Mathf.FloorToInt(point.x / TileSize + .5f);
                    int z = Mathf.FloorToInt(point.z / TileSize + .5f);
                    int tile = z * TilesPerSide + x;
                    if (x < 0 || x >= TilesPerSide || z < 0 || z >= TilesPerSide || !IsRoad(tile))
                        tile = -1;
                    tileByTriangle[triangle] = tile;
                    if (tile >= 0) tiles |= 1 << tile;
                }
                Tiles = tiles;
            }

            internal void Rebuild(byte[] state)
            {
                visible.Clear();
                for (int triangle = 0, start = 0; start < indices.Length; triangle++, start += 3)
                {
                    int tile = tileByTriangle[triangle];
                    if (tile >= 0 && state[tile] == Crumbled) continue;
                    visible.Add(indices[start]);
                    visible.Add(indices[start + 1]);
                    visible.Add(indices[start + 2]);
                }
                if (visible.Count == indices.Length)
                {
                    filter.sharedMesh = original;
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
