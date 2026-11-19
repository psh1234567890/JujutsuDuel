using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    internal sealed class CityBreach : MonoBehaviour
    {
        internal const float PurpleRange = 288f;
        internal const float BlastRadius = 60f;
        private const float TunnelRadius = 2.25f;
        private const float SectionSize = 1.6f;
        private const float PlaneTolerance = .00001f;
        private const float PursuitRefreshInterval = .25f;

        private readonly List<Building> buildings = new List<Building>();
        private readonly Dictionary<Transform, int> buildingIds = new Dictionary<Transform, int>();
        private readonly SortedSet<int> changedEntries = new SortedSet<int>();
        private readonly SortedDictionary<int, bool> pendingRebuilds = new SortedDictionary<int, bool>();
        private bool pursuitRefreshPending;
        private float nextPursuitRefresh;
        private Material cutSurface;
        private CityRoadDamage roads;
        private static Scene cachedScene;
        private static CityBreach cached;

        internal static int GeometryVersion { get; private set; }
        internal event Action<int> Changed;
        internal IEnumerable<int> ChangedEntries => changedEntries;

        internal static CityBreach ForScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            if (cachedScene == scene && cached != null) return cached;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "City Structures") continue;
                Transform lots = root.transform.Find("Buildings and plazas");
                if (lots == null) return null;
                cachedScene = scene;
                if (!root.TryGetComponent(out cached))
                {
                    cached = root.AddComponent<CityBreach>();
                    cached.Prepare(lots, root.transform.Find("Roads and street fixtures"));
                }
                return cached;
            }
            return null;
        }

        private void Prepare(Transform lots, Transform streets)
        {
            foreach (Transform block in lots)
            foreach (Transform lot in block)
            {
                if (!lot.TryGetComponent(out BoxCollider box)) continue;
                MeshFilter facade = lot.Find("Facade")?.GetComponent<MeshFilter>();
                if (facade == null || facade.sharedMesh == null || !facade.sharedMesh.isReadable)
                {
                    Debug.LogError("City destruction needs a readable facade for " + lot.name, lot);
                    continue;
                }
                buildingIds.Add(lot, buildings.Count);
                buildings.Add(new Building(box, facade));
            }
            if (buildings.Count == 0) return;
            cutSurface = new Material(buildings[0].OriginalMaterial) { name = "Exposed concrete" };
            cutSurface.mainTexture = Texture2D.whiteTexture;
            cutSurface.color = new Color(.43f, .39f, .36f);
            cutSurface.SetFloat("_Smoothness", .04f);
            if (streets != null)
            {
                roads = new CityRoadDamage(streets, cutSurface);
                roads.Changed += id => RecordChange(buildings.Count + id);
            }
        }

        internal bool TryCut(Collider target, Vector3 origin, Vector3 direction, float remaining)
        {
            if (remaining < .001f || !buildingIds.TryGetValue(target.transform, out int id)) return false;
            Building building = buildings[id];
            bool cut = building.Cut(origin, origin + direction * remaining);
            if (!pendingRebuilds.Remove(id) && !cut) return false;
            Rebuild(building);
            RecordChange(id);
            return true;
        }

        internal void Blast(Vector3 origin)
        {
            bool changed = false;
            for (int i = 0; i < buildings.Count; i++)
            {
                Building building = buildings[i];
                if (!building.Collapse(origin, BlastRadius, pendingRebuilds.ContainsKey(i))) continue;
                pendingRebuilds.Remove(i);
                building.Rebuild(cutSurface);
                RecordChange(i);
                changed = true;
            }
            if (changed)
            {
                GeometryVersion++;
                Physics.SyncTransforms();
            }
            roads?.Damage(origin, BlastRadius);
        }

        internal void Erode(Vector3 origin, float radius, Func<Vector3, bool> suppressed)
        {
            for (int i = 0; i < buildings.Count; i++)
                if (buildings[i].Erode(origin, radius, suppressed)) pendingRebuilds[i] = true;
            roads?.Damage(origin, radius, suppressed);
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;

            // Large Shrine ticks can cut dozens of facades. Remesh one per frame on each peer.
            if (pendingRebuilds.Count != 0)
            {
                KeyValuePair<int, bool> next = pendingRebuilds.First();
                pendingRebuilds.Remove(next.Key);
                buildings[next.Key].Rebuild(cutSurface);
                Physics.SyncTransforms();
                pursuitRefreshPending = true;
                if (next.Value) RecordChange(next.Key);
                else changedEntries.Add(next.Key);
            }
            if (pursuitRefreshPending && (pendingRebuilds.Count == 0 || Time.unscaledTime >= nextPursuitRefresh))
            {
                GeometryVersion++;
                pursuitRefreshPending = false;
                nextPursuitRefresh = Time.unscaledTime + PursuitRefreshInterval;
            }
        }

        private void RecordChange(int id)
        {
            changedEntries.Add(id);
            Changed?.Invoke(id);
        }

        internal byte[] State(int id) => id < 0 ? null
            : id < buildings.Count ? buildings[id].State : roads?.State(id - buildings.Count);

        internal bool AcceptsState(int id, int length)
        {
            if (id < 0) return false;
            if (id < buildings.Count) return length == 0 || length == buildings[id].MaskSize;
            return length == roads?.State(id - buildings.Count)?.Length;
        }

        internal void ApplyState(int id, byte[] state)
        {
            if (!AcceptsState(id, state.Length)) return;
            if (id >= buildings.Count)
            {
                if (roads.ApplyState(id - buildings.Count, state)) changedEntries.Add(id);
                return;
            }

            Building building = buildings[id];
            if (!building.ApplyState(state)) return;
            pendingRebuilds[id] = false;
        }

        internal void Restore()
        {
            changedEntries.Clear();
            pendingRebuilds.Clear();
            pursuitRefreshPending = false;
            nextPursuitRefresh = 0f;
            roads?.Restore();
            bool changed = false;
            foreach (Building building in buildings)
                if (building.Restore()) changed = true;
            if (!changed) return;
            GeometryVersion++;
            Physics.SyncTransforms();
        }

        private void Rebuild(Building building)
        {
            building.Rebuild(cutSurface);
            GeometryVersion++;
            Physics.SyncTransforms();
        }

        private void OnDestroy()
        {
            roads?.Dispose();
            foreach (Building building in buildings) building.ReleaseMesh();
            if (cutSurface != null) Destroy(cutSurface);
        }

        private readonly struct Vertex
        {
            internal readonly Vector3 Position;
            internal readonly Vector3 Normal;
            internal readonly Vector2 UV;

            internal Vertex(Vector3 position, Vector3 normal, Vector2 uv)
            {
                Position = position;
                Normal = normal;
                UV = uv;
            }

            internal static Vertex Lerp(Vertex a, Vertex b, float t) =>
                new Vertex(Vector3.LerpUnclamped(a.Position, b.Position, t),
                    Vector3.LerpUnclamped(a.Normal, b.Normal, t), Vector2.LerpUnclamped(a.UV, b.UV, t));
        }

        private sealed class Building
        {
            private readonly BoxCollider intact;
            private readonly MeshRenderer facade;
            private readonly MeshFilter facadeSource;
            private readonly Bounds bounds;
            private Vertex[] source;
            private int[] triangles;
            private readonly Vector3 minimum, cell;
            private readonly int width, height, depth;
            private readonly List<BoxCollider> sections = new List<BoxCollider>();
            private readonly List<Bounds> solids = new List<Bounds>();
            private List<Vector3> vertices, normals;
            private List<Vector2> uv;
            private List<int> facadeFaces, interiorFaces;
            private bool[] used;
            private byte[] shrineExposure, removed;
            private Vertex[] clipStart, clipEnd;
            private bool collapsed;
            private Mesh mesh;
            private MeshRenderer cut;
            private MeshFilter rubble;
            private Mesh rubbleMesh;

            internal Transform Root => intact.transform;
            internal Material OriginalMaterial => facade.sharedMaterial;
            private int CellCount => width * height * depth;
            internal int MaskSize => (CellCount + 7) / 8;
            internal byte[] State => collapsed ? Array.Empty<byte>() : removed;

            internal Building(BoxCollider box, MeshFilter filter)
            {
                intact = box;
                bounds = box.bounds;
                facadeSource = filter;
                facade = filter.GetComponent<MeshRenderer>();
                minimum = box.center - box.size * .5f;
                float scale = Root.lossyScale.x;
                width = Mathf.Max(1, Mathf.CeilToInt(box.size.x * scale / SectionSize));
                height = Mathf.Max(1, Mathf.CeilToInt(box.size.y * scale / SectionSize));
                depth = Mathf.Max(1, Mathf.CeilToInt(box.size.z * scale / SectionSize));
                cell = new Vector3(box.size.x / width, box.size.y / height, box.size.z / depth);
            }

            private void PrepareFacade()
            {
                var original = facadeSource.sharedMesh;
                Vector3[] positions = original.vertices;
                Vector3[] sourceNormals = original.normals;
                Vector2[] sourceUV = original.uv;
                triangles = original.triangles;
                source = new Vertex[positions.Length];
                Matrix4x4 toBuilding = Root.worldToLocalMatrix * facadeSource.transform.localToWorldMatrix;
                Matrix4x4 normalMatrix = toBuilding.inverse.transpose;
                for (int i = 0; i < positions.Length; i++)
                    source[i] = new Vertex(toBuilding.MultiplyPoint3x4(positions[i]),
                        i < sourceNormals.Length ? normalMatrix.MultiplyVector(sourceNormals[i]).normalized : Vector3.up,
                        i < sourceUV.Length ? sourceUV[i] : Vector2.zero);

                clipStart = new Vertex[12];
                clipEnd = new Vertex[12];
                used = new bool[CellCount];
                vertices = new List<Vector3>();
                normals = new List<Vector3>();
                uv = new List<Vector2>();
                facadeFaces = new List<int>();
                interiorFaces = new List<int>();
            }

            internal bool Cut(Vector3 worldStart, Vector3 worldEnd)
            {
                if (collapsed) return false;
                Vector3 start = Root.InverseTransformPoint(worldStart);
                Vector3 end = Root.InverseTransformPoint(worldEnd);
                Vector3 path = end - start;
                if (path.sqrMagnitude <= .000001f) return false;
                Vector3 inverseCell = new Vector3(1f / cell.x, 1f / cell.y, 1f / cell.z);
                float radius = TunnelRadius / Root.lossyScale.x + .5f * cell.magnitude;
                Vector3 padding = Vector3.one * radius;
                Vector3 begin = Vector3.Scale(Vector3.Min(start, end) - padding - minimum, inverseCell);
                Vector3 finish = Vector3.Scale(Vector3.Max(start, end) + padding - minimum, inverseCell);
                bool changed = false;
                for (int y = Mathf.Max(0, Mathf.FloorToInt(begin.y)); y < Mathf.Min(height, Mathf.CeilToInt(finish.y)); y++)
                for (int z = Mathf.Max(0, Mathf.FloorToInt(begin.z)); z < Mathf.Min(depth, Mathf.CeilToInt(finish.z)); z++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(begin.x)); x < Mathf.Min(width, Mathf.CeilToInt(finish.x)); x++)
                {
                    Vector3 center = Point(x, y, z) + cell * .5f;
                    float t = Mathf.Clamp01(Vector3.Dot(center - start, path) / path.sqrMagnitude);
                    if ((center - start - path * t).sqrMagnitude > radius * radius) continue;
                    int index = Index(x, y, z);
                    if (Gone(index)) continue;
                    Remove(index);
                    changed = true;
                }
                return changed;
            }

            internal bool Collapse(Vector3 origin, float radius, bool rebuildPending)
            {
                if ((collapsed && !rebuildPending) || bounds.SqrDistance(origin) > radius * radius) return false;
                collapsed = true;
                removed = null;
                return true;
            }

            internal bool Erode(Vector3 origin, float radius, Func<Vector3, bool> suppressed)
            {
                float radiusSquared = radius * radius;
                if (collapsed || bounds.SqrDistance(origin) >= radiusSquared) return false;
                shrineExposure ??= new byte[CellCount];
                Matrix4x4 toWorld = Root.localToWorldMatrix;
                bool changed = false;
                int remaining = 0;
                for (int y = 0; y < height; y++)
                for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    int index = Index(x, y, z);
                    if (Gone(index)) continue;
                    Vector3 position = toWorld.MultiplyPoint3x4(Point(x, y, z) + cell * .5f);
                    if ((position - origin).sqrMagnitude < radiusSquared && !suppressed(position)
                        && ++shrineExposure[index] >= ShrineHits(x, y, z))
                    {
                        Remove(index);
                        changed = true;
                    }
                    else remaining++;
                }
                if (changed && remaining == 0)
                {
                    collapsed = true;
                    removed = null;
                }
                return changed;
            }

            private int ShrineHits(int x, int y, int z)
            {
                // Diagonal cuts open in the outer wall before the interior gives way.
                if (x != 0 && x != width - 1 && z != 0 && z != depth - 1) return 6;
                return ((x + y + z) % 9) switch
                {
                    0 => 2,
                    1 => 4,
                    _ => 6
                };
            }

            internal void Rebuild(Material surface)
            {
                if (!collapsed && (removed == null || Array.TrueForAll(removed, value => value == 0)))
                {
                    RestoreShape();
                    return;
                }

                if (collapsed)
                {
                    solids.Clear();
                    UpdateColliders();
                    facade.enabled = false;
                    if (cut != null) cut.enabled = false;
                    if (rubble == null)
                    {
                        Vector3 center = new Vector3(intact.center.x, minimum.y, intact.center.z);
                        var size = new Vector3(intact.size.x, 1.4f / Root.lossyScale.y, intact.size.z);
                        Vector3 position = Root.position;
                        int seed = Mathf.RoundToInt(position.x) * 397 ^ Mathf.RoundToInt(position.z);
                        rubble = CityRubble.Create(Root, center, size, seed, surface);
                        rubbleMesh = rubble.sharedMesh;
                    }
                    rubble.gameObject.SetActive(true);
                    return;
                }

                if (rubble != null) rubble.gameObject.SetActive(false);
                if (source == null) PrepareFacade();
                BuildSolidBoxes();
                UpdateColliders();
                vertices.Clear();
                normals.Clear();
                uv.Clear();
                facadeFaces.Clear();
                interiorFaces.Clear();
                AddFacade();
                AddCutFaces();
                if (mesh == null)
                {
                    var shell = new GameObject("Breached facade", typeof(MeshFilter), typeof(MeshRenderer));
                    shell.transform.SetParent(Root, false);
                    mesh = new Mesh { name = "Breached facade", indexFormat = IndexFormat.UInt32 };
                    shell.GetComponent<MeshFilter>().sharedMesh = mesh;
                    cut = shell.GetComponent<MeshRenderer>();
                    cut.sharedMaterials = new[] { OriginalMaterial, surface };
                }
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(facadeFaces, 0);
                mesh.SetTriangles(interiorFaces, 1);
                facade.enabled = false;
                cut.enabled = true;
            }

            private void BuildSolidBoxes()
            {
                solids.Clear();
                Array.Clear(used, 0, used.Length);
                for (int y = 0; y < height; y++)
                for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    if (!Available(x, y, z)) continue;
                    int xEnd = x + 1, yEnd = y + 1, zEnd = z + 1;
                    while (xEnd < width && Available(xEnd, y, z)) xEnd++;
                    while (zEnd < depth && FreeLayer(x, xEnd, y, zEnd, zEnd + 1)) zEnd++;
                    while (yEnd < height && FreeLayer(x, xEnd, yEnd, z, zEnd)) yEnd++;
                    for (int j = y; j < yEnd; j++)
                    for (int k = z; k < zEnd; k++)
                    for (int i = x; i < xEnd; i++)
                        used[Index(i, j, k)] = true;
                    var box = new Bounds();
                    box.SetMinMax(Point(x, y, z), Point(xEnd, yEnd, zEnd));
                    solids.Add(box);
                }
            }

            private bool FreeLayer(int xStart, int xEnd, int y, int zStart, int zEnd)
            {
                for (int z = zStart; z < zEnd; z++)
                for (int x = xStart; x < xEnd; x++)
                    if (!Available(x, y, z)) return false;
                return true;
            }

            private bool Available(int x, int y, int z)
            {
                int index = Index(x, y, z);
                return !used[index] && !Gone(index);
            }

            private bool Gone(int index) => removed != null && (removed[index >> 3] & (1 << (index & 7))) != 0;

            private void Remove(int index)
            {
                removed ??= new byte[MaskSize];
                removed[index >> 3] |= (byte)(1 << (index & 7));
            }
            private int Index(int x, int y, int z) => (y * depth + z) * width + x;
            private Vector3 Point(int x, int y, int z) => minimum + Vector3.Scale(cell, new Vector3(x, y, z));

            private void UpdateColliders()
            {
                intact.enabled = false;
                while (sections.Count < solids.Count) sections.Add(intact.gameObject.AddComponent<BoxCollider>());
                for (int i = 0; i < sections.Count; i++)
                {
                    BoxCollider part = sections[i];
                    part.enabled = i < solids.Count;
                    if (!part.enabled) continue;
                    part.center = solids[i].center;
                    part.size = solids[i].size;
                }
            }

            private void AddFacade()
            {
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vertex a = source[triangles[i]], b = source[triangles[i + 1]], c = source[triangles[i + 2]];
                    var triangleBounds = new Bounds(a.Position, Vector3.zero);
                    triangleBounds.Encapsulate(b.Position);
                    triangleBounds.Encapsulate(c.Position);
                    triangleBounds.Expand(PlaneTolerance * 2f);
                    foreach (Bounds box in solids)
                    {
                        if (!box.Intersects(triangleBounds)) continue;
                        clipStart[0] = a;
                        clipStart[1] = b;
                        clipStart[2] = c;
                        int count = 3;
                        Vertex[] input = clipStart, output = clipEnd;
                        for (int axis = 0; axis < 3 && count >= 3; axis++)
                        {
                            count = Clip(input, output, count, axis, box.min[axis], 1f);
                            (input, output) = (output, input);
                            if (count < 3) break;
                            count = Clip(input, output, count, axis, box.max[axis], -1f);
                            (input, output) = (output, input);
                        }
                        if (count < 3) continue;
                        AddPolygon(input, count, facadeFaces);
                    }
                }
            }

            private static int Clip(Vertex[] input, Vertex[] output, int count, int axis, float plane, float sign)
            {
                int filled = 0;
                Vertex previous = input[count - 1];
                float lastDistance = (previous.Position[axis] - plane) * sign;
                for (int i = 0; i < count; i++)
                {
                    Vertex next = input[i];
                    float distance = (next.Position[axis] - plane) * sign;
                    bool inside = distance >= -PlaneTolerance;
                    if (inside != (lastDistance >= -PlaneTolerance))
                        output[filled++] = Vertex.Lerp(previous, next, Mathf.Clamp01(lastDistance / (lastDistance - distance)));
                    if (inside) output[filled++] = next;
                    previous = next;
                    lastDistance = distance;
                }
                return filled;
            }

            private void AddCutFaces()
            {
                for (int y = 0; y < height; y++)
                for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    if (!Gone(Index(x, y, z))) continue;
                    Vector3 lo = Point(x, y, z);
                    Vector3 hi = lo + cell;
                    if (x > 0 && !Gone(Index(x - 1, y, z))) AddQuad(lo, hi, 0, false);
                    if (x + 1 < width && !Gone(Index(x + 1, y, z))) AddQuad(lo, hi, 0, true);
                    if (y > 0 && !Gone(Index(x, y - 1, z))) AddQuad(lo, hi, 1, false);
                    if (y + 1 < height && !Gone(Index(x, y + 1, z))) AddQuad(lo, hi, 1, true);
                    if (z > 0 && !Gone(Index(x, y, z - 1))) AddQuad(lo, hi, 2, false);
                    if (z + 1 < depth && !Gone(Index(x, y, z + 1))) AddQuad(lo, hi, 2, true);
                }
            }

            private void AddQuad(Vector3 low, Vector3 high, int axis, bool highFace)
            {
                Vector3 normal = Vector3.zero;
                normal[axis] = highFace ? -1f : 1f;
                int side = (axis + 1) % 3, up = (axis + 2) % 3;
                Vector3 a = low;
                a[axis] = highFace ? high[axis] : low[axis];
                Vector3 b = a, c = a, d = a;
                b[side] = c[side] = high[side];
                c[up] = d[up] = high[up];
                clipStart[0] = new Vertex(a, normal, Vector2.zero);
                clipStart[1] = new Vertex(highFace ? d : b, normal, Vector2.zero);
                clipStart[2] = new Vertex(c, normal, Vector2.zero);
                clipStart[3] = new Vertex(highFace ? b : d, normal, Vector2.zero);
                AddPolygon(clipStart, 4, interiorFaces);
            }

            private void AddPolygon(Vertex[] polygon, int count, List<int> indices)
            {
                int start = vertices.Count;
                for (int i = 0; i < count; i++)
                {
                    vertices.Add(polygon[i].Position);
                    normals.Add(polygon[i].Normal.normalized);
                    uv.Add(polygon[i].UV);
                }
                for (int i = 1; i + 1 < count; i++)
                {
                    indices.Add(start);
                    indices.Add(start + i);
                    indices.Add(start + i + 1);
                }
            }

            internal bool ApplyState(byte[] state)
            {
                if (state.Length == 0)
                {
                    if (collapsed) return false;
                    collapsed = true;
                    removed = null;
                    return true;
                }
                if (removed != null && removed.AsSpan().SequenceEqual(state)) return false;
                collapsed = false;
                removed = state;
                return true;
            }

            internal bool Restore()
            {
                shrineExposure = null;
                collapsed = false;
                removed = null;
                if (intact.enabled) return false;
                RestoreShape();
                foreach (BoxCollider part in sections) Destroy(part);
                sections.Clear();
                solids.Clear();
                if (cut != null) Destroy(cut.gameObject);
                if (rubble != null) Destroy(rubble.gameObject);
                ReleaseMesh();
                cut = null;
                rubble = null;
                mesh = rubbleMesh = null;
                clipStart = clipEnd = source = null;
                triangles = null;
                used = null;
                vertices = normals = null;
                uv = null;
                facadeFaces = interiorFaces = null;
                return true;
            }

            private void RestoreShape()
            {
                intact.enabled = true;
                facade.enabled = true;
                if (cut != null) cut.enabled = false;
                if (rubble != null) rubble.gameObject.SetActive(false);
                foreach (BoxCollider part in sections) part.enabled = false;
            }

            internal void ReleaseMesh()
            {
                if (mesh != null) Destroy(mesh);
                if (rubbleMesh != null) Destroy(rubbleMesh);
            }
        }
    }
}
