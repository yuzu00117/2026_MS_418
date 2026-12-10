using Aura.Inspector;
using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 感圧板（PressurePlate）が起動している間、ボタンの見た目と床を沈めるギミック
    /// ボタンの GameObject に付ける。起動すると「沈む深さ」だけ下がり、止まると元の高さに戻る
    /// この部品を外すか無効にすると、ボタンは元の高さのまま動かない（無効にしたときは元の高さに戻す）
    /// ボタンには Rigidbody を付けない（付けると、感圧板のトリガーがボタン自身を載った物として数えてしまう）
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
            _restLocalPosition = transform.localPosition;
            _hasRestPosition = true;
        }

        private void FixedUpdate()
        {
            // コライダーも一緒に動かすので、物理の更新に合わせて動かす
            bool isPressed = _plate != null && _plate.isActiveAndEnabled && _plate.IsActive;
            Vector3 target = isPressed ? _restLocalPosition + Vector3.down * _sinkDepth : _restLocalPosition;
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, target, _speed * Time.fixedDeltaTime);
        }

        private void OnDisable()
        {
            // 無効にしたら沈んだまま止まらないよう、元の高さに戻す
            if (_hasRestPosition)
            {
                transform.localPosition = _restLocalPosition;
            }
        }
    }
}
