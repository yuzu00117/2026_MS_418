using System;
using System.Collections.Generic;
using Aura.Entities;
using Aura.ObjectInfo;
using Aura.Wave;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// ビームの種類（電磁波／超音波）を並べ、今選んでいる種類を目立たせる（下中央のビームの両側の丸）。
    /// 見た目は種類ごとの画像と「選んでいる印」を差し替えるだけで変えられる
    /// </summary>
    public class BeamKindSelectorUI : PlayerHudElement
    {
        [Serializable]
        private class KindSlot
        {
            [Tooltip("このスロットが表す波の種類")]
            [SerializeField, FormerlySerializedAs("Kind")] private WaveKind _kind = WaveKind.Electromagnetic;

            [Tooltip("種類のアイコン")]
            [SerializeField, FormerlySerializedAs("Icon")] private Image _icon;

            [Tooltip("種類のアイコンの画像。空ならアイコンに置いた画像のまま")]
            [SerializeField, FormerlySerializedAs("Sprite")] private Sprite _sprite;

            [Tooltip("選んでいるときだけ出す物（白い枠など）。空でもよい")]
            [SerializeField, FormerlySerializedAs("SelectedMark")] private GameObject _selectedMark;

            public WaveKind Kind => _kind;
            public Image Icon => _icon;
            public Sprite Sprite => _sprite;
            public GameObject SelectedMark => _selectedMark;

            [NonSerialized] public Color BaseColor;
        }

        [Tooltip("並べる種類のスロット")]
        [SerializeField] private List<KindSlot> _slots = new List<KindSlot>();

        [Tooltip("選んでいるスロットの大きさの倍率")]
        [SerializeField, Min(0.1f)] private float _selectedScale = 1.15f;

        [Tooltip("選んでいないスロットの大きさの倍率")]
        [SerializeField, Min(0.1f)] private float _unselectedScale = 1f;

        [Tooltip("選んでいないスロットに掛ける色（暗くするなど）")]
        [SerializeField] private Color _unselectedTint = new Color(1f, 1f, 1f, 0.75f);

        [Tooltip("大きさが切り替わる速さ。大きいほど速い。0 ならすぐ切り替える")]
        [SerializeField, Min(0f)] private float _scaleSharpness = 14f;

        private WaveEmitter _emitter;
        private WaveKind _selectedKind;
        private bool _hasSelection;

        private void Awake()
        {
            foreach (KindSlot slot in _slots)
            {
                if (slot.Icon == null)
                {
                    continue;
                }
                if (slot.Sprite != null)
                {
                    slot.Icon.sprite = slot.Sprite;
                }
                slot.BaseColor = slot.Icon.color;
            }
        }

        protected override void BindPlayer(Player player)
        {
            _emitter = player.GetComponentInChildren<WaveEmitter>();
            if (_emitter == null)
            {
                return;
            }
            _emitter.WaveKindChanged += HandleWaveKindChanged;
            BeamSourceInfo source = _emitter.CurrentSource;
            if (source != null)
            {
                Select(source.WaveKind, isImmediate: true);
            }
        }

        protected override void UnbindPlayer(Player player)
        {
            if (_emitter != null)
            {
                _emitter.WaveKindChanged -= HandleWaveKindChanged;
                _emitter = null;
            }
        }

        private void HandleWaveKindChanged(WaveKind kind)
        {
            Select(kind, isImmediate: false);
        }

        private void Select(WaveKind kind, bool isImmediate)
        {
            _selectedKind = kind;
            _hasSelection = true;
            foreach (KindSlot slot in _slots)
            {
                bool isSelected = slot.Kind == kind;
                if (slot.SelectedMark != null)
                {
                    slot.SelectedMark.SetActive(isSelected);
                }
                if (slot.Icon != null)
                {
                    slot.Icon.color = isSelected ? slot.BaseColor : slot.BaseColor * _unselectedTint;
                    if (isImmediate)
                    {
                        float scale = isSelected ? _selectedScale : _unselectedScale;
                        slot.Icon.rectTransform.localScale = new Vector3(scale, scale, 1f);
                    }
                }
            }
        }

        private void Update()
        {
            if (!_hasSelection)
            {
                return;
            }
            float rate = _scaleSharpness <= 0f ? 1f : 1f - Mathf.Exp(-_scaleSharpness * Time.unscaledDeltaTime);
            foreach (KindSlot slot in _slots)
            {
                if (slot.Icon == null)
                {
                    continue;
                }
                float target = slot.Kind == _selectedKind ? _selectedScale : _unselectedScale;
                Vector3 current = slot.Icon.rectTransform.localScale;
                float scale = Mathf.Lerp(current.x, target, rate);
                slot.Icon.rectTransform.localScale = new Vector3(scale, scale, 1f);
            }
        }
    }
}
