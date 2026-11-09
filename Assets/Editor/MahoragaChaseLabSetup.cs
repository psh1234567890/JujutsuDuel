#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JujutsuDuel.ChaseLab;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.EditorTools
{
    public static class MahoragaChaseLabSetup
    {
        private const string ScenePath = "Assets/Scenes/MahoragaChaseLab.unity";
        private const string Results = "Logs/MahoragaChaseLab";
        private const string PrefabPath = "Assets/Art/Characters/MahoragaCombat/Mahoraga.prefab";

        [MenuItem("Tools/JujutsuDuel/Mahoraga Chase Lab/Create scene and verify")]
        public static void CreateAndVerify()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save open scenes before generating the lab.");

            GameObject mahoraga = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject gojo = AssetDatabase.LoadAssetAtPath<GameObject>(GojoAnimationSetup.ModelPath);
            Material gojoMaterial = AssetDatabase.LoadAssetAtPath<Material>(GojoAnimationSetup.Folder + "/Gojo_Lit.mat");
            if (mahoraga == null || gojo == null || gojoMaterial == null)
                throw new InvalidOperationException("Missing the existing Mahoraga or Gojo asset.");
            AnimationClip idle = AssetDatabase.LoadAllAssetsAtPath(GojoAnimationSetup.ModelPath)
                .OfType<AnimationClip>().FirstOrDefault(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal));

            ChaseGrid grid = MahoragaChaseLab.Grid(mahoraga);
            VerifySearches(grid);
            string resultPath = ChaseTrial.RunMatrix(grid, Results);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lab = new GameObject("Mahoraga Chase Lab").AddComponent<MahoragaChaseLab>();
            lab.Configure(mahoraga, gojo, idle, gojoMaterial);

            var floorColor = Surface("Lab Floor", new Color(0.15f, 0.19f, 0.23f));
            var wallColor = Surface("Lab Wall", new Color(0.33f, 0.44f, 0.57f));
            var airColor = Surface("Lab Air Obstacle", new Color(0.58f, 0.25f, 0.13f));
            Block("Arena floor", new Bounds(new Vector3(11.5f, -0.25f, 9.5f), new Vector3(24, 0.5f, 20)), floorColor);
            Block("Low wall", ChaseGrid.Obstacles[0], wallColor);
            Block("Elevated obstacle", ChaseGrid.Obstacles[1], airColor);

            var camera = new GameObject("Arena Camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(33f, 25f, -23f);
            camera.transform.LookAt(new Vector3(11.5f, 1.8f, 9.5f));
            camera.orthographic = true;
            camera.orthographicSize = 12.8f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.055f, 0.07f, 0.09f);
            camera.rect = new Rect(0.24f, 0f, 0.76f, 1f);

            var light = new GameObject("Key light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(49f, -33f, 0f);
            light.intensity = 1.15f;
            RenderSettings.ambientLight = new Color(0.58f, 0.61f, 0.66f);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new IOException("Failed to save the chase lab scene.");
            Debug.Log("CHASE_LAB_READY " + resultPath);
        }

        private static Material Surface(string name, Color color)
        {
            const string folder = "Assets/Scenes/MahoragaChaseLabMaterials";
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/Scenes", "MahoragaChaseLabMaterials");
            string path = folder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void Block(string name, Bounds bounds, Material material)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.position = bounds.center;
            block.transform.localScale = bounds.size;
            block.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static void VerifySearches(ChaseGrid grid)
        {
            var available = Enumerable.Range(0, ChaseGrid.Count).Where(id => grid.Neighbors[id].Length > 0).ToArray();
            var random = new System.Random(427);
            var baseline = new ChasePathSearch(grid, ChaseAlgorithm.Dijkstra);
            var astar = new ChasePathSearch(grid, ChaseAlgorithm.AStar);
            var moving = new ChasePathSearch(grid, ChaseAlgorithm.MovingTargetDStarLite);
            var reference = new List<int>();
            var candidate = new List<int>();
            int start = available[0];
            int reusedQueries = 0;
            for (int i = 0; i < 200; i++)
            {
                int goal = available[random.Next(available.Length)];
                if (!baseline.Find(start, goal, reference))
                    throw new InvalidOperationException("Expected a connected verification map.");
                Check(astar, start, goal);
                Check(moving, start, goal);
                if (moving.Reused > 0) reusedQueries++;
                start = candidate[Math.Min(1, candidate.Count - 1)];
            }
            if (reusedQueries == 0)
                throw new InvalidOperationException("The moving planner did not reuse a search tree.");
            Debug.Log($"CHASE_PATHS_VERIFIED 200 queries for each solver; reused state in {reusedQueries} queries.");

            void Check(ChasePathSearch solver, int origin, int goal)
            {
                if (!solver.Find(origin, goal, candidate) || candidate.Count != reference.Count
                    || candidate[0] != origin || candidate[candidate.Count - 1] != goal)
                    throw new InvalidOperationException("Path cost or endpoints differ from Dijkstra.");
                for (int i = 1; i < candidate.Count; i++)
                    if (Array.IndexOf(grid.Neighbors[candidate[i - 1]], candidate[i]) < 0)
                        throw new InvalidOperationException("The solver crossed a blocked edge.");
            }
        }
    }
}
#endif
