using UnityEngine;

namespace Aura.StageSelect
{
    /// <summary>
    /// 3Dワールド上に配置する1ステージ分のエントリー用ノード。
    /// 見た目（3Dモデル or ビルボード）は _visualRoot の子に配置することで差し替えを容易にする。
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class StageNode : MonoBehaviour
    {
        private const float DefaultVisualLerpSpeed = 10f;

        [Header("Data")]
        [Tooltip("このノードが表すステージデータ")]
        [SerializeField] private StageData _stageData;

        [Header("Anchors")]
        [Tooltip("カメラが寄ったときの配置・向きを示すアンカー（未指定時はノード位置＋デフォルトオフセットを使用）")]
        [SerializeField] private Transform _focusCameraAnchor;

        [Tooltip("選択中カーソルや簡易ステージ名を追従させる頭上アンカー（未指定時は自身の位置を使用）")]
        [SerializeField] private Transform _markerAnchor;

        [Header("Visual Feedback")]
        [Tooltip("拡大・浮遊アニメーションを適用する見た目ルート（未指定時は自身のTransform）")]
        [SerializeField] private Transform _visualRoot;

        [Tooltip("ハイライト／選択時に表示する演出用オブジェクト（リング・光柱等、任意）")]
        [SerializeField] private GameObject _highlightEffect;

        [Tooltip("未解放時に表示するロック演出オブジェクト（鍵アイコン等、任意）")]
        [SerializeField] private GameObject _lockedVisual;

        [Tooltip("クリア済み時に表示する演出オブジェクト（王冠・チェック等、任意）")]
        [SerializeField] private GameObject _clearedVisual;

        [Tooltip("ハイライト時の拡大倍率")]
        [SerializeField, Min(1f)] private float _highlightedScale = 1.15f;

        [Tooltip("ハイライト時の浮遊量（ローカルY）")]
        [SerializeField, Min(0f)] private float _floatHeight = 0.25f;

        [Tooltip("浮遊の揺れ幅と速度")]
        [SerializeField, Min(0f)] private float _bobAmplitude = 0.08f;
        [SerializeField, Min(0f)] private float _bobSpeed = 3.0f;

        private Vector3 _baseLocalPosition;
        private Vector3 _baseLocalScale;
        private bool _isHighlighted;
        private bool _isFocused;
        private bool _isUnlocked = true;
        private bool _isCleared;

        public StageData StageData => _stageData;
        public Transform FocusCameraAnchor => _focusCameraAnchor;
        public Vector3 MarkerWorldPosition => _markerAnchor != null ? _markerAnchor.position : transform.position;
        public bool IsUnlocked => _isUnlocked;
        public bool IsCleared => _isCleared;

        private void Awake()
        {
            if (_visualRoot == null)
            {
                _visualRoot = transform;
            }
            _baseLocalPosition = _visualRoot.localPosition;
            _baseLocalScale = _visualRoot.localScale;
            ApplyStaticVisuals();
        }

        private void Update()
        {
            if (_visualRoot == null) return;

            bool isActiveLook = _isHighlighted || _isFocused;
            Vector3 targetScale = isActiveLook ? _baseLocalScale * _highlightedScale : _baseLocalScale;
            Vector3 targetPos = _baseLocalPosition;

            if (isActiveLook)
            {
                float bob = Mathf.Sin(Time.unscaledTime * _bobSpeed) * _bobAmplitude;
                targetPos.y += _floatHeight + bob;
            }

            float t = 1f - Mathf.Exp(-DefaultVisualLerpSpeed * Time.unscaledDeltaTime);
            _visualRoot.localScale = Vector3.Lerp(_visualRoot.localScale, targetScale, t);
            _visualRoot.localPosition = Vector3.Lerp(_visualRoot.localPosition, targetPos, t);
        }

        public void SetProgressState(bool isUnlocked, bool isCleared)
        {
            _isUnlocked = isUnlocked;
            _isCleared = isCleared;
            ApplyStaticVisuals();
        }

        public void SetHighlighted(bool isHighlighted)
        {
            _isHighlighted = isHighlighted;
            ApplyStaticVisuals();
        }

        public void SetFocused(bool isFocused)
        {
            _isFocused = isFocused;
            ApplyStaticVisuals();
        }

        private void ApplyStaticVisuals()
        {
            if (_highlightEffect != null)
            {
                _highlightEffect.SetActive(_isHighlighted || _isFocused);
            }
            if (_lockedVisual != null)
            {
                _lockedVisual.SetActive(!_isUnlocked);
            }
            if (_clearedVisual != null)
            {
                _clearedVisual.SetActive(_isCleared);
            }
        }
    }
}
