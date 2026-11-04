#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using JujutsuDuel.Prototype;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace JujutsuDuel.EditorTools
{
    public static class BlackFlashKoreanSetup
    {
        public const string Evidence = "Logs/BlackFlashKorean-20261103";
        public const string FontPath = "Assets/Fonts/Korean/NotoSansKR Game SDF.asset";
        private const string FontSource = "Assets/Fonts/Korean/NotoSansKR-Regular.ttf";
        private static TMP_FontAsset font;

        [MenuItem("Tools/JujutsuDuel/Black Flash/1 Configure Korean UI and Black Flash")]
        public static void Configure()
        {
            Guard();
            font = PrepareFont();
            var black = Material("Assets/Materials/Prototype/BlackFlashBlack.mat", new Color(0.005f, 0.002f, 0.008f), 2998);
            var red = Material("Assets/Materials/Prototype/BlackFlashRed.mat", new Color(1f, 0.025f, 0.075f), 3000);
            var records = new List<object>();
            foreach (string path in new[] { LocalDuelMenu.SelectionScene, LocalDuelMenu.GojoScene, LocalDuelMenu.SukunaScene })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (path == LocalDuelMenu.SelectionScene) Selection();
                else Battle(path == LocalDuelMenu.GojoScene, black, red);
                foreach (var text in Texts(scene)) ApplyFont(text);
                var untranslated = Texts(scene).Where(t => HasEnglishWords(t.text)).Select(t => t.name + ": " + t.text).ToArray();
                if (untranslated.Length > 0) throw new InvalidOperationException("Untranslated UI: " + string.Join(" / ", untranslated));
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Korean game UI.");
                records.Add(new { path, texts = Texts(scene).Select(t => new { name = t.name, text = t.text, font = t.font.name }).ToArray() });
            }
            PrewarmFont(records);
            // Shared runtime labels in preserved practice scenes can also render
            // Korean without editing their saved scene or model data.
            var fallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (fallback != null && !fallback.fallbackFontAssetTable.Contains(font))
            {
                string backup = Evidence + "/LiberationSans-SDF-before.asset";
                if (!File.Exists(backup)) File.Copy(AssetDatabase.GetAssetPath(fallback), backup);
                fallback.fallbackFontAssetTable.Add(font);
                EditorUtility.SetDirty(fallback); AssetDatabase.SaveAssetIfDirty(fallback);
            }
            File.WriteAllText(Evidence + "/ui-setup.json", Newtonsoft.Json.JsonConvert.SerializeObject(records, Newtonsoft.Json.Formatting.Indented));
            EditorSceneManager.OpenScene(LocalDuelMenu.SelectionScene, OpenSceneMode.Single);
            Debug.Log("BLACK_FLASH_KOREAN_READY: all three game scenes saved; original motion/FBX unchanged.");
        }

        public static bool HasEnglishWords(string text)
        {
            string withoutKeys = Regex.Replace(text ?? "", @"\b(?:WASD|W|A|S|D|Q|E|F|C|G|R|Shift|Space|Esc|F1)\b", "");
            return Regex.IsMatch(withoutKeys, "[A-Za-z]");
        }

        [MenuItem("Tools/JujutsuDuel/Black Flash/5 Preserve prewarmed Korean glyphs")]
        public static void PreserveGlyphs()
        {
            Guard();
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            KeepGlyphs(font);
            var records = Newtonsoft.Json.JsonConvert.DeserializeObject<List<object>>(File.ReadAllText(Evidence + "/ui-setup.json"));
            PrewarmFont(records);
        }

        private static void KeepGlyphs(TMP_FontAsset asset)
        {
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
        }

        private static void Guard()
        {
            if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Stop Play and finish compiling/importing first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene preserved.");
            Directory.CreateDirectory(Evidence);
        }

        private static TMP_FontAsset PrepareFont()
        {
            Directory.CreateDirectory("Assets/Fonts/Korean");
            string local = Path.GetFullPath("../study-7-25/static/NotoSansKR-Regular.ttf");
            string license = Path.GetFullPath("../study-7-25/OFL.txt");
            if (!File.Exists(FontSource)) File.Copy(local, FontSource);
            if (!File.Exists("Assets/Fonts/Korean/OFL.txt")) File.Copy(license, "Assets/Fonts/Korean/OFL.txt");
            AssetDatabase.ImportAsset(FontSource, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset("Assets/Fonts/Korean/OFL.txt", ImportAssetOptions.ForceSynchronousImport);
            var result = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (result != null) { KeepGlyphs(result); return result; }
            var source = AssetDatabase.LoadAssetAtPath<Font>(FontSource);
            result = TMP_FontAsset.CreateFontAsset(source, 64, 7, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            if (result == null) throw new InvalidOperationException("Korean font creation failed.");
            result.name = "NotoSansKR Game SDF";
            AssetDatabase.CreateAsset(result, FontPath);
            AssetDatabase.AddObjectToAsset(result.material, result);
            foreach (var texture in result.atlasTextures) AssetDatabase.AddObjectToAsset(texture, result);
            KeepGlyphs(result);
            EditorUtility.SetDirty(result); AssetDatabase.SaveAssetIfDirty(result);
            return result;
        }

        private static void PrewarmFont(List<object> records)
        {
            string all = Newtonsoft.Json.JsonConvert.SerializeObject(records);
            foreach (string path in Directory.GetFiles("Assets/Scripts/Prototype", "*.cs")) all += File.ReadAllText(path);
            string seed = new string(all.Where(c => c >= 0xAC00 && c <= 0xD7A3).Distinct().ToArray());
            seed += new string(Enumerable.Range(32, 95).Select(c => (char)c).ToArray()) + "·→×";
            if (!font.TryAddCharacters(seed, out string missing))
                throw new InvalidOperationException("Korean font missing glyphs: " + missing);
            foreach (var texture in font.atlasTextures)
                if (!AssetDatabase.Contains(texture)) AssetDatabase.AddObjectToAsset(texture, font);
            EditorUtility.SetDirty(font); AssetDatabase.SaveAssetIfDirty(font);
            File.WriteAllText(Evidence + "/font.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                source = FontSource, license = "Assets/Fonts/Korean/OFL.txt", asset = FontPath,
                prewarmedCharacters = seed.Distinct().Count(), atlasCount = font.atlasTextures.Length, missing = ""
            }, Newtonsoft.Json.Formatting.Indented));
        }

        private static Material Material(string path, Color color, int queue)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", color); material.renderQueue = queue;
            AssetDatabase.CreateAsset(material, path); AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static void ApplyFont(TMP_Text text)
        {
            float size = text.fontSize;
            text.font = font; text.fontSharedMaterial = font.material;
            text.enableAutoSizing = true; text.fontSizeMax = size; text.fontSizeMin = Mathf.Max(10f, size * 0.78f);
            text.raycastTarget = false;
        }

        private static TMP_Text[] Texts(Scene scene)
        {
            return scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<TMP_Text>(true)).ToArray();
        }

        private static void Selection()
        {
            var menu = UnityEngine.Object.FindAnyObjectByType<LocalDuelMenu>();
            var root = menu.transform;
            Text(root, "Eyebrow", "로컬 대전 / 컴퓨터 상대");
            Text(root, "Title", "주술 결투");
            Text(root, "Subtitle", "플레이할 캐릭터를 선택하세요");
            menu.gojoButton.GetComponentInChildren<TMP_Text>().text = "고죠로 대전";
            menu.sukunaButton.GetComponentInChildren<TMP_Text>().text = "스쿠나로 대전";
            Text(root, "Gojo Kit", "Q / E  아오·아카 생성 / 다시 눌러 발사\nF  무라사키 합성     C  무하한");
            Text(root, "Sukuna Kit", "Q  해     E  팔\nC  영역전연     F  미지정");
            var controls = Text(root, "Controls", "WASD  이동     마우스  조준     왼쪽 클릭  펀치     Shift + 클릭  강화     Space  대시\n흑섬: 펀치가 닿기 직전 오른쪽 클릭으로 주력 집중\nEsc / F1  일시정지·조작 안내     R  결과 후 재대전");
            controls.rectTransform.sizeDelta = new Vector2(1120f, 88f);
            controls.fontSize = 16f;
            menu.status.text = "시험 설정: 체력 100 / 주력 1000 · 상대는 접근과 기본 펀치를 사용합니다";
            menu.status.rectTransform.anchoredPosition = new Vector2(0f, -282f);
        }

        private static void Battle(bool gojo, Material black, Material red)
        {
            var player = GameObject.Find("Player");
            var root = GameObject.Find("Prototype HUD");
            var nav = root.GetComponent<LocalDuelNavigation>();
            var controls = nav.controls;
            string mine = gojo ? "고죠" : "스쿠나", other = gojo ? "스쿠나" : "고죠";
            Set(nav.duel, "playerName", mine); Set(nav.duel, "opponentName", other);
            foreach (var bar in root.GetComponentsInChildren<DummyHealthBar>(true))
                Set(bar, "aliveLabel", Get<Health>(bar, "targetHealth") == nav.player ? mine : other);
            Text(root.transform, "Match Name", mine + " 대 " + other + " / 로컬 대전");
            Get<UnityEngine.UI.Button>(controls, "helpButton").GetComponentInChildren<TMP_Text>().text = "F1  조작 안내    |    Esc  일시정지";
            controls.ResumeButton.GetComponentInChildren<TMP_Text>().text = "계속하기  [ Esc / F1 ]";
            controls.RestartButton.GetComponentInChildren<TMP_Text>().text = "라운드 다시 시작";
            nav.pauseReturnButton.GetComponentInChildren<TMP_Text>().text = "캐릭터 선택으로";
            nav.resultReturnButton.GetComponentInChildren<TMP_Text>().text = "캐릭터 선택으로";
            nav.rematchButton.GetComponentInChildren<TMP_Text>().text = "다시 대전  /  R";
            var pause = controls.PausePanel.transform;
            Text(pause, "Title", "일시정지");
            Text(pause, "Subtitle", mine + " 대 " + other + " / 상대는 접근·기본 펀치를 사용합니다");
            string[] keys = { "W A S D", "마우스 / 휠", "Space", "왼쪽 클릭", "Shift + 클릭", "Q / E", "F", "C" };
            string[] actions = {
                "이동", "조준 / 화면 확대·축소", "대시 (주력 10)", "잽 → 스트레이트 (공격 중 추가 클릭)",
                "강화 오른손 펀치 (주력 20)",
                gojo ? "아오·아카 생성 (각 25) / 다시 눌러 발사" : "해 (주력 15) / 팔 (주력 25, 근거리)",
                gojo ? "양손 술식 합성 → 무라사키 / 다시 눌러 발사" : "이 시제품에서는 미지정",
                gojo ? "무하한 켜기·끄기 (주력 10)" : "영역전연 켜기·끄기 / 작동 중 술식 사용 불가"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                Text(pause, "Key " + i, keys[i]); Text(pause, "Action " + i, actions[i]);
            }
            Text(pause, "Held Warning", "흑섬: 펀치 적중 직전 오른쪽 클릭으로 주력 집중 (주력 10)");
            Text(pause, "Restart Hint", "다시 시작하면 체력·주력·술식·예약 공격이 초기화됩니다");
            Text(pause, "Frame Mode Hint", "클릭: 동기화 / 60 / 120 / 제한 없음");
            Text(pause, "Opponent Mode Description", "고정 표적은 이동·공격하지 않습니다");
            Text(root.transform, "Opponent Mode Hint", "자동 대전: 컴퓨터 작동 중");
            Get<TMP_Text>(root.GetComponent<PracticeFramePacing>(), "modeLabel").text = "화면 설정: 수직 동기화";
            Get<TMP_Text>(root.GetComponent<PracticeOpponentOptions>(), "modeLabel").text = "상대: 자동 대전";
            Get<TMP_Text>(controls, "aoStatus").text = gojo ? "Q  아오    생성" : "Q  해    주력 15";
            Get<TMP_Text>(controls, "akaStatus").text = gojo ? "E  아카    생성" : "E  팔    주력 25 / 근거리";
            Get<TMP_Text>(controls, "fusionStatus").text = gojo ? "F  무라사키  아오·아카 보유 필요" : "C  영역전연    |    F  미지정";
            Get<TMP_Text>(controls, "punchHint").text = "왼쪽 클릭  2연타  |  Shift  강화";
            Get<TMP_Text>(nav.duel, "restartLabel").text = "R 키로 다시 대전";
            foreach (var energyBar in root.GetComponentsInChildren<CursedEnergyBar>(true))
                Get<TMP_Text>(energyBar, "statusLabel").text = "주력";
            foreach (var bar in root.GetComponentsInChildren<DummyHealthBar>(true))
                Get<TMP_Text>(bar, "statusLabel").text = Get<Health>(bar, "targetHealth") == nav.player ? mine : other;

            var source = player.GetComponent<BlackFlashPunch>() ?? player.AddComponent<BlackFlashPunch>();
            var feedback = root.GetComponent<BlackFlashHud>();
            if (feedback != null) return;
            feedback = root.AddComponent<BlackFlashHud>(); feedback.source = source; feedback.punch = player.GetComponent<PunchAttack>();
            feedback.blackMaterial = black; feedback.redMaterial = red;
            var panel = Rect("Black Flash HUD", root.transform, Vector2.one, Vector2.one, new Vector2(-24f, -24f), new Vector2(330f, 106f));
            panel.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color(0.015f, 0.025f, 0.04f, 0.93f);
            panel.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            Label("Focus Title", panel, new Vector2(12f, -7f), new Vector2(306f, 25f), "주력 집중", 17f, Color.white);
            feedback.status = Label("Focus Status", panel, new Vector2(12f, -33f), new Vector2(306f, 22f), "주력 집중 · 오른쪽 클릭 · 주력 10", 13f, new Color(0.8f, 0.86f, 0.95f));
            var barRoot = Rect("Timing Track", panel, Vector2.up, Vector2.up, new Vector2(12f, -64f), new Vector2(306f, 12f));
            barRoot.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color(0.15f, 0.18f, 0.24f);
            feedback.progress = Fill("Timing Progress", barRoot, new Color(0.15f, 0.70f, 0.9f));
            feedback.progress.anchorMax = new Vector2(0f, 1f);
            feedback.window = Fill("Focus Window", barRoot, new Color(1f, 0.12f, 0.22f, 0.85f));
            feedback.window.anchorMin = new Vector2(0.9f, 0f);
            Label("Focus Hint", panel, new Vector2(12f, -82f), new Vector2(306f, 18f), "적중 직전 주력 집중 · 기본·강화 펀치 모두 가능", 11f, new Color(0.75f, 0.77f, 0.83f));
            var banner = Rect("Black Flash Banner", root.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -130f), new Vector2(400f, 84f));
            feedback.banner = banner.gameObject.AddComponent<TextMeshProUGUI>();
            feedback.banner.text = "흑섬"; feedback.banner.fontSize = 64f;
            feedback.banner.color = new Color(1f, 0.12f, 0.22f); feedback.banner.alignment = TextAlignmentOptions.Center;
            banner.gameObject.SetActive(false);
        }

        private static TMP_Text Text(Transform root, string name, string value)
        {
            var text = root.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.name == name)
                ?? throw new InvalidOperationException("Missing UI label: " + name);
            text.text = value; return text;
        }
        private static T Get<T>(UnityEngine.Object target, string name) where T : UnityEngine.Object
        {
            return new SerializedObject(target).FindProperty(name).objectReferenceValue as T;
        }
        private static void Set(UnityEngine.Object target, string name, string value)
        {
            var serialized = new SerializedObject(target); serialized.FindProperty(name).stringValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot;
            rect.anchoredPosition = position; rect.sizeDelta = size; return rect;
        }
        private static RectTransform Fill(string name, Transform parent, Color color)
        {
            var rect = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            rect.anchorMax = Vector2.one;
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>(); image.color = color; image.raycastTarget = false;
            return rect;
        }
        private static TMP_Text Label(string name, Transform parent, Vector2 position, Vector2 size, string value, float fontSize, Color color)
        {
            var rect = Rect(name, parent, Vector2.up, Vector2.up, position, size);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>(); text.text = value;
            text.fontSize = fontSize; text.color = color; text.alignment = TextAlignmentOptions.Left; return text;
        }
    }
}
#endif
