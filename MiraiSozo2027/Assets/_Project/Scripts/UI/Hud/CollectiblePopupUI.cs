using System.Collections;
using System.Collections.Generic;
using Aura.Collectibles;
using Aura.Stage;
using UnityEngine;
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

        [Header("参照")]
        [Tooltip("見る StageManager。空なら StageManager.Current を使う")]
        [SerializeField] private StageManager _stageManager;

        [Tooltip("出し入れするパネル全体。フェードに使う")]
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
        [SerializeField] private bool _showOnStageStart = false;

        [Tooltip("出してから消し始めるまでの時間（秒）")]
        [SerializeField, Min(0f)] private float _visibleDuration = 3f;

        [Tooltip("出るとき・消えるときのフェードの時間（秒）")]
        [SerializeField, Min(0f)] private float _fadeDuration = 0.25f;

        [Tooltip("新しく取ったスロットが、ぽんと膨らむ最大の倍率")]
        [SerializeField, Min(1f)] private float _collectedPunchScale = 1.35f;

        private StageManager _boundManager;
        private readonly List<StageCollectible> _boundCollectibles = new List<StageCollectible>();
        private readonly List<CollectibleState> _previousStates = new List<CollectibleState>();
        private Coroutine _popupRoutine;
        private Coroutine _punchRoutine;
        private bool _hasReceivedStates;

        private void OnEnable()
        {
            TryBindManager();
        }

        private void Start()
        {
            // StageManager の Awake より先に OnEnable が来たときのために、もう一度探す
            TryBindManager();
            SetPanelAlpha(_displayMode == DisplayMode.Always ? 1f : 0f);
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
                bool wasCollected = i < _previousStates.Count && _previousStates[i] == CollectibleState.CollectedThisRun;
                if (!isInitial && !wasCollected && states[i] == CollectibleState.CollectedThisRun)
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
            else if (isInitial && _showOnStageStart && count > 0)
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
            yield return Fade(1f);
            if (_displayMode == DisplayMode.Always)
            {
                _popupRoutine = null;
                yield break;
            }
            // ポーズ中に取ることはないが、HUD の演出は時間の流れに左右されない時間で進める
            yield return new WaitForSecondsRealtime(_visibleDuration);
            yield return Fade(0f);
            _popupRoutine = null;
        }

        private IEnumerator Fade(float targetAlpha)
        {
            if (_panel == null)
            {
                yield break;
            }
            float startAlpha = _panel.alpha;
            if (_fadeDuration <= 0f)
            {
                SetPanelAlpha(targetAlpha);
                yield break;
            }
            float elapsed = 0f;
            while (elapsed < _fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                SetPanelAlpha(Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(elapsed / _fadeDuration)));
                yield return null;
            }
            SetPanelAlpha(targetAlpha);
        }

        private void SetPanelAlpha(float alpha)
        {
            if (_panel != null)
            {
                _panel.alpha = alpha;
            }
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
            // フェードで出てくるのを待ってから膨らませ、取ったスロットが目に入るようにする
            yield return new WaitForSecondsRealtime(_fadeDuration);
            const float duration = 0.35f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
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
