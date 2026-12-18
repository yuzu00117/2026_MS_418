using System;
using System.Collections.Generic;
using Aura.Collectibles;
using Aura.Core;
using SceneFlow;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aura.Stage
{
    /// <summary>
    /// ステージクリア時に StageManager が生成するリザルトUI。
    /// クリア情報の表示および、ステージセレクト／リトライ／次ステージへのシーン遷移を担当する。
    /// </summary>
    public class StageResultUI : MonoBehaviour
    {
        [Serializable]
        public struct CollectibleSlotView
        {
            [Tooltip("スロット全体のオブジェクト（UI_Res_GRAVTEAR_Back 等）。ステージの総スロット数を超える枠は非表示になる")]
            [SerializeField] private GameObject _slotRoot;

            [Tooltip("取得済み（CollectedThisRun / AlreadySaved）のときだけ表示する前面オブジェクト（UI_Res_GRAVTEAR_Front 等）")]
            [SerializeField] private GameObject _frontVisual;

            public GameObject SlotRoot => _slotRoot;
            public GameObject FrontVisual => _frontVisual;
        }

        [Header("Text References (任意)")]
        [SerializeField] private TMP_Text _stageNameText;
        [SerializeField] private TMP_Text _collectibleSummaryText;

        [Header("Collectible Slots (Back / Front 構成)")]
        [Tooltip("スロット番号順（0, 1, 2...）に並べる収集枠（Back が親、Front が子）")]
        [SerializeField] private CollectibleSlotView[] _collectibleSlots;

        [Header("Collectible Slot Icons (旧方式・任意)")]
        [Tooltip("スロット番号順（0, 1, 2...）に並べる獲得状況アイコン")]
        [SerializeField] private Image[] _slotIcons;

        [SerializeField] private Color _uncollectedColor = new Color(0.25f, 0.25f, 0.25f, 0.6f);
        [SerializeField] private Color _newlyCollectedColor = new Color(1.0f, 0.85f, 0.2f, 1.0f);
        [SerializeField] private Color _alreadySavedColor = new Color(0.9f, 0.7f, 0.2f, 0.85f);

        [Header("Navigation Buttons")]
        [SerializeField] private Button _nextStageButton;
        [SerializeField] private Button _stageSelectButton;
        [SerializeField] private Button _retryButton;

        [Header("Behavior")]
        [Tooltip("リザルト表示中にポーズメニュー起動を禁止するか")]
        [SerializeField] private bool _blockPauseWhileOpen = true;

        private StageClearResult _result;
        private bool _isTransitionRequested;

        private void Awake()
        {
            if (_blockPauseWhileOpen && GetComponent<PauseBlocker>() == null)
            {
                gameObject.AddComponent<PauseBlocker>();
            }

            if (_nextStageButton != null)
            {
                _nextStageButton.onClick.AddListener(HandleNextStageClicked);
            }
            if (_stageSelectButton != null)
            {
                _stageSelectButton.onClick.AddListener(HandleStageSelectClicked);
            }
            if (_retryButton != null)
            {
                _retryButton.onClick.AddListener(HandleRetryClicked);
            }
        }

        /// <summary>
        /// StageManager から生成直後に呼び出され、結果表示とUI操作モードへの切替を行う
        /// </summary>
        public void Initialize(StageClearResult result)
        {
            _result = result;
            _isTransitionRequested = false;

            ApplyResultView(result);
            EnterResultInputMode();
            SelectInitialButton();
        }

        private void Update()
        {
            if (_isTransitionRequested || _result == null) return;

            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null) return;

            GameObject current = eventSystem.currentSelectedGameObject;
            if (current != null && current.activeInHierarchy) return;

            // 背景クリック等でフォーカスが外れた場合、パッド／キーボード操作が効かなくなるのを防ぐ
            SelectInitialButton();
        }

        private void ApplyResultView(StageClearResult result)
        {
            if (result == null) return;

            if (_stageNameText != null)
            {
                _stageNameText.text = result.StageDisplayName;
            }

            if (_collectibleSummaryText != null)
            {
                _collectibleSummaryText.text = $"{result.TotalCollectedCount} / {result.TotalSlotCount}";
            }

            UpdateSlotIcons(result.SlotStates);

            if (_nextStageButton != null)
            {
                bool hasNextStage = result.NextStageScene != null && result.NextStageScene.IsAssigned;
                _nextStageButton.gameObject.SetActive(hasNextStage);
            }

            if (_stageSelectButton != null)
            {
                bool hasStageSelect = result.StageSelectScene != null && result.StageSelectScene.IsAssigned;
                _stageSelectButton.interactable = hasStageSelect;
            }
        }

        private void UpdateSlotIcons(IReadOnlyList<CollectibleState> slotStates)
        {
            int stateCount = slotStates != null ? slotStates.Count : 0;

            // Back / Front 重ね表示方式（本実装）
            if (_collectibleSlots != null && _collectibleSlots.Length > 0)
            {
                for (int i = 0; i < _collectibleSlots.Length; i++)
                {
                    CollectibleSlotView slot = _collectibleSlots[i];
                    bool isWithinRange = i < stateCount;

                    if (slot.SlotRoot != null)
                    {
                        slot.SlotRoot.SetActive(isWithinRange);
                    }

                    if (slot.FrontVisual != null)
                    {
                        bool isCollected = isWithinRange &&
                            (slotStates[i] == CollectibleState.CollectedThisRun ||
                             slotStates[i] == CollectibleState.AlreadySaved);
                        slot.FrontVisual.SetActive(isCollected);
                    }
                }
                return;
            }

            // 旧アイコン色替え方式（フォールバック）
            if (_slotIcons == null || _slotIcons.Length == 0) return;

            for (int i = 0; i < _slotIcons.Length; i++)
            {
                Image icon = _slotIcons[i];
                if (icon == null) continue;

                bool isWithinRange = i < stateCount;
                icon.gameObject.SetActive(isWithinRange);
                if (!isWithinRange) continue;

                switch (slotStates[i])
                {
                    case CollectibleState.CollectedThisRun:
                        icon.color = _newlyCollectedColor;
                        break;
                    case CollectibleState.AlreadySaved:
                        icon.color = _alreadySavedColor;
                        break;
                    default:
                        icon.color = _uncollectedColor;
                        break;
                }
            }
        }

        private void EnterResultInputMode()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (GameManager.Actions != null)
            {
                GameManager.Actions.Player.Disable();
                GameManager.Actions.UI.Enable();
            }
        }

        private void SelectInitialButton()
        {
            if (EventSystem.current == null) return;

            Button initialButton = null;
            if (_nextStageButton != null && _nextStageButton.gameObject.activeInHierarchy && _nextStageButton.interactable)
            {
                initialButton = _nextStageButton;
            }
            else if (_stageSelectButton != null && _stageSelectButton.gameObject.activeInHierarchy && _stageSelectButton.interactable)
            {
                initialButton = _stageSelectButton;
            }
            else if (_retryButton != null && _retryButton.gameObject.activeInHierarchy && _retryButton.interactable)
            {
                initialButton = _retryButton;
            }

            if (initialButton != null)
            {
                EventSystem.current.SetSelectedGameObject(initialButton.gameObject);
            }
        }

        private void HandleNextStageClicked()
        {
            if (_result == null) return;
            TransitionToScene(_result.NextStageScene);
        }

        private void HandleStageSelectClicked()
        {
            if (_result == null) return;
            TransitionToScene(_result.StageSelectScene);
        }

        private void HandleRetryClicked()
        {
            if (_isTransitionRequested || SceneTransition.IsTransitioning) return;

            StageRunSession.Clear();

            if (_result != null && _result.RetryScene != null && _result.RetryScene.IsAssigned)
            {
                TransitionToScene(_result.RetryScene);
                return;
            }

            // RetryScene 未設定時は現在のシーンを再読み込みする
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.buildIndex >= 0)
            {
                _isTransitionRequested = true;
                SceneManager.LoadScene(activeScene.buildIndex);
            }
            else
            {
                Debug.LogWarning($"{nameof(StageResultUI)}: 現在のシーン '{activeScene.name}' が Build Settings に未登録のためリトライできません。");
            }
        }

        private void TransitionToScene(SceneReference targetScene)
        {
            if (_isTransitionRequested || SceneTransition.IsTransitioning) return;

            if (targetScene == null || !targetScene.IsAssigned)
            {
                Debug.LogWarning($"{nameof(StageResultUI)}: 遷移先シーンが設定されていません。", this);
                return;
            }

            if (SceneTransition.HasLoader)
            {
                _isTransitionRequested = true;
                SceneTransition.Go(targetScene);
                if (!SceneTransition.IsTransitioning)
                {
                    _isTransitionRequested = false;
                }
            }
            else
            {
                if (!Application.CanStreamedLevelBeLoaded(targetScene.ScenePath))
                {
                    Debug.LogWarning($"{nameof(StageResultUI)}: シーン '{targetScene.SceneName}' が Build Settings に登録されていません。");
                    return;
                }

                _isTransitionRequested = true;
                SceneManager.LoadScene(targetScene.ScenePath);
            }
        }
    }
}
