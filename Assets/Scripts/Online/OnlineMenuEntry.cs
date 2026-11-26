using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
namespace JujutsuDuel.Online
{
// Runtime-only entry: preserved local scenes do not need to be resaved.
internal static class OnlineMenuEntry
{
    static bool launchRequested;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        launchRequested = false;
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
    }
    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (!launchRequested && Application.CanStreamedLevelBeLoaded(OnlineDuelClient.ScenePath)
            && Array.Exists(Environment.GetCommandLineArgs(), a => a == "--online"))
        {
            launchRequested = true;
            if (scene.path != OnlineDuelClient.ScenePath)
            {
                SceneManager.LoadScene(OnlineDuelClient.ScenePath);
                return;
            }
        }
        if (scene.path != JujutsuDuel.Prototype.LocalDuelMenu.SelectionScene ||
            GameObject.Find("Online Mode Entry") != null ||
            !Application.CanStreamedLevelBeLoaded(OnlineDuelClient.ScenePath))
            return;
        var menu = UnityEngine.Object.FindAnyObjectByType<JujutsuDuel.Prototype.LocalDuelMenu>();
        if (menu == null)
            return;
        var root = new GameObject("Online Mode Entry", typeof(RectTransform), typeof(Image), typeof(Button));
        root.transform.SetParent(menu.transform, false);
        var rect = root.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-24, -24);
        rect.sizeDelta = new Vector2(240, 48);
        root.GetComponent<Image>().color = new Color(.12f, .23f, .30f);
        var text =
            new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(root.transform, false);
        var tr = text.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = tr.offsetMax = Vector2.zero;
        text.font = menu.status.font;
        text.fontSize = 20;
        text.alignment = TextAlignmentOptions.Center;
        text.text = "온라인 대전";
        text.raycastTarget = false;
        root.GetComponent<Button>().onClick.AddListener(() => SceneManager.LoadScene(OnlineDuelClient.ScenePath));
    }
}
}
