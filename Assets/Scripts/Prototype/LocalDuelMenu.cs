using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class LocalDuelMenu : MonoBehaviour
    {
        public const string SelectionScene = "Assets/Scenes/LocalDuelSelect.unity";
        public const string GojoScene = "Assets/Scenes/LocalDuelGojo.unity";
        public const string SukunaScene = "Assets/Scenes/LocalDuelSukuna.unity";

        public Button gojoButton, sukunaButton;
        public TMP_Text status;
        public bool IsLoading { get; private set; }

        private void OnEnable()
        {
            if (gojoButton != null) gojoButton.onClick.AddListener(ChooseGojo);
            if (sukunaButton != null) sukunaButton.onClick.AddListener(ChooseSukuna);
        }

        private void OnDisable()
        {
            if (gojoButton != null) gojoButton.onClick.RemoveListener(ChooseGojo);
            if (sukunaButton != null) sukunaButton.onClick.RemoveListener(ChooseSukuna);
        }

        private void ChooseGojo() { TryStart(CombatCharacter.Gojo); }
        private void ChooseSukuna() { TryStart(CombatCharacter.Sukuna); }

        public bool TryStart(CombatCharacter character)
        {
            if (!isActiveAndEnabled || IsLoading
                || (character != CombatCharacter.Gojo && character != CombatCharacter.Sukuna)) return false;
            string path = character == CombatCharacter.Gojo ? GojoScene : SukunaScene;
            if (!Application.CanStreamedLevelBeLoaded(path))
            {
                if (status != null) status.text = "대전 화면을 불러올 수 없습니다";
                return false;
            }
            IsLoading = true;
            try
            {
                if (SceneManager.LoadSceneAsync(path, LoadSceneMode.Single) == null)
                {
                    IsLoading = false;
                    return false;
                }
            }
            catch (System.Exception error)
            {
                IsLoading = false;
                if (status != null) status.text = "대전을 시작하지 못했습니다";
                Debug.LogWarning("Local duel start failed: " + error.Message, this);
                return false;
            }
            if (gojoButton != null) gojoButton.interactable = false;
            if (sukunaButton != null) sukunaButton.interactable = false;
            if (status != null) status.text = "대전을 준비하는 중...";
            return true;
        }
    }
}
