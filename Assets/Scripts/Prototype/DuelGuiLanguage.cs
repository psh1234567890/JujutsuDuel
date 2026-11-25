using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal static class DuelGuiLanguage
    {
        internal const string PreferenceKey = "JujutsuDuel.Ngo.UiLanguage";
        private static bool? korean;
        private static Font koreanFont;
        private static Font bundledFont;

        internal static bool Korean => korean ??= ReadPreference();

        internal static bool ReadPreference() => PlayerPrefs.GetString(PreferenceKey, "ko") != "en";

        internal static void SetKorean(bool value)
        {
            korean = value;
            PlayerPrefs.SetString(PreferenceKey, value ? "ko" : "en");
            PlayerPrefs.Save();
        }

        internal static void UseBundledFont(Font font) => bundledFont = font;

        internal static Font KoreanFont => bundledFont != null ? bundledFont
            : koreanFont ??= Font.CreateDynamicFontFromOSFont(
            new[] { "Malgun Gothic", "Noto Sans CJK KR", "Apple SD Gothic Neo" }, 16);
    }
}
