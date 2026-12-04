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
            if (_normalVisual != null) _normalVisual.enabled = !selected;
        }
    }
}
