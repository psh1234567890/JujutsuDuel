#if UNITY_EDITOR
using System;
using System.Linq;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace JujutsuDuel.EditorTools
{
    public static class DuelAirSetup
    {
        public const string Evidence = "Logs/DuelAir";
        internal const string SelectionControls = "WASD  이동     마우스  조준     왼쪽 클릭  펀치     Shift + 클릭  강화\nSpace  상승     Alt  하강     흑섬: 적중 직전 오른쪽 클릭\nEsc / F1  일시정지·조작 안내     R  결과 후 재대전";
        internal const string GojoAirControls = "누르고 상승·하강 / 아오로 끌려가기";
        internal const string SukunaAirControls = "눌러 공중 딛기 / 누르고 하강";
        private const float OriginalArenaSize = 26f;
        private const float ArenaSize = 120f;
        private const float WallCollisionHeight = 8f;

        [MenuItem("Tools/JujutsuDuel/Air Combat/Connect local duel scenes")]
        public static void Connect()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
                || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Finish Play, importing, and unsaved edits before connecting air combat.");

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BlackFlashKoreanSetup.FontPath);
            string glyphs = SelectionControls.Replace("\n", " ") + GojoAirControls + SukunaAirControls + "X";
            if (!font.HasCharacters(glyphs, out uint[] _, false, false))
            {
                if (!font.TryAddCharacters(glyphs, out string missing))
                    throw new InvalidOperationException("Missing air-control glyphs: " + missing);
                foreach (var atlas in font.atlasTextures)
                    if (!AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, font);
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssetIfDirty(font);
            }

            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                ConnectBattle(LocalDuelMenu.GojoScene, true);
                ConnectBattle(LocalDuelMenu.SukunaScene, false);
                var selection = EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
                var menu = Object.FindAnyObjectByType<LocalDuelMenu>();
                menu.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == "Controls").text = SelectionControls;
                Save(selection);
            }
            finally
            {
                EditorSceneManager.RestoreSceneManagerSetup(previous);
            }
        }

        private static void ConnectBattle(string path, bool gojo)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var nav = Object.FindAnyObjectByType<LocalDuelNavigation>();
            var reader = new SerializedObject(nav.player.GetComponent<PlayerInputReader>());
            reader.FindProperty("aerialCombat").boolValue = true;
            reader.ApplyModifiedPropertiesWithoutUndo();
            if (nav.player.TryGetComponent(out DashAudioPresentation dashAudio)) Object.DestroyImmediate(dashAudio);

            var labels = nav.controls.PausePanel.GetComponentsInChildren<TMP_Text>(true);
            labels.Single(text => text.name == "Key 2").text = gojo ? "Space / Alt / X" : "Space / Alt";
            labels.Single(text => text.name == "Action 2").text = gojo ? GojoAirControls : SukunaAirControls;

            ResizeArena(scene.GetRootGameObjects().Single(root => root.name == "Environment").transform);
            var camera = new SerializedObject(Object.FindAnyObjectByType<PrototypeCamera>());
            camera.FindProperty("offset").vector3Value = new Vector3(0f, 7f, -10f);
            camera.FindProperty("maximumDistance").floatValue = 78f;
            camera.FindProperty("maximumFramingOffset").floatValue = 5f;
            camera.ApplyModifiedPropertiesWithoutUndo();
            Save(scene);
        }

        private static void ResizeArena(Transform environment)
        {
            var floor = environment.Find("Floor");
            floor.localScale = new Vector3(ArenaSize, floor.localScale.y, ArenaSize);
            foreach (string name in new[] { "North Wall", "South Wall", "East Wall", "West Wall" })
            {
                var wall = environment.Find(name);
                Vector3 position = wall.localPosition;
                Vector3 scale = wall.localScale;
                bool runsAlongX = Mathf.Abs(position.z) > Mathf.Abs(position.x);
                wall.localPosition = new Vector3(Mathf.Sign(position.x) * (runsAlongX ? 0f : ArenaSize / 2f),
                    position.y, Mathf.Sign(position.z) * (runsAlongX ? ArenaSize / 2f : 0f));
                wall.localScale = new Vector3(runsAlongX ? ArenaSize : scale.x, scale.y, runsAlongX ? scale.z : ArenaSize);
                var collider = wall.GetComponent<BoxCollider>();
                Vector3 center = collider.center;
                center.y = (WallCollisionHeight / 2f - position.y) / scale.y;
                collider.center = center;
                Vector3 size = collider.size;
                size.y = WallCollisionHeight / scale.y;
                collider.size = size;
            }

            var grid = environment.Find("Grid");
            float gridScale = ArenaSize / OriginalArenaSize;
            grid.localScale = new Vector3(gridScale, grid.localScale.y, gridScale);
        }

        private static void Save(Scene scene)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save air combat scene: " + scene.path);
        }
    }
}
#endif
