using Aura.Inspector;
using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 感圧板（PressurePlate）が起動している間、ボタンの見た目と床を沈めるギミック
    /// ボタンの GameObject に付ける。起動すると「沈む深さ」だけ下がり、止まると元の高さに戻る
    /// この部品を外すか無効にすると、ボタンは元の高さのまま動かない（無効にしたときは元の高さに戻す）
    /// ボタンには Rigidbody を付けない（付けると、感圧板のトリガーがボタン自身を載った物として数えてしまう）
    /// 「沈んだら光らせる」を ON にすると、沈んだ深さに合わせてボタンを光らせる（マテリアルの Emission を ON にしておく）
    [DisallowMultipleComponent]
    public sealed class PressurePlateButton : MonoBehaviour
    {
        [InspectorLabel("感圧板")]
        [Tooltip("起動しているかを見る PressurePlate。空なら、親の GameObject から探す")]
        [SerializeField] private PressurePlate _plate;  ///< 起動しているかを見る感圧板

        [InspectorLabel("沈む深さ")]
        [Tooltip("起動したときに下がる距離（親から見た長さ。親を 2 倍にすると 2 倍沈む）")]
        [SerializeField, Min(0.0f)] private float _sinkDepth = 0.05f;  ///< 起動したときに下がる距離

        [InspectorLabel("沈む速さ")]
        [Tooltip("1 秒あたりに動く距離（親から見た長さ）。戻るときも同じ速さ")]
        [SerializeField, Min(0.001f)] private float _speed = 0.5f;  ///< 1 秒あたりに動く距離

        [InspectorLabel("沈んだら光らせる")]
        [Tooltip("ON にすると、沈んだ深さに合わせてボタンを光らせる（沈み切ると「光の色」になる）。OFF なら光らせない")]
        [SerializeField] private bool _isGlowEnabled = false;  ///< 沈んだら光らせるか

        [InspectorLabel("光らせる見た目")]
        [Tooltip("発光色を変える Renderer。空なら、この GameObject に付いたものを使う。マテリアルの Emission（トゥーンなら Use Emission）を ON にし、発光色は黒にしておく")]
        [SerializeField] private Renderer _glowRenderer;  ///< 発光色を変える Renderer

        [InspectorLabel("光の色")]
        [Tooltip("沈み切ったときの発光の色。途中は沈んだ深さに合わせて明るくなる")]
        [SerializeField, ColorUsage(false, true)] private Color _glowColor = new Color(1.0f, 0.3f, 0.2f);  ///< 沈み切ったときの発光の色

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");  ///< 発光色

        private MaterialPropertyBlock _block;
        private float _glowRatio = -1.0f;    ///< 今の光の割合（0〜1）。-1 はまだ塗っていない
        private Vector3 _restLocalPosition;  ///< 沈んでいないときの位置（親から見た位置）
        private bool _hasRestPosition;       ///< 沈んでいないときの位置を覚えたか

        /// @brief 今、どれだけ沈んでいるか（0 なら沈んでいない。「沈む深さ」で止まる）
        public float CurrentDepth => _hasRestPosition ? _restLocalPosition.y - transform.localPosition.y : 0.0f;

        private void Awake()
        {
            if (_plate == null)
            {
                _plate = GetComponentInParent<PressurePlate>();
                if (_plate == null && transform.parent != null)
                {
                    _plate = transform.parent.GetComponentInChildren<PressurePlate>();
                }
            }
            if (_glowRenderer == null)
            {
                _glowRenderer = GetComponent<Renderer>();
            }
            _restLocalPosition = transform.localPosition;
            _hasRestPosition = true;
        }

        private void FixedUpdate()
        {
            // コライダーも一緒に動かすので、物理の更新に合わせて動かす
            bool isPressed = _plate != null && _plate.isActiveAndEnabled && _plate.IsActive;
            Vector3 target = isPressed ? _restLocalPosition + Vector3.down * _sinkDepth : _restLocalPosition;
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, target, _speed * Time.fixedDeltaTime);
            UpdateGlow();
        }

        private void OnDisable()
        {
            // 無効にしたら沈んだまま止まらないよう、元の高さに戻す
            if (_hasRestPosition)
            {
                transform.localPosition = _restLocalPosition;
            }
            ClearGlow();
        }

        /// @brief 沈んだ深さに合わせて、ボタンの発光色を変える
        private void UpdateGlow()
        {
            if (!_isGlowEnabled || _glowRenderer == null)
            {
                ClearGlow();
                return;
            }
            float ratio = _sinkDepth > 0.0f ? Mathf.Clamp01(CurrentDepth / _sinkDepth) : (_plate != null && _plate.IsActive ? 1.0f : 0.0f);
            if (Mathf.Approximately(ratio, _glowRatio))
            {
                return;
            }
            _glowRatio = ratio;
            // MaterialPropertyBlock はフィールドの初期化では作れないので、使うときに作る
            _block ??= new MaterialPropertyBlock();
            _glowRenderer.GetPropertyBlock(_block);
            _block.SetColor(EmissionColorId, _glowColor * ratio);
            _glowRenderer.SetPropertyBlock(_block);
        }

        /// @brief 光らせた色を消し、マテリアルの色に戻す
        private void ClearGlow()
        {
            if (_glowRatio < 0.0f || _glowRenderer == null)
            {
                return;
            }
            _glowRatio = -1.0f;
            _glowRenderer.SetPropertyBlock(null);
        }
    }
}
