using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aura.UI
{
    /// <summary>
    /// 選択中（フォーカス中／マウスホバー中）にボタン全体を滑らかに拡大表示する UI コンポーネント。
    /// Time.unscaledDeltaTime で補間するため、ポーズ中・リザルト表示中も動作する。
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public class UIButtonScaleOnSelect : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        private const float DefaultNormalScale = 1.0f;
        private const float DefaultSelectedScale = 1.12f;
        private const float DefaultScaleTransitionDuration = 0.12f;
        private const float MinScaleMultiplier = 0.1f;

        [Header("Scale Settings")]
        [Tooltip("非選択時のスケール倍率")]
        [SerializeField, Min(MinScaleMultiplier)] private float _normalScale = DefaultNormalScale;

        [Tooltip("選択時のスケール倍率")]
        [SerializeField, Min(MinScaleMultiplier)] private float _selectedScale = DefaultSelectedScale;

        [Tooltip("通常サイズ⇔選択サイズへ変化する時間（秒）。0 で即時反映")]
        [SerializeField, Min(0f)] private float _scaleTransitionDuration = DefaultScaleTransitionDuration;

        [Tooltip("マウスカーソルを乗せたときに EventSystem の選択状態へ切り替えるか")]
        [SerializeField] private bool _isSelectingOnPointerEnter = true;

        private Selectable _selectable;
        private Vector3 _baseScale = Vector3.one;
        private float _currentScaleMultiplier = DefaultNormalScale;
        private bool _isSelected;
        private bool _hasCapturedBaseScale;

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();
            CaptureBaseScaleOnce();
        }

        private void OnEnable()
        {
            CaptureBaseScaleOnce();
            _isSelected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
            ApplyScaleImmediate();
        }

        private void OnDisable()
        {
            _isSelected = false;
            ApplyScaleImmediate();
        }

        private void Update()
        {
            float targetScale = _isSelected ? _selectedScale : _normalScale;
            if (Mathf.Approximately(_currentScaleMultiplier, targetScale))
            {
                return;
            }

            if (_scaleTransitionDuration <= 0f)
            {
                _currentScaleMultiplier = targetScale;
            }
            else
            {
                float delta = Mathf.Abs(_selectedScale - _normalScale);
                if (delta <= 0f)
                {
                    _currentScaleMultiplier = targetScale;
                }
                else
                {
                    float speed = delta / _scaleTransitionDuration;
                    _currentScaleMultiplier = Mathf.MoveTowards(_currentScaleMultiplier, targetScale, speed * Time.unscaledDeltaTime);
                }
            }

            ApplyCurrentScale();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _isSelected = true;
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!_isSelectingOnPointerEnter || EventSystem.current == null)
            {
                return;
            }

            if (_selectable == null)
            {
                _selectable = GetComponent<Selectable>();
            }

            if (_selectable != null && _selectable.interactable)
            {
                EventSystem.current.SetSelectedGameObject(gameObject);
            }
        }

        private void CaptureBaseScaleOnce()
        {
            if (_hasCapturedBaseScale)
            {
                return;
            }

            _baseScale = transform.localScale;
            _hasCapturedBaseScale = true;
        }

        private void ApplyScaleImmediate()
        {
            _currentScaleMultiplier = _isSelected ? _selectedScale : _normalScale;
            ApplyCurrentScale();
        }

        private void ApplyCurrentScale()
        {
            transform.localScale = _baseScale * _currentScaleMultiplier;
        }
    }
}
