using Aura.Core;
using Aura.UI.Options;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aura.UI
{
    // タイトル画面のメニュー。最初のボタンの選択と設定画面の開閉を扱う。
    public class TitleMenu : MonoBehaviour
    {
        // 最初に選ぶボタン。
        [SerializeField] private Selectable _firstSelected;

        // 本編で隠したカーソルを表示する。GameManager がシーン読み込み時にカーソルを戻すので、その後の Start で行う。
        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            // タイトルではESCでポーズ画面を開かせない。
            if (GameManager.Instance != null) GameManager.Instance.AddPauseBlocker(this);
            // ステージから戻るとUI入力が無効のままなので、設定画面をBボタンや右クリックで閉じられるよう有効にする。
            GameManager.Actions?.UI.Enable();
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null) GameManager.Instance.RemovePauseBlocker(this);
        }

        // 何も選択されていないとき、最初のボタンを選び直す。
        private void Update()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null) return;

            var current = eventSystem.currentSelectedGameObject;
            if (current != null && current.activeInHierarchy) return;

            // 設定画面を開いている間はタイトルの選択を奪わない。
            if (InGameOptionMenu.Instance != null && InGameOptionMenu.Instance.IsOpen) return;

            if (_firstSelected == null) return;
            _firstSelected.Select();
        }

        // 設定画面を開く。
        public void OpenOptions()
        {
            if (InGameOptionMenu.Instance == null)
            {
                Debug.LogWarning("設定画面がありません。シーンに PF_GameManager を置いてください。");
                return;
            }

            InGameOptionMenu.Instance.OpenStandaloneOptions();
        }

        // ゲームを終了する。
        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
