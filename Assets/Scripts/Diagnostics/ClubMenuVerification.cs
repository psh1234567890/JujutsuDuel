#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using JujutsuDuel.NgoPrototype;
using JujutsuDuel.Prototype;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JujutsuDuel.Diagnostics
{
    internal sealed class ClubMenuVerification : MonoBehaviour
    {
        private string folder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            const string prefix = "--club-menu-qa=";
            string arg = Environment.GetCommandLineArgs().FirstOrDefault(value => value.StartsWith(prefix, StringComparison.Ordinal));
            if (arg == null) return;
            Application.runInBackground = true;
            var runner = new GameObject("Combined menu verification").AddComponent<ClubMenuVerification>();
            runner.folder = Path.GetFullPath(arg.Substring(prefix.Length));
            DontDestroyOnLoad(runner.gameObject);
        }

        private IEnumerator Start()
        {
            yield return null;
            Directory.CreateDirectory(folder);
            var selection = FindAnyObjectByType<LocalDuelMenu>();
            if (!Check("Initial scene opens main menu", selection != null && Click(selection.transform, "Main menu/Controls")))
                yield break;
            if (!Check("Controls can return to title", Click(selection.transform, "Controls guide/Close controls")))
                yield break;
            yield return Capture("main-menu");
            if (!Check("Local mode opens character selection", Click(selection.transform, "Main menu/Local battle")
                && selection.gojoButton.gameObject.activeInHierarchy && selection.sukunaButton.gameObject.activeInHierarchy))
                yield break;
            yield return Capture("character-select");
            if (!Check("Character selection can return to title", Click(selection.transform, "Return to title")))
                yield break;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!Check("Online button opens the lobby", Click(selection.transform, "Main menu/Online battle"))) yield break;
                yield return WaitForScene(DuelNgoLobby.ArenaScene);
                var lobby = FindAnyObjectByType<DuelNgoLobby>();
                if (!Check("An idle NGO lobby is available", lobby != null && !NetworkManager.Singleton.IsListening))
                    yield break;
                if (attempt == 0) yield return Capture("online-lobby");
                if (!Check("Lobby returns to main menu", lobby.TryReturnToMainMenu())) yield break;
                yield return WaitForScene(LocalDuelMenu.SelectionScene);
                selection = FindAnyObjectByType<LocalDuelMenu>();
                if (!Check("No network manager survives return", selection != null && NetworkManager.Singleton == null))
                    yield break;
            }
            if (!Check("Gojo can be selected from main menu", Click(selection.transform, "Main menu/Local battle")
                && Click(selection.transform, "Selection content/Choose Gojo")))
                yield break;
            yield return WaitForScene(LocalDuelMenu.GojoScene);
            if (!Check("Gojo AI battle loaded", SceneManager.GetActiveScene().path == LocalDuelMenu.GojoScene
                && FindAnyObjectByType<LocalDuelNavigation>() != null)) yield break;
            yield return Capture("local-match");
            File.WriteAllText(Path.Combine(folder, "result.txt"), "PASS");
            Debug.Log("[Club QA] PASS complete");
            Application.Quit();
        }

        private static IEnumerator WaitForScene(string path)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (SceneManager.GetActiveScene().path != path && Time.realtimeSinceStartup < deadline) yield return null;
            yield return null;
        }

        private IEnumerator Capture(string name)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            yield return new WaitForSecondsRealtime(.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return new WaitForSecondsRealtime(.6f);
        }

        private static bool Click(Transform root, string path)
        {
            var button = root.Find(path)?.GetComponent<Button>();
            if (button == null || !button.gameObject.activeInHierarchy || !button.interactable) return false;
            button.onClick.Invoke();
            return true;
        }

        private static bool Check(string name, bool pass)
        {
            Debug.Log("[Club QA] " + (pass ? "PASS " : "FAIL ") + name);
            if (!pass) Application.Quit(1);
            return pass;
        }
    }
}
#endif
