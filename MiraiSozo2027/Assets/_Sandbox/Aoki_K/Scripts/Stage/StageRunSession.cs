using System.Collections.Generic;
using Aura.Collectibles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aura.Stage
{
    /// <summary>
    /// シーン再読み込み（死亡リトライ等）を跨いで、そのステージ挑戦中の仮取得収集スロットを一時保持するメモリセッション。
    /// ・同一シーン再読み込みかつ KeepOnDeath が true の場合は仮取得を維持する
    /// ・別シーンへ途中離脱した場合は ResetOnStageExit に従って自動で破棄する
    /// </summary>
    public static class StageRunSession
    {
        private static readonly HashSet<int> _pendingSlots = new HashSet<int>();
        private static string _activeStageKey;
        private static string _activeScenePath;
        private static bool _resetOnStageExit = true;
        private static bool _isListeningSceneLoad;

        public static IReadOnlyCollection<int> PendingSlots => _pendingSlots;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Clear();
            if (_isListeningSceneLoad)
            {
                SceneManager.sceneLoaded -= HandleSceneLoaded;
                _isListeningSceneLoad = false;
            }
        }

        /// <summary>
        /// ステージ開始時にセッションを開始または引き継ぐ
        /// </summary>
        public static void BeginOrResume(string stageKey, string scenePath, CollectibleRetentionSettings settings)
        {
            EnsureSceneLoadListener();

            bool keepOnDeath = settings == null || settings.KeepOnDeath;
            bool isSameStage = !string.IsNullOrEmpty(_activeStageKey)
                && _activeStageKey == stageKey
                && _activeScenePath == scenePath;

            if (!isSameStage || !keepOnDeath)
            {
                _pendingSlots.Clear();
            }

            _activeStageKey = stageKey;
            _activeScenePath = scenePath;
            _resetOnStageExit = settings == null || settings.ResetOnStageExit;
        }

        /// <summary>仮取得スロットを追加する</summary>
        public static bool AddPendingSlot(int slotIndex)
        {
            if (slotIndex < 0) return false;
            return _pendingSlots.Add(slotIndex);
        }

        /// <summary>仮取得スロットのみをリセットする（同一ステージ内で死亡リセットする場合など）</summary>
        public static void ClearPendingSlots()
        {
            _pendingSlots.Clear();
        }

        /// <summary>セッション全体を完全に終了・破棄する（クリア確定時や明示的離脱時）</summary>
        public static void Clear()
        {
            _pendingSlots.Clear();
            _activeStageKey = null;
            _activeScenePath = null;
            _resetOnStageExit = true;
        }

        private static void EnsureSceneLoadListener()
        {
            if (_isListeningSceneLoad) return;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            _isListeningSceneLoad = true;
        }

        private static void HandleSceneLoaded(Scene loadedScene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (!_resetOnStageExit || string.IsNullOrEmpty(_activeScenePath)) return;

            // 別のシーン（ステージセレクトや別ステージ等）へ移動したら仮取得セッションを自動破棄する
            if (loadedScene.path != _activeScenePath)
            {
                Clear();
            }
        }
    }
}
