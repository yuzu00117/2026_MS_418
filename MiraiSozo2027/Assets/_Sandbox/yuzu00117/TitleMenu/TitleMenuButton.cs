using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aura.Title
{
    // タイトルメニューの1つのボタン。選択中だけ波の画像を表示する。
    [RequireComponent(typeof(Selectable))]
    public class TitleMenuButton : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        // 選択中だけ表示する波の画像。
        [SerializeField] private GameObject _selectedVisual;

        // 普段の灰色の帯（選択中は非表示）。
        [SerializeField] private Graphic _normalVisual;

        // 選択中に色と大きさを変える文字（未設定なら変えない）。
        [SerializeField] private Graphic _label;

        // 文字の色（非選択／選択中）と、選択中の拡大率。
        [SerializeField] private Color _labelNormalColor = Color.white;
        [SerializeField] private Color _labelSelectedColor = Color.white;
        [SerializeField] private float _labelSelectedScale = 1f;

        // 選択されたときに選択中の見た目にする。
        public void OnSelect(BaseEventData eventData)
        {
            SetSelected(true);
        }

        // 選択が外れたときに非選択の見た目に戻す。
        public void OnDeselect(BaseEventData eventData)
        {
            SetSelected(false);
        }

        // マウスを乗せたら選択状態にする。
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (EventSystem.current == null) return;

            var selectable = GetComponent<Selectable>();
            if (selectable != null && selectable.interactable)
            {
                EventSystem.current.SetSelectedGameObject(gameObject);
            }
        }

        // 起動時は非選択の見た目にしておく。
        private void Awake()
        {
            SetSelected(false);
        }

        // 無効化したときも非選択の見た目に戻す。
        private void OnDisable()
        {
            SetSelected(false);
        }

        // 選択状態に応じて見た目を切り替える。
        private void SetSelected(bool selected)
        {
            if (_selectedVisual != null) _selectedVisual.SetActive(selected);
            // 無効にするとマウスのクリックを受け取れなくなるので、透明にして隠す。
            if (_normalVisual != null) _normalVisual.canvasRenderer.SetAlpha(selected ? 0f : 1f);
            if (_label != null)
            {
                _label.color = selected ? _labelSelectedColor : _labelNormalColor;
                _label.rectTransform.localScale = Vector3.one * (selected ? _labelSelectedScale : 1f);
            }
        }
    }
}
