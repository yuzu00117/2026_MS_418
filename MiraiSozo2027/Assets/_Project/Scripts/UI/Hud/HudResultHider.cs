using Aura.Stage;
using UnityEngine;

namespace Aura.UI.Hud
{
    /// <summary>
    /// リザルトが出たら HUD を消す。HUD のいちばん上（HUD オブジェクト）に付ける。
    /// 子の部品はそのまま動かしておき、この CanvasGroup の濃さだけで隠す（子の部品が自分で濃さを変えていても、まとめて消える）
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class HudResultHider : MonoBehaviour
    {
        // フェードはだんだん近づくだけで目標にぴったり届かないので、ここまで近づいたら目標の値にそろえる
        private const float FadeSnapThreshold = 0.01f;

        [Tooltip("見る StageManager。空なら StageManager.Current を使う")]
        [SerializeField] private StageManager _stageManager;

        [Tooltip("消えるときの速さ。大きいほど速い。0 ならすぐ消す")]
        [SerializeField, Min(0f)] private float _fadeSharpness = 12f;

        private CanvasGroup _canvasGroup;
        private StageManager _boundManager;
        private StageManager _lastManager; // 無効→有効にされても、同じステージの間は消したままにするため
        private bool _isHidden;

        private void Awake()
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }

        private void OnEnable()
        {
            TryBindManager();
        }

        private void Start()
        {
            // StageManager の Awake より先に OnEnable が来たときのために、もう一度探す
            TryBindManager();
        }

        private void OnDisable()
        {
            UnbindManager();
        }

        private void Update()
        {
            // ステージを読み直すと StageManager が作り直されるので、変わっていたら付け直す
            if (_stageManager == null && StageManager.Current != _boundManager)
            {
                TryBindManager();
            }

            float target = _isHidden ? 0f : 1f;
            if (Mathf.Approximately(_canvasGroup.alpha, target))
            {
                return;
            }
            // リザルト中は時間が止められることもあるので、止まらない時間で消す
            float rate = _fadeSharpness <= 0f ? 1f : 1f - Mathf.Exp(-_fadeSharpness * Time.unscaledDeltaTime);
            _canvasGroup.alpha = Mathf.Abs(_canvasGroup.alpha - target) < FadeSnapThreshold
                ? target
                : Mathf.Lerp(_canvasGroup.alpha, target, rate);
        }

        private void TryBindManager()
        {
            StageManager manager = _stageManager != null ? _stageManager : StageManager.Current;
            if (manager == _boundManager)
            {
                return;
            }
            UnbindManager();
            _boundManager = manager;
            // 新しいステージが始まったら、また出す
            if (manager != _lastManager)
            {
                _lastManager = manager;
                SetHidden(false, isImmediate: true);
            }
            if (_boundManager != null)
            {
                _boundManager.OnResultShown += HandleResultShown;
            }
        }

        private void UnbindManager()
        {
            if (_boundManager != null)
            {
                _boundManager.OnResultShown -= HandleResultShown;
                _boundManager = null;
            }
        }

        private void HandleResultShown()
        {
            SetHidden(true, isImmediate: _fadeSharpness <= 0f);
        }

        private void SetHidden(bool isHidden, bool isImmediate)
        {
            _isHidden = isHidden;
            // 消えている間は、HUD の中のボタンなどに触れないようにする
            _canvasGroup.blocksRaycasts = !isHidden;
            _canvasGroup.interactable = !isHidden;
            if (isImmediate)
            {
                _canvasGroup.alpha = isHidden ? 0f : 1f;
            }
        }
    }
}
