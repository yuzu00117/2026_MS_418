using System.Collections.Generic;
using Aura.Stage;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.Collectibles
{
    /// <summary>
    /// ステージプレイ中に収集アイテム（スターコイン等）の獲得状況をスロットごとに表示するHUD。
    /// StageManager.OnCollectibleStatesChanged を購読して自動更新する。
    /// </summary>
    public class CollectibleHUD : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("監視対象の StageManager（未指定時は StageManager.Current を自動取得）")]
        [SerializeField] private StageManager _stageManager;

        [Tooltip("スロット番号順（0, 1, 2...）に並べるアイコンImage")]
        [SerializeField] private Image[] _slotIcons;

        [Header("Colors")]
        [Tooltip("未取得スロットの色（シルエット表現等）")]
        [SerializeField] private Color _uncollectedColor = new Color(0.2f, 0.2f, 0.2f, 0.55f);

        [Tooltip("今回のプレイで新規取得したスロットの色")]
        [SerializeField] private Color _collectedThisRunColor = new Color(1.0f, 0.85f, 0.2f, 1.0f);

        [Tooltip("過去のクリアで既に保存済みのスロットの色")]
        [SerializeField] private Color _alreadySavedColor = new Color(0.9f, 0.75f, 0.35f, 0.85f);

        private StageManager _boundManager;

        private void OnEnable()
        {
            TryBindManager();
        }

        private void Start()
        {
            // Awake/OnEnable の実行順で取得できなかった場合の再バインド
            if (_boundManager == null)
            {
                TryBindManager();
            }

            if (_boundManager != null)
            {
                UpdateView(_boundManager.SlotStates);
            }
        }

        private void OnDisable()
        {
            if (_boundManager != null)
            {
                _boundManager.OnCollectibleStatesChanged -= HandleStatesChanged;
                _boundManager = null;
            }
        }

        private void TryBindManager()
        {
            StageManager manager = _stageManager != null ? _stageManager : StageManager.Current;
            if (manager == null || _boundManager == manager) return;

            if (_boundManager != null)
            {
                _boundManager.OnCollectibleStatesChanged -= HandleStatesChanged;
            }

            _boundManager = manager;
            _boundManager.OnCollectibleStatesChanged += HandleStatesChanged;
            UpdateView(_boundManager.SlotStates);
        }

        private void HandleStatesChanged(IReadOnlyList<CollectibleState> states)
        {
            UpdateView(states);
        }

        private void UpdateView(IReadOnlyList<CollectibleState> states)
        {
            if (_slotIcons == null || _slotIcons.Length == 0) return;

            int count = states != null ? states.Count : 0;
            for (int i = 0; i < _slotIcons.Length; i++)
            {
                Image icon = _slotIcons[i];
                if (icon == null) continue;

                bool isVisible = i < count;
                icon.gameObject.SetActive(isVisible);
                if (!isVisible) continue;

                switch (states[i])
                {
                    case CollectibleState.CollectedThisRun:
                        icon.color = _collectedThisRunColor;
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
    }
}
