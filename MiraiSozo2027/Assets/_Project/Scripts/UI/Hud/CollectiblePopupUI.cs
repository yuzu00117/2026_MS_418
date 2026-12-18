using System.Collections;
using System.Collections.Generic;
using Aura.Collectibles;
using Aura.Stage;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// 収集アイテム（グラティアのなみだ）の取得状況を、取ったときだけ出てくるパネルで表示する（右上）。
    /// StageManager.OnCollectibleStatesChanged を見て、新しく取ったスロットがあればパネルを出し、少ししたら消す。
    /// 見た目はスロットごとの画像（未取得／今回取得／前回までに取得済み）を差し替えるだけで変えられる
    /// </summary>
    public class CollectiblePopupUI : MonoBehaviour
    {
        /// <summary>パネルをいつ出すか</summary>
        public enum DisplayMode
        {
            [InspectorName("取ったときだけ出す")]
            PopupOnCollect,
            [InspectorName("いつも出す")]
            Always,
        }

        /// <summary>パネルの出入りのしかた</summary>
        public enum TransitionStyle
        {
            [InspectorName("画面の外から滑り込む")]
            Slide,
            [InspectorName("滑り込みながらフェード")]
            SlideAndFade,
            [InspectorName("その場でフェード")]
            Fade,
        }

        [Header("参照")]
        [Tooltip("見る StageManager。空なら StageManager.Current を使う")]
        [SerializeField] private StageManager _stageManager;

        [Tooltip("出し入れするパネル全体。フェードと、滑り込みの位置の移動に使う")]
        [SerializeField] private CanvasGroup _panel;

        [Tooltip("スロット番号順（0, 1, 2…）に並べたアイコン")]
        [SerializeField] private Image[] _slotIcons;

        [Header("画像（デザイナー差し替え用）。空なら色だけ変える")]
        [Tooltip("まだ取っていないスロットの画像")]
        [SerializeField] private Sprite _uncollectedSprite;
        [Tooltip("今回のプレイで取ったスロットの画像")]
        [SerializeField] private Sprite _collectedThisRunSprite;
        [Tooltip("前回までのクリアで取ってあるスロットの画像")]
        [SerializeField] private Sprite _alreadySavedSprite;

        [Header("色（画像に掛ける色）")]
        [SerializeField] private Color _uncollectedColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        [SerializeField] private Color _collectedThisRunColor = new Color(1f, 0.82f, 0.35f, 1f);
        [SerializeField] private Color _alreadySavedColor = new Color(0.9f, 0.75f, 0.45f, 0.85f);

        [Header("出し方")]
        [Tooltip("パネルをいつ出すか")]
        [SerializeField] private DisplayMode _displayMode = DisplayMode.PopupOnCollect;

        [Tooltip("ステージが始まったときにも一度出す（何個取れるかを見せる）")]
        [SerializeField, FormerlySerializedAs("_showOnStageStart")] private bool _isShownOnStageStart = false;

        [Tooltip("出してから消し始めるまでの時間（秒）")]
        [SerializeField, Min(0f)] private float _visibleDuration = 3f;

        [Tooltip("出るとき・消えるときにかかる時間（秒）")]
        [SerializeField, Min(0f)] private float _fadeDuration = 0.25f;

        [Header("出入りの動き（実績解除の通知のような動き）")]
        [Tooltip("パネルの出入りのしかた")]
        [SerializeField] private TransitionStyle _transitionStyle = TransitionStyle.Slide;

        [Tooltip("隠れているときの位置（置いた位置からのずれ。Canvas の単位）。\n" +
                 "(0, 0) なら、パネルの幅＋「画面の外へ出す余白」だけ右へずらす（右上に置いたパネルなら、右の画面外から入ってくる）")]
        [SerializeField] private Vector2 _hiddenOffset = Vector2.zero;

        [Tooltip("「隠れているときの位置」が (0, 0) のときに、パネルの幅に足す余白（Canvas の単位）")]
        [SerializeField, Min(0f)] private float _offscreenMargin = 40f;

        [Tooltip("出入りの動きの付き方。横が時間（0→1）、縦が出ている度合い（0＝隠れている、1＝出ている）。\n" +
                 "1 を少し超える山を作ると、行き過ぎてから戻る弾む動きになる。消えるときは同じ線を逆にたどる")]
        [SerializeField] private AnimationCurve _transitionCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 3f),
            new Keyframe(0.7f, 1.06f, 0f, 0f),
            new Keyframe(1f, 1f, 0f, 0f));

        [Tooltip("新しく取ったスロットが、ぽんと膨らむ最大の倍率")]
        [SerializeField, Min(1f)] private float _collectedPunchScale = 1.35f;

        [Tooltip("パネルが出きってから、取ったスロットがぽんと膨らむまでの時間（秒）")]
        [SerializeField, Min(0f)] private float _punchDelay = 0.4f;

        [Tooltip("取ったスロットがぽんと膨らんで戻るまでの時間（秒）")]
        [SerializeField, Min(0.01f)] private float _punchDuration = 0.35f;

        private StageManager _boundManager;
        private readonly List<StageCollectible> _boundCollectibles = new List<StageCollectible>();
        private readonly List<CollectibleState> _previousStates = new List<CollectibleState>();
        private Coroutine _popupRoutine;
        private Coroutine _punchRoutine;
        private bool _hasReceivedStates;
        private RectTransform _panelRect;
        private Vector2 _shownPosition;
        private float _visibility;

        private void Awake()
        {
            if (_panel != null)
            {
                _panelRect = _panel.transform as RectTransform;
                // デザイナーが置いた位置を「出ているときの位置」にする
                _shownPosition = _panelRect != null ? _panelRect.anchoredPosition : Vector2.zero;
            }
        }

        private void OnEnable()
        {
            TryBindManager();
        }

        private void Start()
        {
            // StageManager の Awake より先に OnEnable が来たときのために、もう一度探す
            TryBindManager();
            SetVisibility(_displayMode == DisplayMode.Always ? 1f : 0f);
            if (_boundManager != null)
            {
                ApplyStates(_boundManager.SlotStates, isInitial: true);
            }
        }

        private void OnDisable()
        {
            if (_boundManager != null)
            {
                _boundManager.OnCollectibleStatesChanged -= HandleStatesChanged;
                _boundManager = null;
            }
            UnbindCollectibles();
            _popupRoutine = null;
            _punchRoutine = null;
        }

        private void TryBindManager()
        {
            StageManager manager = _stageManager != null ? _stageManager : StageManager.Current;
            if (manager == null || manager == _boundManager)
            {
                return;
            }
            if (_boundManager != null)
            {
                _boundManager.OnCollectibleStatesChanged -= HandleStatesChanged;
            }
            _boundManager = manager;
            _boundManager.OnCollectibleStatesChanged += HandleStatesChanged;
            BindCollectibles(manager);
        }

        // 前回までに取ってあるアイテムに触れても、StageManager は状態が変わらないので知らせてこない。
        // それでも取ったときにはパネルを出したいので、アイテムそのものの「取った」知らせも聞く
        private void BindCollectibles(StageManager manager)
        {
            UnbindCollectibles();
            StageCollectible[] found = FindObjectsByType<StageCollectible>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (StageCollectible collectible in found)
            {
                // 別のシーン（ステージ選択など）のアイテムは、このステージの物ではないので聞かない
                if (collectible.gameObject.scene != manager.gameObject.scene)
                {
                    continue;
                }
                collectible.OnCollected += HandleCollected;
                _boundCollectibles.Add(collectible);
            }
        }

        private void UnbindCollectibles()
        {
            foreach (StageCollectible collectible in _boundCollectibles)
            {
                if (collectible != null)
                {
                    collectible.OnCollected -= HandleCollected;
                }
            }
            _boundCollectibles.Clear();
        }

        private void HandleCollected(StageCollectible collectible)
        {
            Show();
            Punch(collectible.SlotIndex);
        }

        private void HandleStatesChanged(IReadOnlyList<CollectibleState> states)
        {
            ApplyStates(states, isInitial: !_hasReceivedStates);
        }

        private void ApplyStates(IReadOnlyList<CollectibleState> states, bool isInitial)
        {
            int count = states != null ? states.Count : 0;
            int newlyCollectedIndex = -1;

            for (int i = 0; i < count; i++)
            {
                bool isPreviouslyCollected = i < _previousStates.Count && _previousStates[i] == CollectibleState.CollectedThisRun;
                if (!isInitial && !isPreviouslyCollected && states[i] == CollectibleState.CollectedThisRun)
                {
                    newlyCollectedIndex = i;
                }
            }

            UpdateSlots(states, count);

            _previousStates.Clear();
            for (int i = 0; i < count; i++)
            {
                _previousStates.Add(states[i]);
            }

            if (newlyCollectedIndex >= 0)
            {
                Show();
                Punch(newlyCollectedIndex);
            }
            else if (isInitial && _isShownOnStageStart && count > 0)
            {
                Show();
            }
            _hasReceivedStates = true;
        }

        private void UpdateSlots(IReadOnlyList<CollectibleState> states, int count)
        {
            if (_slotIcons == null)
            {
                return;
            }
            for (int i = 0; i < _slotIcons.Length; i++)
            {
                Image icon = _slotIcons[i];
                if (icon == null)
                {
                    continue;
                }
                bool isVisible = i < count;
                icon.gameObject.SetActive(isVisible);
                if (!isVisible)
                {
                    continue;
                }
                switch (states[i])
                {
                    case CollectibleState.CollectedThisRun:
                        ApplyLook(icon, _collectedThisRunSprite, _collectedThisRunColor);
                        break;
                    case CollectibleState.AlreadySaved:
                        ApplyLook(icon, _alreadySavedSprite, _alreadySavedColor);
                        break;
                    default:
                        ApplyLook(icon, _uncollectedSprite, _uncollectedColor);
                        break;
                }
            }
        }

        private static void ApplyLook(Image icon, Sprite sprite, Color color)
        {
            if (sprite != null)
            {
                icon.sprite = sprite;
            }
            icon.color = color;
        }

        /// <summary>パネルを出す。「取ったときだけ出す」なら、少ししたら消す。ほかの仕組み（ポーズ画面など）から呼んでもよい</summary>
        public void Show()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }
            if (_popupRoutine != null)
            {
                StopCoroutine(_popupRoutine);
            }
            _popupRoutine = StartCoroutine(PopupRoutine());
        }

        private IEnumerator PopupRoutine()
        {
            yield return Transition(1f);
            if (_displayMode == DisplayMode.Always)
            {
                _popupRoutine = null;
                yield break;
            }
            // ポーズ中に取ることはないが、HUD の演出は時間の流れに左右されない時間で進める
            yield return new WaitForSecondsRealtime(_visibleDuration);
            yield return Transition(0f);
            _popupRoutine = null;
        }

        // 出ている度合い（0＝隠れている、1＝出ている）を target まで動かす。途中で呼び直されても、今の度合いから続ける
        private IEnumerator Transition(float target)
        {
            if (_panel == null)
            {
                yield break;
            }
            if (_fadeDuration <= 0f)
            {
                SetVisibility(target);
                yield break;
            }
            while (!Mathf.Approximately(_visibility, target))
            {
                SetVisibility(Mathf.MoveTowards(_visibility, target, Time.unscaledDeltaTime / _fadeDuration));
                yield return null;
            }
        }

        private void SetVisibility(float visibility)
        {
            _visibility = Mathf.Clamp01(visibility);
            if (_panel == null)
            {
                return;
            }

            bool isSlide = _transitionStyle != TransitionStyle.Fade;
            bool isFade = _transitionStyle != TransitionStyle.Slide;
            // 滑り込みだけのときは、隠れきっている間だけ消す（画面の外にいても、Canvas の外に描かれて見えることがあるため）
            _panel.alpha = isFade ? _visibility : (_visibility > 0f ? 1f : 0f);

            if (_panelRect != null)
            {
                float amount = isSlide && _transitionCurve != null ? _transitionCurve.Evaluate(_visibility) : 1f;
                // 弾む動きのために 1 を超える値も使う（LerpUnclamped）
                _panelRect.anchoredPosition = Vector2.LerpUnclamped(_shownPosition + GetHiddenOffset(), _shownPosition, amount);
            }
        }

        private Vector2 GetHiddenOffset()
        {
            if (_hiddenOffset != Vector2.zero || _panelRect == null)
            {
                return _hiddenOffset;
            }
            return new Vector2(_panelRect.rect.width + _offscreenMargin, 0f);
        }

        private void Punch(int index)
        {
            if (_slotIcons == null || index < 0 || index >= _slotIcons.Length || _slotIcons[index] == null)
            {
                return;
            }
            if (_punchRoutine != null)
            {
                StopCoroutine(_punchRoutine);
                ResetSlotScales();
            }
            _punchRoutine = StartCoroutine(PunchRoutine(_slotIcons[index].rectTransform));
        }

        private IEnumerator PunchRoutine(RectTransform target)
        {
            // パネルが出きるのを待ち、さらに少し間を置いてから膨らませ、取ったスロットが目に入るようにする
            while (_panel != null && _visibility < 1f)
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(_punchDelay);
            float elapsed = 0f;
            while (elapsed < _punchDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / _punchDuration);
                float scale = Mathf.Lerp(1f, _collectedPunchScale, Mathf.Sin(t * Mathf.PI));
                target.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }
            target.localScale = Vector3.one;
            _punchRoutine = null;
        }

        private void ResetSlotScales()
        {
            foreach (Image icon in _slotIcons)
            {
                if (icon != null)
                {
                    icon.rectTransform.localScale = Vector3.one;
                }
            }
        }
    }
}
