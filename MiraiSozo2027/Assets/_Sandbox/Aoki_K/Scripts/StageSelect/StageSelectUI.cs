using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.StageSelect
{
    /// <summary>
    /// ステージセレクト画面の Screen Space UI 表示制御。
    /// ・Overview 時：選択中ノード頭上の追従マーカー＆簡易ステージ名を表示
    /// ・Focused 時：ステージ詳細パネル（説明・サムネイル・出発／戻るボタン）を表示
    /// </summary>
    public class StageSelectUI : MonoBehaviour
    {
        [Header("Controller")]
        [SerializeField] private StageSelectController _controller;

        [Header("Overview Marker (俯瞰時のノード追従マーカー)")]
        [Tooltip("選択中ノードの頭上へ追従させるRectTransform（任意）")]
        [SerializeField] private RectTransform _overviewMarkerRoot;

        [Tooltip("追従マーカーに表示する簡易ステージ名テキスト（任意）")]
        [SerializeField] private TMP_Text _overviewStageNameText;

        [Tooltip("ノード頭上からさらに画面上方向へずらすピクセルオフセット")]
        [SerializeField] private Vector2 _markerScreenOffset = new Vector2(0f, 40f);

        [Header("Focused Detail Panel (寄り時のステージ詳細パネル)")]
        [SerializeField] private GameObject _detailPanelRoot;
        [SerializeField] private TMP_Text _detailStageNameText;
        [SerializeField] private TMP_Text _detailDescriptionText;
        [SerializeField] private Image _detailThumbnailImage;
        [SerializeField] private GameObject _clearedBadge;
        [SerializeField] private TMP_Text _detailCollectibleCountText;
        [SerializeField] private Image[] _detailCollectibleSlotIcons;
        [SerializeField] private Color _collectibleUncollectedColor = new Color(0.25f, 0.25f, 0.25f, 0.6f);
        [SerializeField] private Color _collectibleCollectedColor = new Color(1.0f, 0.85f, 0.2f, 1.0f);
        [SerializeField] private Button _startButton;
        [SerializeField] private Button _backButton;

        [Header("Guide")]
        [Tooltip("操作ガイド表示テキスト（状態に応じて文言を切り替え、任意）")]
        [SerializeField] private TMP_Text _controlGuideText;

        private Camera _mainCamera;
        private Canvas _rootCanvas;
        private RectTransform _canvasRect;
        private StageNode _currentNode;
        private StageSelectState _currentState = StageSelectState.Overview;
        private readonly HashSet<int> _collectedSlotBuffer = new HashSet<int>();

        private void Awake()
        {
            _mainCamera = Camera.main;
            _rootCanvas = GetComponentInParent<Canvas>();
            if (_rootCanvas != null)
            {
                _canvasRect = _rootCanvas.GetComponent<RectTransform>();
            }

            if (_startButton != null)
            {
                _startButton.onClick.AddListener(HandleStartButtonClicked);
            }
            if (_backButton != null)
            {
                _backButton.onClick.AddListener(HandleBackButtonClicked);
            }
        }

        private void OnEnable()
        {
            if (_controller == null)
            {
                _controller = FindFirstObjectByType<StageSelectController>();
            }

            if (_controller != null)
            {
                _controller.OnHighlightedNodeChanged += HandleHighlightedNodeChanged;
                _controller.OnStateChanged += HandleStateChanged;
                _controller.OnProgressRefreshed += HandleProgressRefreshed;
            }
        }

        private void OnDisable()
        {
            if (_controller != null)
            {
                _controller.OnHighlightedNodeChanged -= HandleHighlightedNodeChanged;
                _controller.OnStateChanged -= HandleStateChanged;
                _controller.OnProgressRefreshed -= HandleProgressRefreshed;
            }
        }

        private void Start()
        {
            if (_controller != null)
            {
                _currentNode = _controller.HighlightedNode;
                _currentState = _controller.CurrentState;
                RefreshView();
            }
        }

        private void LateUpdate()
        {
            if (_currentState == StageSelectState.Overview)
            {
                UpdateOverviewMarkerPosition();
            }
        }

        private void HandleHighlightedNodeChanged(StageNode node)
        {
            _currentNode = node;
            RefreshView();
        }

        private void HandleStateChanged(StageSelectState state, StageNode node)
        {
            _currentState = state;
            _currentNode = node;
            RefreshView();
        }

        private void HandleProgressRefreshed()
        {
            RefreshView();
        }

        private void HandleStartButtonClicked()
        {
            _controller?.ConfirmFocusedStage();
        }

        private void HandleBackButtonClicked()
        {
            _controller?.CancelFocus();
        }

        private void RefreshView()
        {
            bool isOverview = _currentState == StageSelectState.Overview;
            bool isFocused = _currentState == StageSelectState.Focused;

            if (_overviewMarkerRoot != null)
            {
                _overviewMarkerRoot.gameObject.SetActive(isOverview && _currentNode != null);
            }
            if (_detailPanelRoot != null)
            {
                _detailPanelRoot.SetActive(isFocused && _currentNode != null);
            }

            StageData data = _currentNode != null ? _currentNode.StageData : null;
            if (data != null)
            {
                if (_overviewStageNameText != null)
                {
                    _overviewStageNameText.text = data.DisplayName;
                }
                if (_detailStageNameText != null)
                {
                    _detailStageNameText.text = data.DisplayName;
                }
                if (_detailDescriptionText != null)
                {
                    _detailDescriptionText.text = data.Description;
                }
                if (_detailThumbnailImage != null)
                {
                    bool hasThumb = data.Thumbnail != null;
                    _detailThumbnailImage.enabled = hasThumb;
                    if (hasThumb)
                    {
                        _detailThumbnailImage.sprite = data.Thumbnail;
                    }
                }
                if (_clearedBadge != null)
                {
                    _clearedBadge.SetActive(_currentNode.IsCleared);
                }

                UpdateCollectibleView(data);
            }

            if (_controlGuideText != null)
            {
                if (isOverview)
                {
                    _controlGuideText.text = "移動: スティック / WASD / マウス　決定: A / Enter / クリック　メニュー: Start / Esc";
                }
                else if (isFocused)
                {
                    _controlGuideText.text = "出発: A / Enter / クリック　戻る: B / Backspace / 右クリック";
                }
            }

            if (isOverview)
            {
                UpdateOverviewMarkerPosition();
            }
        }

        private void UpdateCollectibleView(StageData data)
        {
            _collectedSlotBuffer.Clear();
            IReadOnlyCollection<int> collectedSlots = _controller != null ? _controller.GetCollectedSlots(data) : null;
            if (collectedSlots != null)
            {
                foreach (int slot in collectedSlots)
                {
                    _collectedSlotBuffer.Add(slot);
                }
            }

            int totalCount = data.TotalCollectibleCount;
            if (_detailCollectibleCountText != null)
            {
                _detailCollectibleCountText.text = $"{_collectedSlotBuffer.Count} / {totalCount}";
            }

            if (_detailCollectibleSlotIcons == null || _detailCollectibleSlotIcons.Length == 0) return;

            for (int i = 0; i < _detailCollectibleSlotIcons.Length; i++)
            {
                Image icon = _detailCollectibleSlotIcons[i];
                if (icon == null) continue;

                bool isWithinRange = i < totalCount;
                icon.gameObject.SetActive(isWithinRange);
                if (!isWithinRange) continue;

                icon.color = _collectedSlotBuffer.Contains(i)
                    ? _collectibleCollectedColor
                    : _collectibleUncollectedColor;
            }
        }

        private void UpdateOverviewMarkerPosition()
        {
            if (_overviewMarkerRoot == null || _currentNode == null || _mainCamera == null || _canvasRect == null)
            {
                return;
            }

            Vector3 screenPos = _mainCamera.WorldToScreenPoint(_currentNode.MarkerWorldPosition);
            bool isVisible = screenPos.z > 0f;
            if (_overviewMarkerRoot.gameObject.activeSelf != isVisible)
            {
                _overviewMarkerRoot.gameObject.SetActive(isVisible);
            }
            if (!isVisible) return;

            Camera uiCamera = (_rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? _rootCanvas.worldCamera
                : null;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPos, uiCamera, out Vector2 localPoint))
            {
                _overviewMarkerRoot.anchoredPosition = localPoint + _markerScreenOffset;
            }
        }
    }
}
