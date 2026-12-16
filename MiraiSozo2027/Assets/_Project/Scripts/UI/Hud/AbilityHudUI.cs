using System;
using System.Collections.Generic;
using Aura.Entities;
using Aura.PlayerControl;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// アビリティ（ビーム・念力・エコロケ）のアイコンを並べる（下中央と右下）。
    /// ふだんは全部のアイコンを右下の「待機の枠」に並べ、使い始めたアビリティだけを下中央の「使用中の枠」へ動かして展開する。
    /// 使い終わると右下へ戻る。使えないアビリティは、暗くする・×印を出す（どちらか、または両方）で示す。
    /// 位置と大きさは、空の枠（RectTransform）を置いて決める。アイコンは枠の位置へ動き、枠の大きさに合わせて拡大・縮小する
    /// </summary>
    public class AbilityHudUI : PlayerHudElement
    {
        /// <summary>使えないアビリティの見せ方。両方選んでもよい</summary>
        [Flags]
        public enum UnavailableStyle
        {
            [InspectorName("何もしない")]
            None = 0,
            [InspectorName("暗くする")]
            Dim = 1 << 0,
            [InspectorName("×印を出す")]
            Mark = 1 << 1,
        }

        [Serializable]
        private class AbilityIcon
        {
            [Tooltip("このアイコンが表すアビリティ")]
            public PlayerAbility Ability = PlayerAbility.Wave;

            [Tooltip("動かすアイコン（アイコンの画像や、展開したときに出す物をまとめた親）")]
            public RectTransform Icon;

            [Tooltip("使用中の枠にいる間だけ出す物（ビームの種類の丸など）。空でもよい")]
            public GameObject ExpandedObject;

            [Tooltip("待機の枠にいる間だけ出す物（キーの案内など）。空でもよい")]
            public GameObject CollapsedObject;

            [Tooltip("使えないときに出す物（×印など）。空でもよい")]
            public GameObject UnavailableMark;

            [Tooltip("使えないときに暗くする画像。空ならアイコンの下にある画像すべて（×印の分は除く）")]
            public Graphic[] DimTargets;

            [NonSerialized] public Graphic[] ResolvedDimTargets;
            [NonSerialized] public Color[] BaseColors;
            [NonSerialized] public Vector2 BaseSize;
            [NonSerialized] public RectTransform TargetSlot;
            [NonSerialized] public bool IsPlaced;
            [NonSerialized] public int AppliedAvailability = -1;
        }

        [Header("アイコン")]
        [Tooltip("並べるアビリティのアイコン。上から順に、待機の枠へ詰めて並べる")]
        [SerializeField] private List<AbilityIcon> _abilities = new List<AbilityIcon>();

        [Header("枠（空の RectTransform を置いて位置と大きさを決める）")]
        [Tooltip("使用中のアビリティが動いてくる枠（下中央）")]
        [SerializeField] private RectTransform _activeSlot;

        [Tooltip("使っていないアビリティを並べる枠（右下）。上から順に詰めて使う。アビリティの数だけ置く")]
        [SerializeField] private RectTransform[] _idleSlots;

        [Header("使えないときの見せ方")]
        [Tooltip("使えないアビリティの見せ方。デザイン案に合わせて切り替える")]
        [SerializeField] private UnavailableStyle _unavailableStyle = UnavailableStyle.Dim | UnavailableStyle.Mark;

        [Tooltip("「暗くする」のときに掛ける色")]
        [SerializeField] private Color _unavailableTint = new Color(0.35f, 0.35f, 0.35f, 0.8f);

        [Header("動き")]
        [Tooltip("枠の間を動く速さ。大きいほど速い。0 ならすぐ移る")]
        [SerializeField, Min(0f)] private float _moveSharpness = 14f;

        [Tooltip("使い終わってから右下へ戻るまでの時間（秒）。連打で行ったり来たりしないようにする")]
        [SerializeField, Min(0f)] private float _returnDelay = 0.4f;

        private PlayerAbilityLock _abilityLock;
        private AbilityIcon _activeIcon;
        private float _lastInUseTime;

        private void Awake()
        {
            foreach (AbilityIcon entry in _abilities)
            {
                if (entry.Icon == null)
                {
                    continue;
                }
                entry.BaseSize = entry.Icon.rect.size;
                entry.AppliedAvailability = -1;
                entry.ResolvedDimTargets = ResolveDimTargets(entry);
                entry.BaseColors = new Color[entry.ResolvedDimTargets.Length];
                for (int i = 0; i < entry.ResolvedDimTargets.Length; i++)
                {
                    entry.BaseColors[i] = entry.ResolvedDimTargets[i].color;
                }
            }
        }

        // 暗くする画像が指定されていなければ、アイコンの下の画像をすべて使う（×印は暗くしない）
        private static Graphic[] ResolveDimTargets(AbilityIcon entry)
        {
            if (entry.DimTargets != null && entry.DimTargets.Length > 0)
            {
                return entry.DimTargets;
            }
            var targets = new List<Graphic>();
            foreach (Graphic graphic in entry.Icon.GetComponentsInChildren<Graphic>(true))
            {
                // ×印は暗くしない。展開したときに出す物は使用中の枠にいる間だけ出て、色はそれぞれの部品が決めるので触らない
                if (IsUnder(graphic, entry.UnavailableMark) || IsUnder(graphic, entry.ExpandedObject))
                {
                    continue;
                }
                targets.Add(graphic);
            }
            return targets.ToArray();
        }

        private static bool IsUnder(Graphic graphic, GameObject root)
        {
            return root != null && graphic.transform.IsChildOf(root.transform);
        }

        protected override void BindPlayer(Player player)
        {
            _abilityLock = player.GetComponentInChildren<PlayerAbilityLock>();
            _activeIcon = null;
            foreach (AbilityIcon entry in _abilities)
            {
                entry.IsPlaced = false;
            }
        }

        protected override void UnbindPlayer(Player player)
        {
            _abilityLock = null;
        }

        private void Update()
        {
            UpdateActiveIcon();
            AssignSlots();

            float rate = _moveSharpness <= 0f ? 1f : 1f - Mathf.Exp(-_moveSharpness * Time.unscaledDeltaTime);
            foreach (AbilityIcon entry in _abilities)
            {
                if (entry.Icon == null)
                {
                    continue;
                }
                bool isActive = entry == _activeIcon;
                SetActiveSafe(entry.ExpandedObject, isActive);
                SetActiveSafe(entry.CollapsedObject, !isActive);
                ApplyAvailability(entry, isActive || IsAvailable(entry.Ability));
                MoveToSlot(entry, rate);
            }
        }

        // 使用中のアビリティを決める。使い終わっても少しの間は使用中の枠に残す
        private void UpdateActiveIcon()
        {
            AbilityIcon inUse = null;
            if (_abilityLock != null)
            {
                // すでに使用中の枠にいるアビリティを優先し、同時に使っているときに入れ替わり続けないようにする
                if (_activeIcon != null && _abilityLock.IsInUse(_activeIcon.Ability))
                {
                    inUse = _activeIcon;
                }
                else
                {
                    foreach (AbilityIcon entry in _abilities)
                    {
                        if (entry.Icon != null && _abilityLock.IsInUse(entry.Ability))
                        {
                            inUse = entry;
                            break;
                        }
                    }
                }
            }

            if (inUse != null)
            {
                _activeIcon = inUse;
                _lastInUseTime = Time.unscaledTime;
            }
            else if (_activeIcon != null && Time.unscaledTime - _lastInUseTime >= _returnDelay)
            {
                _activeIcon = null;
            }
        }

        // 使用中のアビリティは使用中の枠へ、それ以外は待機の枠へ上から詰めて割り当てる
        private void AssignSlots()
        {
            int idleIndex = 0;
            foreach (AbilityIcon entry in _abilities)
            {
                if (entry.Icon == null)
                {
                    continue;
                }
                if (entry == _activeIcon && _activeSlot != null)
                {
                    entry.TargetSlot = _activeSlot;
                    continue;
                }
                entry.TargetSlot = _idleSlots != null && idleIndex < _idleSlots.Length ? _idleSlots[idleIndex] : null;
                idleIndex++;
            }
        }

        private void MoveToSlot(AbilityIcon entry, float rate)
        {
            RectTransform slot = entry.TargetSlot;
            if (slot == null)
            {
                return;
            }
            // 枠の中心へ動かし、枠の大きさに収まるように縦横同じ倍率で拡大・縮小する
            Vector3 targetPosition = slot.TransformPoint(slot.rect.center);
            Vector2 slotSize = Vector2.Scale(slot.rect.size, (Vector2)slot.lossyScale);
            Vector3 parentScale = entry.Icon.parent != null ? entry.Icon.parent.lossyScale : Vector3.one;
            float targetScale = 1f;
            if (entry.BaseSize.x > 0f && entry.BaseSize.y > 0f && parentScale.x > 0f && parentScale.y > 0f)
            {
                targetScale = Mathf.Min(slotSize.x / (entry.BaseSize.x * parentScale.x), slotSize.y / (entry.BaseSize.y * parentScale.y));
            }

            if (!entry.IsPlaced)
            {
                // 最初はアニメーションさせずに置く（ステージ開始時に画面の端から飛んでこないように）
                entry.Icon.position = targetPosition;
                entry.Icon.localScale = new Vector3(targetScale, targetScale, 1f);
                entry.IsPlaced = true;
                return;
            }
            entry.Icon.position = Vector3.Lerp(entry.Icon.position, targetPosition, rate);
            float scale = Mathf.Lerp(entry.Icon.localScale.x, targetScale, rate);
            entry.Icon.localScale = new Vector3(scale, scale, 1f);
        }

        // 同時に使えない能力の使用中や、念力の使用中のビームなど、今始められないアビリティは false
        private bool IsAvailable(PlayerAbility ability)
        {
            if (_abilityLock == null)
            {
                return true;
            }
            if (!_abilityLock.CanUse(ability))
            {
                return false;
            }
            // PlayerController は、念力の使用中はビームを撃たせない（PlayerAbilityLock の組み合わせとは別の決まり）
            return ability != PlayerAbility.Wave || !_abilityLock.IsInUse(PlayerAbility.Phononkinesis);
        }

        private void ApplyAvailability(AbilityIcon entry, bool isAvailable)
        {
            // 変わったときだけ色を書き換える（毎フレーム書くと、ほかの部品が付けた色の変化を上書きしてしまう）
            int state = isAvailable ? 1 : 0;
            if (entry.AppliedAvailability == state)
            {
                return;
            }
            entry.AppliedAvailability = state;

            bool isDimmed = !isAvailable && (_unavailableStyle & UnavailableStyle.Dim) != 0;
            for (int i = 0; i < entry.ResolvedDimTargets.Length; i++)
            {
                Graphic graphic = entry.ResolvedDimTargets[i];
                if (graphic != null)
                {
                    graphic.color = isDimmed ? entry.BaseColors[i] * _unavailableTint : entry.BaseColors[i];
                }
            }
            SetActiveSafe(entry.UnavailableMark, !isAvailable && (_unavailableStyle & UnavailableStyle.Mark) != 0);
        }

        private static void SetActiveSafe(GameObject target, bool isActive)
        {
            if (target != null && target.activeSelf != isActive)
            {
                target.SetActive(isActive);
            }
        }
    }
}
