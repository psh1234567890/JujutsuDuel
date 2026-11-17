using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal enum AkaAimStatus : byte
    {
        None,
        Chanting,
        Ready,
        Aiming
    }

    internal static class CombatAimCue
    {
        private static GUIStyle label;

        internal static string Text(bool focusWindow, AkaAimStatus aka) => focusWindow ? "흑섬 · 지금 우클릭" : aka switch
        {
            AkaAimStatus.Chanting => "아카 · 영창 중",
            AkaAimStatus.Ready => "아카 · E 발사 가능",
            AkaAimStatus.Aiming => "아카 · 조준 중",
            _ => null
        };

        internal static void Draw(Camera view, bool focusWindow, AkaAimStatus aka)
        {
            string cue = Text(focusWindow, aka);
            if (cue == null) return;

            label ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" }, 16),
                padding = new RectOffset(10, 10, 4, 4),
                normal = { textColor = Color.white }
            };
            var content = new GUIContent(cue);
            float width = Mathf.Max(150f, label.CalcSize(content).x);
            Vector2 center = view.pixelRect.center;
            var area = new Rect(center.x - width * .5f, Screen.height - center.y + 20f, width, 28f);
            GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                new Color(.06f, .07f, .09f, .86f), 0f, 4f);
            GUI.Label(area, content, label);
        }
    }
}
