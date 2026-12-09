using UnityEngine;

namespace Aura.Core
{
    /// <summary>
    /// このコンポーネントが有効（activeInHierarchy && enabled）な間、GameManager のポーズ／オプション起動を禁止する。
    /// タイトル画面、カットシーン、リザルトUI、Timeline の Activation Track などにアタッチして使用する。
    /// </summary>
    public class PauseBlocker : MonoBehaviour
    {
        [Tooltip("有効化された瞬間にすでにポーズが開いていた場合、強制的にポーズを閉じるか")]
        [SerializeField] private bool _forceResumeOnBlock = false;

        private bool _isRegistered;

        private void OnEnable()
        {
            RegisterBlocker();
        }

        private void Start()
        {
            // 実行順の都合で OnEnable 時に GameManager が未初期化だった場合の保険
            if (!_isRegistered)
            {
                RegisterBlocker();
            }
        }

        private void OnDisable()
        {
            UnregisterBlocker();
        }

        private void OnDestroy()
        {
            UnregisterBlocker();
        }

        private void RegisterBlocker()
        {
            if (_isRegistered || GameManager.Instance == null) return;

            GameManager.Instance.AddPauseBlocker(this, _forceResumeOnBlock);
            _isRegistered = true;
        }

        private void UnregisterBlocker()
        {
            if (!_isRegistered) return;

            if (GameManager.Instance != null)
            {
                GameManager.Instance.RemovePauseBlocker(this);
            }
            _isRegistered = false;
        }
    }
}
