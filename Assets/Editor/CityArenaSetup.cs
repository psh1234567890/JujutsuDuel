#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JujutsuDuel.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    public static class CityArenaSetup
    {
        private const string Root = "Assets/Art/Environment/CityArena";
        private const string PrefabPath = Root + "/City Structures.prefab";
        private const string RoadMeshPath = Root + "/Street Meshes.asset";
        private const float RoadTileSize = CityArena.RoadTileSize;
        private const int TilesPerBlock = CityArena.RoadTilesPerBlock;
        private const int OuterTile = (int)(CityArena.HalfSize / RoadTileSize);
        private const int BlocksPerSide = (OuterTile / TilesPerBlock) * 2;
        private const float BlockSize = RoadTileSize * TilesPerBlock;
        private const float CameraFarClip = 1800f;

        private static readonly string[] LowRiseModels = { "a", "b", "c", "e", "g", "k", "m", "n" };
        private static readonly string[] TowerModels = { "a", "b", "c", "d", "e" };
        private static readonly string[] LocalWalls = { "North Wall", "South Wall", "East Wall", "West Wall" };
        private static readonly string[] NgoWalls = { "North Boundary", "South Boundary", "East Boundary", "West Boundary" };

        [MenuItem("Tools/JujutsuDuel/City Arena/Bake and connect")]
        public static void BakeAndConnect()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
                || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Stop Play and save open scene edits before baking the city.");

            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                BakePrefab();
                Apply(LocalDuelMenu.GojoScene, ConnectLocal);
                Apply(LocalDuelMenu.SukunaScene, ConnectLocal);
                Apply(DuelNgoSetup.ScenePath, ConnectNgo);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (previous.Any(entry => entry.isLoaded && entry.isActive))
                    EditorSceneManager.RestoreSceneManagerSetup(previous);
            }
        }

        internal static void ConnectLocal(Scene scene)
        {
            Transform environment = scene.GetRootGameObjects().Single(root => root.name == "Environment").transform;
            environment.Find("Grid").gameObject.SetActive(false);
            Connect(scene, environment.Find("Floor"), LocalWalls.Select(environment.Find));
        }

        internal static void ConnectNgo(Scene scene)
        {
            var roots = scene.GetRootGameObjects().ToDictionary(root => root.name, root => root.transform);
            Connect(scene, roots["Arena Floor"], NgoWalls.Select(name => roots[name]));
        }

        private static void Apply(string path, Action<Scene> connect)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            connect(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Could not save the city arena in " + path);
        }

        private static void Connect(Scene scene, Transform floor, IEnumerable<Transform> walls)
        {
            Vector3 scale = floor.localScale;
            floor.localScale = new Vector3(CityArena.Size, scale.y, CityArena.Size);
            floor.GetComponent<MeshRenderer>().sharedMaterial = Load<Material>(Root + "/City Ground.mat");

            const float boundaryHeight = CityArena.FlightCeiling + 8f;
            foreach (Transform wall in walls)
            {
                Vector3 position = wall.localPosition;
                bool alongX = Mathf.Abs(position.z) > Mathf.Abs(position.x);
                wall.localPosition = alongX
                    ? new Vector3(0f, position.y, Mathf.Sign(position.z) * CityArena.HalfSize)
                    : new Vector3(Mathf.Sign(position.x) * CityArena.HalfSize, position.y, 0f);
                scale = wall.localScale;
                float thickness = alongX ? scale.z : scale.x;
                wall.localScale = alongX
                    ? new Vector3(CityArena.Size + thickness, scale.y, thickness)
                    : new Vector3(thickness, scale.y, CityArena.Size + thickness);
                var collision = wall.GetComponent<BoxCollider>();
                collision.center = new Vector3(0f, (boundaryHeight * .5f - position.y) / scale.y, 0f);
                collision.size = new Vector3(1f, boundaryHeight / scale.y, 1f);
            }

            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.TryGetComponent(out Camera camera))
                    camera.farClipPlane = CameraFarClip;

            GameObject city = Load<GameObject>(PrefabPath);
            if (!scene.GetRootGameObjects().Any(root => PrefabUtility.GetCorrespondingObjectFromSource(root) == city))
                PrefabUtility.InstantiatePrefab(city, scene);
        }

        private static void BakePrefab()
        {
            int layer = LayerMask.NameToLayer(CityArena.GeometryLayer);
            if (layer < 0) throw new InvalidOperationException("Missing " + CityArena.GeometryLayer + " layer.");

            Material commercial = MakeMaterial("Buildings/Commercial", Color.white, "Buildings/colormap.png");
            Material street = MakeMaterial("Streets/Street", Color.white, "Streets/colormap.png");
            Material plaza = MakeMaterial("Plaza Paving", new Color(.49f, .50f, .51f));
            MakeMaterial("City Ground", new Color(.35f, .36f, .38f));

            Model[] lowRise = LowRiseModels.Select(suffix => new Model("Buildings/building-" + suffix, true)).ToArray();
            Model[] towers = TowerModels.Select(suffix => new Model("Buildings/building-skyscraper-" + suffix, true)).ToArray();

            var root = new GameObject("City Structures");
            var lots = new GameObject("Buildings and plazas");
            lots.transform.SetParent(root.transform, false);
            var random = new System.Random(261116);
            for (int row = 0; row < BlocksPerSide; row++)
            for (int column = 0; column < BlocksPerSide; column++)
            {
                var block = new GameObject($"Block {column + 1}-{row + 1}");
                block.transform.SetParent(lots.transform, false);
                block.transform.localPosition = new Vector3((column - BlocksPerSide * .5f) * BlockSize, 0f,
                    (row - BlocksPerSide * .5f) * BlockSize);

                for (int lot = 0; lot < 4; lot++)
                {
                    float x = lot % 2 == 0 ? 30f : 70f;
                    float z = lot < 2 ? 30f : 70f;
                    Vector3 position = block.transform.position + new Vector3(x, 0f, z);
                    if (Mathf.Abs(position.x) < 40f && Mathf.Abs(position.z) < 40f)
                    {
                        MakePlaza(block.transform, new Vector3(x, .025f, z), plaza);
                        continue;
                    }

                    float towerChance = position.sqrMagnitude < 330f * 330f ? .48f : .20f;
                    Model[] palette = random.NextDouble() < towerChance ? towers : lowRise;
                    Model model = palette[random.Next(palette.Length)];
                    float footprint = 24f + (float)random.NextDouble() * 7f;
                    int rotation = lot % 2 == 0 ? 90 : 270;
                    MakeBuilding(block.transform, model, new Vector3(x, 0f, z), rotation, footprint, commercial, layer);
                }
            }

            BuildStreetMeshes(root.transform, street);
            if (PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) == null)
                throw new IOException("Could not save " + PrefabPath);
            Object.DestroyImmediate(root);
        }

        private static void MakePlaza(Transform block, Vector3 localPosition, Material material)
        {
            var paving = GameObject.CreatePrimitive(PrimitiveType.Cube);
            paving.name = "Corner plaza";
            paving.transform.SetParent(block, false);
            paving.transform.localPosition = localPosition;
            paving.transform.localScale = new Vector3(29f, .05f, 29f);
            paving.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.DestroyImmediate(paving.GetComponent<BoxCollider>());
        }

        private static void MakeBuilding(Transform block, Model model, Vector3 localPosition,
            float rotation, float footprint, Material material, int layer)
        {
            var structure = new GameObject(model.Mesh.name, typeof(BoxCollider));
            structure.layer = layer;
            structure.transform.SetParent(block, false);
            float scale = footprint / Mathf.Max(model.Bounds.size.x, model.Bounds.size.z);
            structure.transform.localPosition = localPosition - Vector3.up * (model.Bounds.min.y * scale);
            structure.transform.localRotation = Quaternion.Euler(0f, rotation, 0f);
            structure.transform.localScale = Vector3.one * scale;
            var collider = structure.GetComponent<BoxCollider>();
            collider.center = model.Bounds.center;
            collider.size = model.Bounds.size;

            var facade = NewMeshObject("Facade", structure.transform, model.Mesh, material);
            facade.localPosition = model.Transform.GetPosition();
            facade.localRotation = model.Transform.rotation;
            facade.localScale = model.Transform.lossyScale;
        }

        private static void BuildStreetMeshes(Transform root, Material material)
        {
            var straight = new Model("Streets/road-straight", true);
            var crossroad = new Model("Streets/road-crossroad-line", true);
            var crossing = new Model("Streets/road-crossing", true);
            var lamp = new Model("Streets/light-square-double", true);
            var signal = new Model("Streets/traffic-light", true);

            var chunks = new SortedDictionary<(int, int), List<CombineInstance>>();
            for (int z = -OuterTile; z <= OuterTile; z++)
            for (int x = -OuterTile; x <= OuterTile; x++)
            {
                bool alongZ = x % TilesPerBlock == 0;
                bool alongX = z % TilesPerBlock == 0;
                if (!alongX && !alongZ) continue;

                var key = ((x + OuterTile) / CityArena.RoadTilesPerChunk,
                    (z + OuterTile) / CityArena.RoadTilesPerChunk);
                if (!chunks.TryGetValue(key, out var pieces))
                    chunks.Add(key, pieces = new List<CombineInstance>());
                bool junction = alongX && alongZ;
                int offset = alongX ? x : z;
                bool zebra = !junction && Mathf.Abs(x) <= 9 && Mathf.Abs(z) <= 9
                    && (Mathf.Abs(offset) % TilesPerBlock is 1 or 3);
                Model model = junction ? crossroad : zebra ? crossing : straight;
                float width = Mathf.Abs(x) == OuterTile ? RoadTileSize * .5f : RoadTileSize;
                float length = Mathf.Abs(z) == OuterTile ? RoadTileSize * .5f : RoadTileSize;
                float centerX = x * RoadTileSize - Mathf.Sign(x) * (RoadTileSize - width) * .5f;
                float centerZ = z * RoadTileSize - Mathf.Sign(z) * (RoadTileSize - length) * .5f;
                var center = new Vector3(centerX, .012f, centerZ);
                AddRoadTile(pieces, model, center, new Vector2(width, length), alongZ && !junction);
                if (junction)
                {
                    AddProp(pieces, lamp, center + new Vector3(11f, 0f, 11f), 0f, 6f);
                    if (Mathf.Abs(x) <= 12 && Mathf.Abs(z) <= 12)
                        AddProp(pieces, signal, center + new Vector3(-10f, 0f, -10f), 180f, 4.2f);
                }
            }

            Transform streets = new GameObject("Roads and street fixtures").transform;
            streets.SetParent(root, false);
            var existing = AssetDatabase.LoadAllAssetsAtPath(RoadMeshPath).OfType<Mesh>().ToDictionary(mesh => mesh.name);
            bool hasAsset = existing.Count > 0;
            foreach (var chunk in chunks)
            {
                string name = $"Streets {chunk.Key.Item1}-{chunk.Key.Item2}";
                var pivot = new Vector3((chunk.Key.Item1 * CityArena.RoadTilesPerChunk - OuterTile) * RoadTileSize, 0f,
                    (chunk.Key.Item2 * CityArena.RoadTilesPerChunk - OuterTile) * RoadTileSize);
                Matrix4x4 relative = Matrix4x4.Translate(-pivot);
                var pieces = chunk.Value.ToArray();
                for (int i = 0; i < pieces.Length; i++)
                    pieces[i].transform = relative * pieces[i].transform;

                var baked = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                baked.CombineMeshes(pieces);
                if (existing.TryGetValue(name, out Mesh saved))
                {
                    EditorUtility.CopySerialized(baked, saved);
                    EditorUtility.SetDirty(saved);
                    Object.DestroyImmediate(baked);
                }
                else
                {
                    if (hasAsset) AssetDatabase.AddObjectToAsset(baked, RoadMeshPath);
                    else
                    {
                        AssetDatabase.CreateAsset(baked, RoadMeshPath);
                        hasAsset = true;
                    }
                    saved = baked;
                }

                Transform street = NewMeshObject(name, streets, saved, material);
                street.localPosition = pivot;
            }
        }

        private static void AddRoadTile(List<CombineInstance> pieces, Model model, Vector3 center,
            Vector2 footprint, bool rotate)
        {
            var scale = new Vector3((rotate ? footprint.y : footprint.x) / model.Bounds.size.x, 2f,
                (rotate ? footprint.x : footprint.y) / model.Bounds.size.z);
            var rotation = Quaternion.Euler(0f, rotate ? 90f : 0f, 0f);
            var modelCenter = new Vector3(model.Bounds.center.x, model.Bounds.min.y, model.Bounds.center.z);
            AddGeometry(pieces, model, center, modelCenter, rotation, scale);
        }

        private static void AddProp(List<CombineInstance> pieces, Model model, Vector3 ground, float yaw, float height)
        {
            var pivot = new Vector3(model.Bounds.center.x, model.Bounds.min.y, model.Bounds.center.z);
            AddGeometry(pieces, model, ground, pivot, Quaternion.Euler(0f, yaw, 0f),
                Vector3.one * (height / model.Bounds.size.y));
        }

        private static void AddGeometry(List<CombineInstance> pieces, Model model, Vector3 position,
            Vector3 pivot, Quaternion rotation, Vector3 scale)
        {
            Matrix4x4 placement = Matrix4x4.TRS(position, rotation, scale) * Matrix4x4.Translate(-pivot);
            pieces.Add(new CombineInstance { mesh = model.Mesh, transform = placement * model.Transform });
        }

        private static Transform NewMeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return obj.transform;
        }

        private static Material MakeMaterial(string name, Color tint, string texture = null)
        {
            string path = Root + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = tint;
            material.mainTexture = texture == null ? null : Load<Texture2D>(Root + "/" + texture);
            material.SetFloat("_Smoothness", .12f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException("Missing city arena asset", path);

        private readonly struct Model
        {
            internal readonly Mesh Mesh;
            internal readonly Matrix4x4 Transform;
            internal readonly Bounds Bounds;

            internal Model(string name, bool readable = false)
            {
                string path = Root + "/" + name + ".fbx";
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) throw new FileNotFoundException("Missing city model", path);
                if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.isReadable != readable)
                {
                    importer.materialImportMode = ModelImporterMaterialImportMode.None;
                    importer.isReadable = readable;
                    importer.SaveAndReimport();
                }

                var filter = Load<GameObject>(path).GetComponentsInChildren<MeshFilter>().Single();
                Mesh = filter.sharedMesh;
                Transform = filter.transform.localToWorldMatrix;
                Bounds source = Mesh.bounds;
                Vector3 half = source.extents;
                Vector3 extents = Abs(Transform.MultiplyVector(new Vector3(half.x, 0f, 0f)))
                    + Abs(Transform.MultiplyVector(new Vector3(0f, half.y, 0f)))
                    + Abs(Transform.MultiplyVector(new Vector3(0f, 0f, half.z)));
                Bounds = new Bounds(Transform.MultiplyPoint3x4(source.center), extents * 2f);
            }

            private static Vector3 Abs(Vector3 value) =>
                new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }
    }
}
#endif
