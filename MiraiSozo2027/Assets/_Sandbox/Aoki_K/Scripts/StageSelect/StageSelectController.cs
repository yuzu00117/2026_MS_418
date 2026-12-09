using System;
using System.Collections.Generic;
using Aura.Core;
using Aura.Progression;
using SceneFlow;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Aura.StageSelect
{
    /// <summary>
    /// ステージセレクト画面全体の司令塔。
    /// 入力（ゲームパッド・キーボード・マウス）を解釈し、カメラ・ノード・UIへイベント通知およびシーン遷移を行う。
    /// </summary>
    public class StageSelectController : MonoBehaviour
    {
        private const float NavigateDeadZone = 0.5f;
        private const float MinDirectionCos = 0.45f;          // 入力方向から約±63度以内を候補とする
        private const float NavigateInitialDelay = 0.35f;     // 押しっぱなし時の初回リピート待機秒
        private const float NavigateRepeatInterval = 0.18f;   // 押しっぱなし時の連続リピート間隔秒
        private const float MouseMoveThresholdSqr = 4.0f;     // マウスが2px以上動いたときのみホバー判定
        private const float RaycastMaxDistance = 500f;

        [Header("References")]
        [Tooltip("俯瞰・寄り制御を行うカメラ（未指定時は Camera.main から取得）")]
        [SerializeField] private StageSelectCamera _stageSelectCamera;

        [Tooltip("シーン上に配置したステージノード一覧（空の場合は Start で自動収集）")]
        [SerializeField] private List<StageNode> _stageNodes = new List<StageNode>();

        [Tooltip("マウスクリック／ホバー判定に使うレイヤー")]
        [SerializeField] private LayerMask _nodeLayerMask = ~0;

        [Tooltip("初期選択するノードのインデックス")]
        [SerializeField, Min(0)] private int _initialNodeIndex = 0;

        private Camera _raycastCamera;
        private InputSystem_Actions _localFallbackActions;
        private IStageProgressProvider _progressProvider;

        private StageSelectState _currentState = StageSelectState.Overview;
        private StageNode _highlightedNode;

        // 入力制御用キャッシュ
        private bool _isNavigateHeld;
        private float _nextRepeatTime;
        private Vector2 _lastMousePosition;
        private bool _wasPausedLastFrame;

        public StageSelectState CurrentState => _currentState;
        public StageNode HighlightedNode => _highlightedNode;

        /// <summary>ハイライト（カーソル対象）のノードが変わったときに発火</summary>
        public event Action<StageNode> OnHighlightedNodeChanged;

        /// <summary>画面状態（Overview / Focused / Transitioning）が変わったときに発火</summary>
        public event Action<StageSelectState, StageNode> OnStateChanged;

        /// <summary>未解放ステージを選択しようとしたときに発火（ロックSEや演出用）</summary>
        public event Action<StageNode> OnLockedStageRejected;

        /// <summary>進捗データ（クリア・収集・解放状態）が更新されたときに発火</summary>
        public event Action OnProgressRefreshed;

        private InputSystem_Actions ActiveActions =>
            GameManager.Actions != null ? GameManager.Actions : _localFallbackActions;

        private void Awake()
        {
            _progressProvider = StageProgressManager.Instance != null
                ? (IStageProgressProvider)StageProgressManager.Instance
                : new AllUnlockedStageProgress();

            if (_stageSelectCamera == null)
            {
                Camera mainCam = Camera.main;
                if (mainCam != null)
                {
                    _stageSelectCamera = mainCam.GetComponent<StageSelectCamera>();
                    _raycastCamera = mainCam;
                }
            }
            else
            {
                _raycastCamera = _stageSelectCamera.GetComponent<Camera>();
                if (_raycastCamera == null)
                {
                    _raycastCamera = Camera.main;
                }
            }
            StageSelectUI ui = FindFirstObjectByType<StageSelectUI>(FindObjectsInactive.Include);
            if (ui != null && !ui.gameObject.activeSelf)
            {
                ui.gameObject.SetActive(true);
            }
        }

        private void OnEnable()
        {
            EnsureInputReady();

            if (StageProgressManager.Instance != null)
            {
                StageProgressManager.Instance.OnProgressChanged += HandleProgressChanged;
            }

            // ステージセレクト画面ではマウスカーソルを自由操作にする
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnDisable()
        {
            if (StageProgressManager.Instance != null)
            {
                StageProgressManager.Instance.OnProgressChanged -= HandleProgressChanged;
            }

            if (_localFallbackActions != null)
            {
                _localFallbackActions.Disable();
            }
        }

        private void OnDestroy()
        {
            if (_localFallbackActions != null)
            {
                _localFallbackActions.Dispose();
                _localFallbackActions = null;
            }
        }

        private void Start()
        {
            if (_stageNodes.Count == 0)
            {
                _stageNodes.AddRange(FindObjectsByType<StageNode>(FindObjectsSortMode.None));
            }

            RefreshAllNodeProgress();

            if (_stageNodes.Count > 0)
            {
                int startIndex = Mathf.Clamp(_initialNodeIndex, 0, _stageNodes.Count - 1);
                SetHighlightedNode(_stageNodes[startIndex]);
            }

            if (Mouse.current != null)
            {
                _lastMousePosition = Mouse.current.position.ReadValue();
            }

            SetState(StageSelectState.Overview);
        }

        private void Update()
        {
            // ポーズ（オプションメニュー）中はステージセレクトの入力を完全に無視する
            bool isPaused = GameManager.Instance != null && GameManager.Instance.IsPaused;
            if (isPaused)
            {
                _wasPausedLastFrame = true;
                return;
            }

            // ポーズを閉じた直後のフレームは、キャンセル入力が貫通しないよう1フレームスキップする
            if (_wasPausedLastFrame)
            {
                _wasPausedLastFrame = false;
                return;
            }

            if (_currentState == StageSelectState.Transitioning || SceneTransition.IsTransitioning)
            {
                return;
            }

            InputSystem_Actions actions = ActiveActions;
            if (actions == null) return;

            if (_currentState == StageSelectState.Overview)
            {
                HandleOverviewInput(actions);
            }
            else if (_currentState == StageSelectState.Focused)
            {
                HandleFocusedInput(actions);
            }
        }

        /// <summary>外部から進捗プロバイダを差し替える（テスト・拡張用）</summary>
        public void SetProgressProvider(IStageProgressProvider provider)
        {
            _progressProvider = provider ?? new AllUnlockedStageProgress();
            RefreshAllNodeProgress();
            OnProgressRefreshed?.Invoke();
        }

        /// <summary>指定ステージの獲得済み収集スロット番号一覧を取得する</summary>
        public IReadOnlyCollection<int> GetCollectedSlots(StageData stageData)
        {
            if (_progressProvider == null || stageData == null)
            {
                return Array.Empty<int>();
            }
            return _progressProvider.GetCollectedSlots(stageData);
        }

        private void HandleProgressChanged()
        {
            // 実行中にセーブ削除や全解放トグルが行われた際、全ノードとUIへ即反映する
            if (_progressProvider is AllUnlockedStageProgress && StageProgressManager.Instance != null)
            {
                _progressProvider = StageProgressManager.Instance;
            }

            RefreshAllNodeProgress();

            if (_currentState == StageSelectState.Focused && _highlightedNode != null && !_highlightedNode.IsUnlocked)
            {
                SetState(StageSelectState.Overview);
            }

            OnProgressRefreshed?.Invoke();
        }

        /// <summary>UIボタン等から呼び出す「ステージへ出発」</summary>
        public void ConfirmFocusedStage()
        {
            if (_currentState != StageSelectState.Focused || _highlightedNode == null) return;

            StageData data = _highlightedNode.StageData;
            if (data == null)
            {
                Debug.LogWarning($"{nameof(StageSelectController)}: StageData が未設定です。", _highlightedNode);
                return;
            }

            if (!_highlightedNode.IsUnlocked)
            {
                OnLockedStageRejected?.Invoke(_highlightedNode);
                return;
            }

            LoadStageScene(data);
        }

        /// <summary>UIボタン等から呼び出す「俯瞰へ戻る」</summary>
        public void CancelFocus()
        {
            if (_currentState != StageSelectState.Focused) return;
            SetState(StageSelectState.Overview);
        }

        private void EnsureInputReady()
        {
            if (GameManager.Actions != null)
            {
                GameManager.Actions.Player.Disable();
                GameManager.Actions.UI.Enable();
            }
            else
            {
                // GameManager を置かない単体テストシーン用フォールバック
                if (_localFallbackActions == null)
                {
                    _localFallbackActions = new InputSystem_Actions();
                }
                _localFallbackActions.Player.Disable();
                _localFallbackActions.UI.Enable();
            }
        }

        private void RefreshAllNodeProgress()
        {
            for (int i = 0; i < _stageNodes.Count; i++)
            {
                StageNode node = _stageNodes[i];
                if (node == null) continue;

                bool isUnlocked = _progressProvider.IsUnlocked(node.StageData);
                bool isCleared = _progressProvider.IsCleared(node.StageData);
                node.SetProgressState(isUnlocked, isCleared);
            }
        }

        private void HandleOverviewInput(InputSystem_Actions actions)
        {
            // 1. スティック／方向キーでの自由配置ノード移動
            Vector2 navigate = actions.UI.Navigate.ReadValue<Vector2>();
            if (navigate.magnitude >= NavigateDeadZone)
            {
                if (!_isNavigateHeld)
                {
                    _isNavigateHeld = true;
                    _nextRepeatTime = Time.unscaledTime + NavigateInitialDelay;
                    MoveHighlightByDirection(navigate.normalized);
                }
                else if (Time.unscaledTime >= _nextRepeatTime)
                {
                    _nextRepeatTime = Time.unscaledTime + NavigateRepeatInterval;
                    MoveHighlightByDirection(navigate.normalized);
                }
            }
            else
            {
                _isNavigateHeld = false;
            }

            // 2. マウスホバーでハイライト、1クリックでカメラ寄り（案A）
            HandleOverviewMouse();

            // 3. Submit（Enter / Space / ゲームパッド決定）でカメラ寄り
            if (actions.UI.Submit.triggered && _highlightedNode != null)
            {
                TryFocusNode(_highlightedNode);
            }
        }

        private void HandleOverviewMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || _raycastCamera == null) return;

            bool isOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (isOverUI) return;

            Vector2 mousePos = mouse.position.ReadValue();
            bool hasMoved = (mousePos - _lastMousePosition).sqrMagnitude >= MouseMoveThresholdSqr;
            bool isClicked = mouse.leftButton.wasPressedThisFrame;

            if (hasMoved)
            {
                _lastMousePosition = mousePos;
                StageNode hovered = RaycastStageNode(mousePos);
                if (hovered != null && hovered != _highlightedNode)
                {
                    SetHighlightedNode(hovered);
                }
            }

            if (isClicked)
            {
                StageNode clicked = RaycastStageNode(mousePos);
                if (clicked != null)
                {
                    SetHighlightedNode(clicked);
                    TryFocusNode(clicked);
                }
            }
        }

        private void HandleFocusedInput(InputSystem_Actions actions)
        {
            // キャンセル（UI.Cancel: 右クリック/ゲームパッドB または Backspace）で俯瞰へ戻る
            bool isBackspacePressed = Keyboard.current != null && Keyboard.current.backspaceKey.wasPressedThisFrame;
            if (actions.UI.Cancel.triggered || isBackspacePressed)
            {
                CancelFocus();
                return;
            }

            // Submit（UIボタンが選択されていない場合でも決定キーで出発可能）
            if (actions.UI.Submit.triggered)
            {
                ConfirmFocusedStage();
                return;
            }

            // 寄り状態で選択中のノード自身を左クリックしても出発できる（UI上クリックはUIボタンに任せる）
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                bool isOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (!isOverUI)
                {
                    StageNode clicked = RaycastStageNode(mouse.position.ReadValue());
                    if (clicked == _highlightedNode)
                    {
                        ConfirmFocusedStage();
                    }
                }
            }
        }

        /// <summary>
        /// カメラのビューポート座標（画面上の見え方）を基準に、入力方向へ最も自然につながるノードを探す
        /// </summary>
        private void MoveHighlightByDirection(Vector2 inputDir)
        {
            if (_highlightedNode == null || _raycastCamera == null || _stageNodes.Count <= 1) return;

            Vector3 currentVp = _raycastCamera.WorldToViewportPoint(_highlightedNode.transform.position);
            Vector2 currentPos2D = new Vector2(currentVp.x, currentVp.y);

            StageNode bestNode = null;
            float bestScore = float.PositiveInfinity;

            for (int i = 0; i < _stageNodes.Count; i++)
            {
                StageNode candidate = _stageNodes[i];
                if (candidate == null || candidate == _highlightedNode) continue;

                Vector3 candVp = _raycastCamera.WorldToViewportPoint(candidate.transform.position);
                if (candVp.z <= 0f) continue; // カメラ背面は除外

                Vector2 diff = new Vector2(candVp.x, candVp.y) - currentPos2D;
                float distance = diff.magnitude;
                if (distance < 0.001f) continue;

                float dot = Vector2.Dot(diff / distance, inputDir);
                if (dot < MinDirectionCos) continue;

                // 距離が近く、かつ入力方向と角度が一致するほどスコアが小さくなる
                float score = distance / (dot * dot);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestNode = candidate;
                }
            }

            if (bestNode != null)
            {
                SetHighlightedNode(bestNode);
            }
        }

        private StageNode RaycastStageNode(Vector2 screenPosition)
        {
            Ray ray = _raycastCamera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, RaycastMaxDistance, _nodeLayerMask))
            {
                return hit.collider.GetComponentInParent<StageNode>();
            }
            return null;
        }

        private void TryFocusNode(StageNode node)
        {
            if (node == null) return;

            if (!node.IsUnlocked)
            {
                OnLockedStageRejected?.Invoke(node);
                return;
            }

            SetState(StageSelectState.Focused);
        }

        private void SetHighlightedNode(StageNode node)
        {
            if (_highlightedNode == node) return;

            if (_highlightedNode != null)
            {
                _highlightedNode.SetHighlighted(false);
            }

            _highlightedNode = node;

            if (_highlightedNode != null)
            {
                _highlightedNode.SetHighlighted(true);
            }

            OnHighlightedNodeChanged?.Invoke(_highlightedNode);
        }

        private void SetState(StageSelectState newState)
        {
            _currentState = newState;

            for (int i = 0; i < _stageNodes.Count; i++)
            {
                if (_stageNodes[i] != null)
                {
                    _stageNodes[i].SetFocused(newState == StageSelectState.Focused && _stageNodes[i] == _highlightedNode);
                }
            }

            if (_stageSelectCamera != null)
            {
                if (newState == StageSelectState.Overview)
                {
                    _stageSelectCamera.MoveToOverview();
                }
                else if (newState == StageSelectState.Focused)
                {
                    _stageSelectCamera.MoveToNode(_highlightedNode);
                }
            }

            OnStateChanged?.Invoke(_currentState, _highlightedNode);
        }

        private void LoadStageScene(StageData data)
        {
            SceneReference targetScene = data.TargetScene;
            if (targetScene == null || !targetScene.IsAssigned)
            {
                Debug.LogWarning($"{nameof(StageSelectController)}: ステージ '{data.DisplayName}' の遷移先シーンが未設定です。");
                return;
            }

            if (SceneTransition.HasLoader)
            {
                SetState(StageSelectState.Transitioning);
                SceneTransition.Go(targetScene);

                // Build Settings 未登録等で遷移が開始されなかった場合に操作不能になるのを防ぐ
                if (!SceneTransition.IsTransitioning)
                {
                    SetState(StageSelectState.Focused);
                }
            }
            else
            {
                // ISceneLoader がシーンに無い単体テスト用のフォールバック遷移
                if (!Application.CanStreamedLevelBeLoaded(targetScene.ScenePath))
                {
                    Debug.LogWarning($"シーン '{targetScene.SceneName}' が Build Settings に登録されていません。");
                    return;
                }

                SetState(StageSelectState.Transitioning);
                SceneManager.LoadScene(targetScene.ScenePath);
            }
        }
    }
}
