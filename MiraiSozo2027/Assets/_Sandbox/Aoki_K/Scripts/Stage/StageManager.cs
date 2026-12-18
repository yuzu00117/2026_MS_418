using System;
using System.Collections;
using System.Collections.Generic;
using Aura.Collectibles;
using Aura.Core;
using Aura.Entities;
using Aura.Inspector;
using Aura.StageSelect;
using SceneFlow;
using UnityEngine;
using UnityEngine.Events;

namespace Aura.Stage
{
    /// <summary>
    /// 各ステージシーンに1つ配置し、ステージ進行・収集アイテム管理・クリアAPI・リザルトUI生成を統括するマネージャー。
    /// 外部オブジェクト（ゴール、ボス、ギミック等）から ClearStage() を呼び出してクリアを通知する。
    /// </summary>
    public class StageManager : MonoBehaviour
    {
        private const int DefaultMinimumSlots = 0;

        /// <summary>現在アクティブなステージシーンの StageManager 参照（シーンローカル）</summary>
        public static StageManager Current { get; private set; }

        /// <summary>
        /// 次フェーズのセーブ＆ロードシステムが自分を登録するための永続化フック。
        /// 未登録（null）の場合はセーブ無しモードとして動作する。
        /// </summary>
        public static IStagePersistenceHook PersistenceHook { get; set; }

        [Header("Stage Identity")]
        [Tooltip("このステージに対応する StageData（未設定時はシーン名を仮IDとして使用）")]
        [SerializeField] private StageData _stageData;

        [Header("Collectibles (収集要素設定)")]
        [Tooltip("ステージ内の収集アイテム一覧（空の場合は Start でシーン内から自動収集）")]
        [SerializeField] private List<StageCollectible> _collectibles = new List<StageCollectible>();

        [Tooltip("死亡時・途中離脱時の収集アイテム保持ルール")]
        [SerializeField] private CollectibleRetentionSettings _retentionSettings = new CollectibleRetentionSettings();

        [Header("Result UI & Scene Transitions")]
        [Tooltip("クリア時に自動生成する StageResultUI のプレハブ")]
        [SerializeField] private StageResultUI _resultUIPrefab;

        [Tooltip("クリア確定からリザルトUIを表示するまでの待機時間（秒・演出用）")]
        [SerializeField, Min(0f)] private float _resultShowDelay = 0f;

        [Tooltip("リザルトUIの「ステージセレクトへ」ボタンで戻る先シーン")]
        [SerializeField] private SceneReference _stageSelectScene = new SceneReference();

        [Tooltip("リザルトUIの「次のステージへ」ボタンの遷移先（未設定時はボタン非表示）")]
        [SerializeField] private SceneReference _nextStageScene = new SceneReference();

        [Header("Events")]
        [Tooltip("ステージクリア時に呼ばれるイベント（演出・SE・シネマカメラ再生等に利用）")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onStageCleared = new UnityEvent();

        private readonly Dictionary<int, StageCollectible> _collectibleBySlot = new Dictionary<int, StageCollectible>();
        private readonly HashSet<object> _clearBlockers = new HashSet<object>();
        private CollectibleState[] _slotStates = Array.Empty<CollectibleState>();
        private Player _boundPlayer;
        private StageResultUI _spawnedResultUI;
        private Coroutine _resultCoroutine;
        private bool _isClearPending;

        public StagePlayState PlayState { get; private set; } = StagePlayState.Playing;
        public bool IsClearPending => _isClearPending;
        public bool IsClearBlocked
        {
            get
            {
                CleanupDestroyedClearBlockers();
                return _clearBlockers.Count > 0;
            }
        }
        public StageData StageData => _stageData;
        public string StageId => _stageData != null && !string.IsNullOrEmpty(_stageData.StageId)
            ? _stageData.StageId
            : gameObject.scene.name;
        public string StageDisplayName => _stageData != null && !string.IsNullOrEmpty(_stageData.DisplayName)
            ? _stageData.DisplayName
            : gameObject.scene.name;
        public CollectibleRetentionSettings RetentionSettings => _retentionSettings;
        public IReadOnlyList<CollectibleState> SlotStates => _slotStates;

        /// <summary>収集スロットの状態が変化（初期化・取得・リセット）したときに発火</summary>
        public event Action<IReadOnlyList<CollectibleState>> OnCollectibleStatesChanged;

        /// <summary>ステージがクリアされたときに発火</summary>
        public event Action<StageClearResult> OnStageCleared;

        /// <summary>リザルトUIを出したときに発火（HUD を消すときなどに使う）</summary>
        public event Action OnResultShown;

        private void Awake()
        {
            if (Current != null && Current != this)
            {
                Debug.LogWarning($"{nameof(StageManager)}: 同一シーン内に複数の StageManager が存在します。", this);
            }
            Current = this;
        }

        private void OnEnable()
        {
            GameManager.OnPlayerSpawned += HandlePlayerSpawned;
        }

        private void OnDisable()
        {
            GameManager.OnPlayerSpawned -= HandlePlayerSpawned;
            UnbindPlayer();
            UnsubscribeCollectibles();
        }

        private void OnDestroy()
        {
            _clearBlockers.Clear();
            _isClearPending = false;
            if (Current == this)
            {
                Current = null;
            }
        }

        private void Update()
        {
            // クリア予約中にブロッカー側が RemoveClearBlocker を呼ばずに破棄された場合の安全回収
            if (_isClearPending && PlayState == StagePlayState.Playing && !IsClearBlocked)
            {
                ExecuteClearStage();
            }
        }

        /// <summary>
        /// 演出カメラ再生中など、ステージクリア処理の実行を一時待機させるブロッカーを登録する。
        /// ブロック中に ClearStage() が呼ばれた場合は予約状態となり、全ブロッカー解除時に自動実行される。
        /// </summary>
        public void AddClearBlocker(object blocker)
        {
            if (blocker == null) return;
            _clearBlockers.Add(blocker);
        }

        /// <summary>
        /// 登録したクリア待機ブロッカーを解除する。
        /// canExecutePendingIfUnblocked が true の場合は全ブロッカー解除時に予約クリアを即実行し、
        /// false の場合は後始末・破棄時の誤発火を防ぐためクリア予約もキャンセルする。
        /// </summary>
        public void RemoveClearBlocker(object blocker, bool canExecutePendingIfUnblocked = true)
        {
            if (blocker == null) return;
            _clearBlockers.Remove(blocker);

            if (!canExecutePendingIfUnblocked)
            {
                _isClearPending = false;
                return;
            }

            if (_isClearPending && PlayState == StagePlayState.Playing && !IsClearBlocked)
            {
                ExecuteClearStage();
            }
        }

        private void CleanupDestroyedClearBlockers()
        {
            if (_clearBlockers.Count == 0) return;
            _clearBlockers.RemoveWhere(blocker => blocker == null || (blocker is UnityEngine.Object unityObj && unityObj == null));
        }

        private void Start()
        {
            StageRunSession.BeginOrResume(StageId, gameObject.scene.path, _retentionSettings);
            InitializeCollectibles();
            TryBindExistingPlayer();
        }

        /// <summary>
        /// ステージクリアを確定させる公開API。
        /// 外部オブジェクト（ゴール、ボス、ギミックの UnityEvent 等）から呼び出す。
        /// 演出カメラ等でクリア待機ブロック中の場合は予約され、解除された瞬間に自動実行される。
        /// </summary>
        [ShowInEventMenu]
        public void ClearStage()
        {
            if (PlayState != StagePlayState.Playing) return;

            if (IsClearBlocked)
            {
                _isClearPending = true;
                return;
            }

            ExecuteClearStage();
        }

        private void ExecuteClearStage()
        {
            if (PlayState != StagePlayState.Playing) return;

            _isClearPending = false;
            PlayState = StagePlayState.Cleared;

            // クリア時点の獲得済みスロット一覧を集計（永続化フック連携用）
            List<int> allCollectedSlots = GatherAllCollectedSlots();
            PersistenceHook?.CommitStageClear(StageId, allCollectedSlots);

            // クリア結果スナップショットを生成（セッション破棄前に現在のスロット状態を固定）
            CollectibleState[] snapshot = new CollectibleState[_slotStates.Length];
            Array.Copy(_slotStates, snapshot, _slotStates.Length);

            SceneReference retryScene = _stageData != null ? _stageData.TargetScene : null;
            StageClearResult result = new StageClearResult(
                StageId,
                StageDisplayName,
                _stageData,
                snapshot,
                _stageSelectScene,
                _nextStageScene,
                retryScene
            );

            // クリアしたため、今回挑戦の一時セッションは終了する
            StageRunSession.Clear();

            OnStageCleared?.Invoke(result);
            _onStageCleared?.Invoke();

            if (_resultUIPrefab != null)
            {
                if (_resultShowDelay > 0f)
                {
                    // リザルト表示待機中にプレイヤーが操作できてしまわないよう入力を止めておく
                    if (GameManager.Actions != null)
                    {
                        GameManager.Actions.Player.Disable();
                    }

                    if (_resultCoroutine != null)
                    {
                        StopCoroutine(_resultCoroutine);
                    }
                    _resultCoroutine = StartCoroutine(ShowResultAfterDelay(result));
                }
                else
                {
                    SpawnResultUI(result);
                }
            }
        }

        /// <summary>
        /// 現在のプレイで仮取得した収集アイテムをすべて未取得へリセットし、アイテムを再出現させる。
        /// </summary>
        [ShowInEventMenu]
        public void ResetPendingCollectibles()
        {
            StageRunSession.ClearPendingSlots();

            for (int i = 0; i < _slotStates.Length; i++)
            {
                if (_slotStates[i] == CollectibleState.CollectedThisRun)
                {
                    _slotStates[i] = CollectibleState.Uncollected;
                    if (_collectibleBySlot.TryGetValue(i, out StageCollectible item) && item != null)
                    {
                        item.ApplyState(CollectibleState.Uncollected);
                    }
                }
            }

            OnCollectibleStatesChanged?.Invoke(_slotStates);
        }

        /// <summary>
        /// 外部やデバッグからプレイヤー死亡時の収集アイテム処理を明示的に通知したい場合に呼ぶ
        /// </summary>
        public void NotifyPlayerDied()
        {
            if (PlayState != StagePlayState.Playing) return;

            if (_retentionSettings != null && !_retentionSettings.KeepOnDeath)
            {
                ResetPendingCollectibles();
            }
        }

        private void InitializeCollectibles()
        {
            if (_collectibles.Count == 0)
            {
                _collectibles.AddRange(FindObjectsByType<StageCollectible>(FindObjectsSortMode.None));
            }

            _collectibleBySlot.Clear();
            int maxSlotIndex = -1;

            for (int i = 0; i < _collectibles.Count; i++)
            {
                StageCollectible item = _collectibles[i];
                if (item == null) continue;

                if (_collectibleBySlot.ContainsKey(item.SlotIndex))
                {
                    Debug.LogWarning(
                        $"{nameof(StageManager)}: 収集アイテムの SlotIndex ({item.SlotIndex}) が重複しています。",
                        item
                    );
                    continue;
                }

                _collectibleBySlot.Add(item.SlotIndex, item);
                item.OnCollected += HandleCollectiblePickedUp;

                if (item.SlotIndex > maxSlotIndex)
                {
                    maxSlotIndex = item.SlotIndex;
                }
            }

            int slotCount = maxSlotIndex >= 0 ? maxSlotIndex + 1 : DefaultMinimumSlots;
            _slotStates = new CollectibleState[slotCount];

            // 1. セーブデータ（次フェーズ接続時）から既取得スロットを反映
            IReadOnlyCollection<int> savedSlots = PersistenceHook != null
                ? PersistenceHook.GetSavedCollectedSlots(StageId)
                : null;

            if (savedSlots != null)
            {
                foreach (int slot in savedSlots)
                {
                    if (slot >= 0 && slot < _slotStates.Length)
                    {
                        _slotStates[slot] = CollectibleState.AlreadySaved;
                    }
                }
            }

            // 2. 今回の挑戦セッション（死亡リトライ引き継ぎ分）を反映
            foreach (int slot in StageRunSession.PendingSlots)
            {
                if (slot >= 0 && slot < _slotStates.Length && _slotStates[slot] == CollectibleState.Uncollected)
                {
                    _slotStates[slot] = CollectibleState.CollectedThisRun;
                }
            }

            // 3. 各3D収集アイテムへ初期状態を適用
            foreach (KeyValuePair<int, StageCollectible> pair in _collectibleBySlot)
            {
                pair.Value.ApplyState(_slotStates[pair.Key]);
            }

            OnCollectibleStatesChanged?.Invoke(_slotStates);
        }

        private void UnsubscribeCollectibles()
        {
            foreach (StageCollectible item in _collectibleBySlot.Values)
            {
                if (item != null)
                {
                    item.OnCollected -= HandleCollectiblePickedUp;
                }
            }
        }

        private void HandleCollectiblePickedUp(StageCollectible item)
        {
            if (item == null || PlayState != StagePlayState.Playing) return;

            int slot = item.SlotIndex;
            if (slot < 0 || slot >= _slotStates.Length) return;

            // 既に保存済みのスロットに触れた場合は状態を変えず演出のみとする
            if (_slotStates[slot] == CollectibleState.AlreadySaved) return;

            _slotStates[slot] = CollectibleState.CollectedThisRun;
            StageRunSession.AddPendingSlot(slot);

            OnCollectibleStatesChanged?.Invoke(_slotStates);
        }

        private List<int> GatherAllCollectedSlots()
        {
            List<int> slots = new List<int>(_slotStates.Length);
            for (int i = 0; i < _slotStates.Length; i++)
            {
                if (_slotStates[i] == CollectibleState.CollectedThisRun || _slotStates[i] == CollectibleState.AlreadySaved)
                {
                    slots.Add(i);
                }
            }
            return slots;
        }

        private void TryBindExistingPlayer()
        {
            if (GameManager.Instance != null && GameManager.Instance.CurrentPlayer != null)
            {
                BindPlayer(GameManager.Instance.CurrentPlayer);
                return;
            }

            Player existingPlayer = FindFirstObjectByType<Player>();
            if (existingPlayer != null)
            {
                BindPlayer(existingPlayer);
            }
        }

        private void HandlePlayerSpawned(Player player)
        {
            BindPlayer(player);
        }

        private void BindPlayer(Player player)
        {
            if (_boundPlayer == player) return;

            UnbindPlayer();
            _boundPlayer = player;
            if (_boundPlayer != null)
            {
                _boundPlayer.OnDied += HandlePlayerDied;
            }
        }

        private void UnbindPlayer()
        {
            if (_boundPlayer != null)
            {
                _boundPlayer.OnDied -= HandlePlayerDied;
                _boundPlayer = null;
            }
        }

        private void HandlePlayerDied()
        {
            NotifyPlayerDied();
        }

        private IEnumerator ShowResultAfterDelay(StageClearResult result)
        {
            yield return new WaitForSecondsRealtime(_resultShowDelay);
            _resultCoroutine = null;
            SpawnResultUI(result);
        }

        private void SpawnResultUI(StageClearResult result)
        {
            if (_spawnedResultUI != null || _resultUIPrefab == null) return;

            _spawnedResultUI = Instantiate(_resultUIPrefab);
            _spawnedResultUI.Initialize(result);
            OnResultShown?.Invoke();
        }

#if UNITY_EDITOR
        [ContextMenu("Debug: ステージクリアを実行 (ClearStage)")]
        private void DebugClearStage()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Playモード中に実行してください。");
                return;
            }
            ClearStage();
        }
#endif
    }
}
