using System;
using System.Collections.Generic;
using Aura.Entities;
using Aura.PlayerControl;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// アビリティ（ビーム・念力・エコロケ）のアイコンを並べる（下中央と右下）。
    /// 並べ方は「配置のパターン」で 3 通りから選ぶ（右下に待機／ビームだけ中央に常駐／全部を中央に寄せる）。
    /// どのパターンでも、使い始めたアビリティを「使用中の枠」へ動かして展開し、使い終わると元の枠へ戻る。
    /// 使えないアビリティは、暗くする・×印を出す（どちらか、または両方）で示す。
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

        /// <summary>アイコンの並べ方</summary>
        public enum LayoutMode
        {
            [InspectorName("① 右下に待機して、使うものだけ中央へ")]
            Corner,
            [InspectorName("② 1つ（ビーム）だけ中央に常駐、使うときだけ展開")]
            PinnedCenter,
            [InspectorName("③ 全部を下中央に小さく寄せ、使うものを真ん中で展開")]
            CenterCluster,
        }

        [Serializable]
        private class AbilityIcon
        {
            [Tooltip("このアイコンが表すアビリティ")]
            [SerializeField, FormerlySerializedAs("Ability")] private PlayerAbility _ability = PlayerAbility.Wave;

            [Tooltip("動かすアイコン（アイコンの画像や、展開したときに出す物をまとめた親）")]
            [SerializeField, FormerlySerializedAs("Icon")] private RectTransform _icon;

            [Tooltip("使用中の枠にいる間だけ出す物（ビームの種類の丸など）。空でもよい")]
            [SerializeField, FormerlySerializedAs("ExpandedObject")] private GameObject _expandedObject;

            [Tooltip("待機の枠にいる間だけ出す物（キーの案内など）。空でもよい")]
            [SerializeField, FormerlySerializedAs("CollapsedObject")] private GameObject _collapsedObject;

            [Tooltip("使えないときに出す物（×印など）。空でもよい")]
            [SerializeField, FormerlySerializedAs("UnavailableMark")] private GameObject _unavailableMark;

            [Tooltip("使えないときに暗くする画像。空ならアイコンの下にある画像すべて（×印の分は除く）")]
            [SerializeField, FormerlySerializedAs("DimTargets")] private Graphic[] _dimTargets;

            [Tooltip("使えないときに画像を差し替える Image（アイコンの絵）。空なら、アイコンに付いている Image")]
            [SerializeField, FormerlySerializedAs("MainImage")] private Image _mainImage;

            [Tooltip("使えないときの画像（暗くして×を描き込んだ物など）。入れると、使えないときはこの画像に差し替え、\n" +
                     "「使えないときの見せ方」の暗くする・×印は、このアイコンには使わない。空なら「使えないときの見せ方」で見せる")]
            [SerializeField, FormerlySerializedAs("UnavailableSprite")] private Sprite _unavailableSprite;

            public PlayerAbility Ability => _ability;
            public RectTransform Icon => _icon;
            public GameObject ExpandedObject => _expandedObject;
            public GameObject CollapsedObject => _collapsedObject;
            public GameObject UnavailableMark => _unavailableMark;
            public Graphic[] DimTargets => _dimTargets;
            public Image MainImage => _mainImage;
            public Sprite UnavailableSprite => _unavailableSprite;

            [NonSerialized] public Graphic[] ResolvedDimTargets;
            [NonSerialized] public Color[] BaseColors;
            [NonSerialized] public Vector2 BaseSize;
            [NonSerialized] public RectTransform TargetSlot;
            [NonSerialized] public bool IsPlaced;
            [NonSerialized] public int AppliedAvailability = -1;
            [NonSerialized] public float ExpandedHalfWidth;
            [NonSerialized] public bool HasTargetPosition;
            [NonSerialized] public Vector3 TargetPosition;
            [NonSerialized] public Image ResolvedMainImage;
            [NonSerialized] public Sprite AvailableSprite;
        }

        [Header("アイコン")]
        [Tooltip("並べるアビリティのアイコン。上から順に、待機の枠へ詰めて並べる")]
        [SerializeField] private List<AbilityIcon> _abilities = new List<AbilityIcon>();

        [Header("配置のパターン")]
        [Tooltip("アイコンの並べ方。実行中に変えてもよい（次のフレームから新しい並べ方へ動く）\n" +
                 "① 右下に待機して、使うものだけ中央へ: 「右下の枠」と「使用中の枠」を使う\n" +
                 "② 1つだけ中央に常駐: 「常駐させるアビリティ」は「常駐の枠」、使うときは「使用中の枠」で展開。ほかは「右下の枠」から動かない\n" +
                 "③ 全部を下中央に寄せる: ふだんは「③ の並び順」で「中央に寄せる枠」に並ぶ。使うときは使うものが「使用中の枠」へ動き、\n" +
                 "　ほかは並び順を保ったまま、左にあるものは「左へよける枠」、右にあるものは「右へよける枠」へ動く")]
        [SerializeField] private LayoutMode _layoutMode = LayoutMode.Corner;

        [Tooltip("② のときに中央に常駐させるアビリティ")]
        [SerializeField] private PlayerAbility _pinnedAbility = PlayerAbility.Wave;

        [Header("枠（空の RectTransform を置いて位置と大きさを決める）")]
        [Tooltip("使用中のアビリティが動いてきて展開する枠（下中央）。すべてのパターンで使う")]
        [SerializeField] private RectTransform _activeSlot;

        [Tooltip("① ② で、使っていないアビリティを並べる枠（右下）。上から順に詰めて使う。アビリティの数だけ置く")]
        [SerializeField] private RectTransform[] _idleSlots;

        [Tooltip("② で、常駐させるアビリティを使っていない間に置く枠（下中央。使用中の枠より小さめ）")]
        [SerializeField] private RectTransform _pinnedSlot;

        [Tooltip("③ の並び順（左から）。ここに無いアビリティは右端に足す")]
        [SerializeField] private PlayerAbility[] _clusterOrder = { PlayerAbility.Echolocation, PlayerAbility.Wave, PlayerAbility.Phononkinesis };

        [Tooltip("③ で、どれも使っていない間にアイコンを並べる枠（下中央に小さく）。左から順に並べる。アビリティの数だけ置く")]
        [SerializeField] private RectTransform[] _clusterSlots;

        [Tooltip("③ で、使っているものより左にあるアイコンがよける枠。使用中の枠に近い順（1 つ左、2 つ左…）に置く")]
        [SerializeField] private RectTransform[] _clusterLeftSlots;

        [Tooltip("③ で、使っているものより右にあるアイコンがよける枠。使用中の枠に近い順（1 つ右、2 つ右…）に置く")]
        [SerializeField] private RectTransform[] _clusterRightSlots;

        [Tooltip("③ で、よけるアイコンの左右の位置を、使っているアイコンの幅に合わせて決める。\n" +
                 "オンなら、よける枠は高さと大きさだけを使い、横の位置は「使っているアイコンの端からのすき間」と「よけるアイコンどうしのすき間」で決める\n" +
                 "（ビームのように展開すると横に広がる物は遠くへ、念力・エコロケのように狭い物は近くへよける）。オフなら、よける枠の位置どおりに置く")]
        [SerializeField, FormerlySerializedAs("_clusterFitToActiveWidth")] private bool _isClusterFitToActiveWidth = true;

        [Tooltip("③ で、使っているアイコン（展開した物も含む）の端から、すぐ横によけたアイコンの端までのすき間（px）")]
        [SerializeField, Min(0f)] private float _clusterGap = 12f;

        [Tooltip("③ で、同じ側によけたアイコンどうしのすき間（px）")]
        [SerializeField, Min(0f)] private float _clusterSideSpacing = 9f;

        [Header("使えないときの見せ方")]
        [Tooltip("使えないアビリティの見せ方。デザイン案に合わせて切り替える")]
        [SerializeField] private UnavailableStyle _unavailableStyle = UnavailableStyle.Dim | UnavailableStyle.Mark;

        [Tooltip("「暗くする」のときに掛ける色")]
        [SerializeField] private Color _unavailableTint = new Color(0.35f, 0.35f, 0.35f, 0.8f);

        [Header("動き")]
        [Tooltip("枠の間を動く速さ。大きいほど速い。0 ならすぐ移る")]
        [SerializeField, Min(0f)] private float _moveSharpness = 14f;

        [Header("中央に残る時間")]
        [Tooltip("アビリティを使い終わってから、中央に残っている時間（秒）。過ぎると右下へ戻る\n" +
                 "残っている間に別のアビリティを使い始めたときは、待たずにすぐ入れ替わる（今のアビリティは右下へ戻る）\n" +
                 "0 なら、使い終わったらすぐ戻る")]
        [SerializeField, Min(0f)] private float _returnDelay = 0.4f;

        private PlayerAbilityLock _abilityLock;
        private AbilityIcon _activeIcon;
        private float _lastInUseTime;
        private readonly List<AbilityIcon> _orderedIcons = new List<AbilityIcon>();

        private void Awake()
        {
            foreach (AbilityIcon entry in _abilities)
            {
                if (entry.Icon == null)
                {
                    continue;
                }
                entry.BaseSize = entry.Icon.rect.size;
                entry.ExpandedHalfWidth = MeasureExpandedHalfWidth(entry);
                entry.AppliedAvailability = -1;
                entry.ResolvedMainImage = entry.MainImage != null ? entry.MainImage : entry.Icon.GetComponent<Image>();
                entry.AvailableSprite = entry.ResolvedMainImage != null ? entry.ResolvedMainImage.sprite : null;
                entry.ResolvedDimTargets = ResolveDimTargets(entry);
                entry.BaseColors = new Color[entry.ResolvedDimTargets.Length];
                for (int i = 0; i < entry.ResolvedDimTargets.Length; i++)
                {
                    entry.BaseColors[i] = entry.ResolvedDimTargets[i].color;
                }
            }
        }

        // 展開したときの横幅の半分（アイコンの縮尺 1 のとき）。ビームの種類の丸のように、アイコンの外へはみ出す物も含める
        private static float MeasureExpandedHalfWidth(AbilityIcon entry)
        {
            float half = entry.Icon.rect.width * 0.5f + Mathf.Abs(entry.Icon.rect.center.x);
            if (entry.ExpandedObject == null)
            {
                return half;
            }
            var corners = new Vector3[4];
            // 非表示の物も含めて測る（展開する物は、ふだん非表示になっている）
            foreach (RectTransform rect in entry.ExpandedObject.GetComponentsInChildren<RectTransform>(true))
            {
                rect.GetWorldCorners(corners);
                foreach (Vector3 corner in corners)
                {
                    half = Mathf.Max(half, Mathf.Abs(entry.Icon.InverseTransformPoint(corner).x));
                }
            }
            return half;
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
                // 展開するのは使用中の枠にいるときだけ（② では、常駐していないアビリティは使っても動かないので展開しない）
                bool isExpanded = isActive && entry.TargetSlot == _activeSlot;
                SetActiveSafe(entry.ExpandedObject, isExpanded);
                SetActiveSafe(entry.CollapsedObject, !isExpanded);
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

        // 配置のパターンに合わせて、アイコンごとに向かう枠を決める
        private void AssignSlots()
        {
            // 横の位置を別に決めるのは ③ のよけるときだけ。並べ方を切り替えたときに残らないよう、毎回消してから決め直す
            foreach (AbilityIcon entry in _abilities)
            {
                entry.HasTargetPosition = false;
            }
            switch (_layoutMode)
            {
                case LayoutMode.PinnedCenter:
                    AssignPinnedSlots();
                    break;
                case LayoutMode.CenterCluster:
                    AssignClusterSlots();
                    break;
                default:
                    AssignCornerSlots();
                    break;
            }
        }

        // ①: 使用中のアビリティは使用中の枠へ、それ以外は右下の枠へ上から詰める
        private void AssignCornerSlots()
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
                entry.TargetSlot = GetSlot(_idleSlots, idleIndex++);
            }
        }

        // ②: 常駐させるアビリティは中央（使っている間は使用中の枠で展開）、ほかは右下の枠へ上から詰めて、使っても動かさない
        private void AssignPinnedSlots()
        {
            int idleIndex = 0;
            foreach (AbilityIcon entry in _abilities)
            {
                if (entry.Icon == null)
                {
                    continue;
                }
                if (entry.Ability == _pinnedAbility)
                {
                    bool isActive = entry == _activeIcon && _activeSlot != null;
                    entry.TargetSlot = isActive ? _activeSlot : (_pinnedSlot != null ? _pinnedSlot : _activeSlot);
                    continue;
                }
                entry.TargetSlot = GetSlot(_idleSlots, idleIndex++);
            }
        }

        // ③: どれも使っていなければ、並び順どおりに中央に寄せる枠へ並べる。
        // 使っている間は、使うものを使用中の枠へ動かし、ほかは並び順を保って左右へよける（左端のものを使えば、ほかは全部右へよける）
        private void AssignClusterSlots()
        {
            BuildClusterOrder();
            bool hasActive = _activeIcon != null && _activeSlot != null;
            int activeIndex = hasActive ? _orderedIcons.IndexOf(_activeIcon) : -1;
            for (int i = 0; i < _orderedIcons.Count; i++)
            {
                AbilityIcon entry = _orderedIcons[i];
                if (activeIndex < 0)
                {
                    entry.TargetSlot = GetSlot(_clusterSlots, i);
                }
                else if (i == activeIndex)
                {
                    entry.TargetSlot = _activeSlot;
                }
                else if (i < activeIndex)
                {
                    entry.TargetSlot = GetSlot(_clusterLeftSlots, activeIndex - i - 1);
                }
                else
                {
                    entry.TargetSlot = GetSlot(_clusterRightSlots, i - activeIndex - 1);
                }
            }

            if (activeIndex >= 0 && _isClusterFitToActiveWidth)
            {
                PlaceSideIcons(activeIndex, -1);
                PlaceSideIcons(activeIndex, 1);
            }
        }

        // 使っているアイコンの片側（direction: -1 で左、1 で右）のアイコンを、使っているアイコンの幅に合わせて詰めて並べる。
        // 高さと大きさは、それぞれのよける枠のまま使う
        private void PlaceSideIcons(int activeIndex, int direction)
        {
            AbilityIcon active = _orderedIcons[activeIndex];
            Vector3 activeCenter = _activeSlot.TransformPoint(_activeSlot.rect.center);
            float canvasScale = _activeSlot.lossyScale.x;
            float activeScale = GetFitScale(active, _activeSlot);
            Vector3 parentScale = active.Icon.parent != null ? active.Icon.parent.lossyScale : Vector3.one;
            // 使っているアイコンの端（ワールドの横の位置）。ここから外へ、よけるアイコンを順に並べる
            float edge = active.ExpandedHalfWidth * activeScale * parentScale.x + _clusterGap * canvasScale;

            for (int i = activeIndex + direction; i >= 0 && i < _orderedIcons.Count; i += direction)
            {
                AbilityIcon entry = _orderedIcons[i];
                RectTransform slot = entry.TargetSlot;
                if (slot == null)
                {
                    continue;
                }
                float width = slot.rect.width * slot.lossyScale.x;
                Vector3 slotCenter = slot.TransformPoint(slot.rect.center);
                entry.TargetPosition = new Vector3(activeCenter.x + direction * (edge + width * 0.5f), slotCenter.y, slotCenter.z);
                entry.HasTargetPosition = true;
                edge += width + _clusterSideSpacing * canvasScale;
            }
        }

        // ③ の並び順にアイコンを並べ直す（並び順に無いアビリティは、一覧の順で右端に足す）
        private void BuildClusterOrder()
        {
            _orderedIcons.Clear();
            if (_clusterOrder != null)
            {
                foreach (PlayerAbility ability in _clusterOrder)
                {
                    foreach (AbilityIcon entry in _abilities)
                    {
                        if (entry.Icon != null && entry.Ability == ability && !_orderedIcons.Contains(entry))
                        {
                            _orderedIcons.Add(entry);
                            break;
                        }
                    }
                }
            }
            foreach (AbilityIcon entry in _abilities)
            {
                if (entry.Icon != null && !_orderedIcons.Contains(entry))
                {
                    _orderedIcons.Add(entry);
                }
            }
        }

        // 枠が足りないときは null（そのアイコンは今の位置に止まる）
        private static RectTransform GetSlot(RectTransform[] slots, int index)
        {
            return slots != null && index < slots.Length ? slots[index] : null;
        }

        private void MoveToSlot(AbilityIcon entry, float rate)
        {
            RectTransform slot = entry.TargetSlot;
            if (slot == null)
            {
                return;
            }
            // 枠の中心へ動かし、枠の大きさに収まるように縦横同じ倍率で拡大・縮小する（③ でよけるときは、横の位置だけ別に決めてある）
            Vector3 targetPosition = entry.HasTargetPosition ? entry.TargetPosition : slot.TransformPoint(slot.rect.center);
            float targetScale = GetFitScale(entry, slot);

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

        // 枠の大きさに収まる、アイコンの縮尺（縦横同じ倍率）
        private static float GetFitScale(AbilityIcon entry, RectTransform slot)
        {
            Vector2 slotSize = Vector2.Scale(slot.rect.size, (Vector2)slot.lossyScale);
            Vector3 parentScale = entry.Icon.parent != null ? entry.Icon.parent.lossyScale : Vector3.one;
            if (entry.BaseSize.x > 0f && entry.BaseSize.y > 0f && parentScale.x > 0f && parentScale.y > 0f)
            {
                return Mathf.Min(slotSize.x / (entry.BaseSize.x * parentScale.x), slotSize.y / (entry.BaseSize.y * parentScale.y));
            }
            return 1f;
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

            // 使えないときの画像があれば、画像の差し替えだけで見せる（デザインに暗さや×が描き込んであるので、重ねて暗くしない）
            UnavailableStyle style = _unavailableStyle;
            if (entry.UnavailableSprite != null && entry.ResolvedMainImage != null)
            {
                entry.ResolvedMainImage.sprite = isAvailable ? entry.AvailableSprite : entry.UnavailableSprite;
                style = UnavailableStyle.None;
            }

            bool isDimmed = !isAvailable && (style & UnavailableStyle.Dim) != 0;
            for (int i = 0; i < entry.ResolvedDimTargets.Length; i++)
            {
                Graphic graphic = entry.ResolvedDimTargets[i];
                if (graphic != null)
                {
                    graphic.color = isDimmed ? entry.BaseColors[i] * _unavailableTint : entry.BaseColors[i];
                }
            }
            SetActiveSafe(entry.UnavailableMark, !isAvailable && (style & UnavailableStyle.Mark) != 0);
        }

        private static void SetActiveSafe(GameObject target, bool isActive)
        {
            if (target != null && target.activeSelf != isActive)
            {
                target.SetActive(isActive);
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// 空いている枠を、仮の位置に作って入れる（すでに入っている枠はそのまま）。
        /// コンポーネントの右上のメニュー（︙）から実行する。HUD のひな形を作るメニューからも呼ぶ
        /// </summary>
        // 「足りない枠を作る」で置く、仮の枠の位置と大きさ（Canvas の単位）。あとからプレハブで自由に直してよい
        private static readonly Vector2 DefaultActiveSlotPosition = new Vector2(0f, 50f);
        private static readonly Vector2 DefaultActiveSlotSize = new Vector2(110f, 60f);
        private static readonly Vector2 DefaultPinnedSlotPosition = new Vector2(0f, 45f);
        private static readonly Vector2 DefaultPinnedSlotSize = new Vector2(80f, 44f);
        private const float DefaultIdleSlotRightMargin = 45f;     // 右下の枠の、画面の右端からの距離
        private const float DefaultIdleSlotSpacing = 70f;         // 右下の枠どうしの間隔
        private static readonly Vector2 DefaultIdleSlotSize = new Vector2(60f, 60f);
        private const float DefaultSlotBottom = 45f;              // 右下・よける枠の、画面の下端からの高さ
        private const float DefaultClusterSlotBottom = 40f;       // 中央に寄せる枠の、画面の下端からの高さ
        private const float DefaultClusterSlotSpacing = 55f;      // 中央に寄せる枠・よける枠どうしの間隔
        private const float DefaultSideSlotOffset = 150f;         // よける枠の、使用中の枠の中心からの距離
        private static readonly Vector2 DefaultClusterSlotSize = new Vector2(46f, 46f);

        [ContextMenu("足りない枠を作る")]
        public void CreateMissingSlots()
        {
            int count = Mathf.Max(1, _abilities.Count);
            UnityEditor.Undo.RecordObject(this, "足りない枠を作る");

            if (_activeSlot == null)
            {
                _activeSlot = CreateSlot("ActiveSlot", new Vector2(0.5f, 0f), DefaultActiveSlotPosition, DefaultActiveSlotSize);
            }
            if (_pinnedSlot == null)
            {
                _pinnedSlot = CreateSlot("PinnedSlot", new Vector2(0.5f, 0f), DefaultPinnedSlotPosition, DefaultPinnedSlotSize);
            }
            // 右下: 0 番を左にして、使用中のアビリティが抜けたら左から詰める
            _idleSlots = FillSlots(_idleSlots, count, "IdleSlot",
                i => new Vector2(-DefaultIdleSlotRightMargin - (count - 1 - i) * DefaultIdleSlotSpacing, DefaultSlotBottom), new Vector2(1f, 0f), DefaultIdleSlotSize);
            // 中央に小さく横一列
            _clusterSlots = FillSlots(_clusterSlots, count, "ClusterSlot",
                i => new Vector2((i - (count - 1) * 0.5f) * DefaultClusterSlotSpacing, DefaultClusterSlotBottom), new Vector2(0.5f, 0f), DefaultClusterSlotSize);
            // 使用中の枠の左右に、近い順で並べる（使うものの左右どちらにも、最大でアビリティの数 - 1 個よける）
            _clusterLeftSlots = FillSlots(_clusterLeftSlots, count - 1, "ClusterLeftSlot",
                i => new Vector2(-(DefaultSideSlotOffset + i * DefaultClusterSlotSpacing), DefaultSlotBottom), new Vector2(0.5f, 0f), DefaultClusterSlotSize);
            _clusterRightSlots = FillSlots(_clusterRightSlots, count - 1, "ClusterRightSlot",
                i => new Vector2(DefaultSideSlotOffset + i * DefaultClusterSlotSpacing, DefaultSlotBottom), new Vector2(0.5f, 0f), DefaultClusterSlotSize);

            UnityEditor.EditorUtility.SetDirty(this);
        }

        private RectTransform[] FillSlots(RectTransform[] slots, int count, string baseName,
            Func<int, Vector2> getPosition, Vector2 anchor, Vector2 size)
        {
            var result = new RectTransform[Mathf.Max(count, slots != null ? slots.Length : 0)];
            for (int i = 0; i < result.Length; i++)
            {
                RectTransform slot = slots != null && i < slots.Length ? slots[i] : null;
                result[i] = slot != null ? slot : CreateSlot($"{baseName}_{i}", anchor, getPosition(i), size);
            }
            return result;
        }

        private RectTransform CreateSlot(string slotName, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(slotName, typeof(RectTransform));
            go.layer = gameObject.layer;
            UnityEditor.Undo.RegisterCreatedObjectUndo(go, "足りない枠を作る");
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            // アイコンより前に並べ、ヒエラルキーで枠がまとまって見えるようにする
            rect.SetAsFirstSibling();
            return rect;
        }
#endif
    }
}
