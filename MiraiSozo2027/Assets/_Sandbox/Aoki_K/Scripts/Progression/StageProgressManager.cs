using System;
using System.Collections.Generic;
using Aura.Stage;
using Aura.StageSelect;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Aura.Progression
{
    /// <summary>
    /// ステージ進捗（クリア状況・獲得収集スロット・解放判定）を管理する常駐マネージャー。
    /// ・BeforeSceneLoad で自動生成・ロードされ、どのシーンから再生しても即座に機能する
    /// ・IStagePersistenceHook として StageManager へ自動登録される
    /// ・IStageProgressProvider として StageSelectController へ進捗情報を提供する
    /// </summary>
    [DefaultExecutionOrder(-550)]
    public sealed class StageProgressManager : MonoBehaviour, IStagePersistenceHook, IStageProgressProvider
    {
        public const string DebugUnlockAllPrefKey = "Aura.Progression.DebugUnlockAllStages";
        private static readonly int[] EmptySlots = Array.Empty<int>();

        public static StageProgressManager Instance { get; private set; }

        private GameSaveData _saveData = new GameSaveData();
        private readonly Dictionary<string, StageProgressRecord> _recordById = new Dictionary<string, StageProgressRecord>();

        /// <summary>進捗データ（クリア・収集・削除・デバッグ全解放切替）が変化したときに発火</summary>
        public event Action OnProgressChanged;

        /// <summary>デバッグ用の全ステージ解放モードが有効か（エディタ専用設定、ビルドでは常に false）</summary>
        public static bool IsDebugUnlockAllEnabled
        {
            get
            {
#if UNITY_EDITOR
                return EditorPrefs.GetBool(DebugUnlockAllPrefKey, false);
#else
                return false;
#endif
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;

            GameObject go = new GameObject(nameof(StageProgressManager));
            go.AddComponent<StageProgressManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            ReloadFromDisk();
            StageManager.PersistenceHook = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                if (ReferenceEquals(StageManager.PersistenceHook, this))
                {
                    StageManager.PersistenceHook = null;
                }
                Instance = null;
            }
        }

        //============================================================
        // IStagePersistenceHook 実装（StageManager 連携）
        //============================================================

        public IReadOnlyCollection<int> GetSavedCollectedSlots(string stageId)
        {
            if (string.IsNullOrEmpty(stageId)) return EmptySlots;
            if (_recordById.TryGetValue(stageId, out StageProgressRecord record) && record.CollectedSlots != null)
            {
                return record.CollectedSlots;
            }
            return EmptySlots;
        }

        public void CommitStageClear(string stageId, IReadOnlyCollection<int> collectedSlots)
        {
            if (string.IsNullOrEmpty(stageId)) return;

            StageProgressRecord record = GetOrCreateRecord(stageId);
            record.MarkCleared();
            record.MergeCollectedSlots(collectedSlots);

            SaveToDisk();
            OnProgressChanged?.Invoke();
        }

        //============================================================
        // IStageProgressProvider 実装（StageSelect 連携）
        //============================================================

        public bool IsUnlocked(StageData stageData)
        {
            if (stageData == null) return false;
            if (IsDebugUnlockAllEnabled) return true;

            IReadOnlyList<string> prerequisites = stageData.PrerequisiteStageIds;
            if (prerequisites == null || prerequisites.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < prerequisites.Count; i++)
            {
                string prereqId = prerequisites[i];
                if (string.IsNullOrWhiteSpace(prereqId)) continue;
                if (!IsCleared(prereqId))
                {
                    return false;
                }
            }

            return true;
        }

        public bool IsCleared(StageData stageData)
        {
            if (stageData == null) return false;
            return IsCleared(stageData.StageId);
        }

        public IReadOnlyCollection<int> GetCollectedSlots(StageData stageData)
        {
            if (stageData == null) return EmptySlots;
            return GetSavedCollectedSlots(stageData.StageId);
        }

        //============================================================
        // 公開操作 API
        //============================================================

        public bool IsCleared(string stageId)
        {
            if (string.IsNullOrEmpty(stageId)) return false;
            return _recordById.TryGetValue(stageId, out StageProgressRecord record) && record.IsCleared;
        }

        public IReadOnlyList<StageProgressRecord> GetAllRecords()
        {
            return _saveData.Stages;
        }

        public void ReloadFromDisk()
        {
            _saveData = SaveFileStorage.Load();
            RebuildLookup();
            OnProgressChanged?.Invoke();
        }

        public void SaveToDisk()
        {
            SaveFileStorage.Save(_saveData);
        }

        /// <summary>
        /// セーブファイルを削除し、メモリ上の進捗および一時セッションも初期化する（タイトルの「はじめから」やデバッグ用）
        /// </summary>
        public void DeleteSaveData()
        {
            SaveFileStorage.Delete();
            StageRunSession.Clear();
            _saveData = new GameSaveData();
            _recordById.Clear();
            OnProgressChanged?.Invoke();
        }

#if UNITY_EDITOR
        public static void SetDebugUnlockAll(bool enabled)
        {
            EditorPrefs.SetBool(DebugUnlockAllPrefKey, enabled);
            if (Instance != null)
            {
                Instance.OnProgressChanged?.Invoke();
            }
        }
#endif

        private StageProgressRecord GetOrCreateRecord(string stageId)
        {
            if (_recordById.TryGetValue(stageId, out StageProgressRecord existing))
            {
                return existing;
            }

            StageProgressRecord created = new StageProgressRecord(stageId);
            _saveData.Stages.Add(created);
            _recordById.Add(stageId, created);
            return created;
        }

        private void RebuildLookup()
        {
            _recordById.Clear();
            List<StageProgressRecord> stages = _saveData.Stages;
            for (int i = 0; i < stages.Count; i++)
            {
                StageProgressRecord record = stages[i];
                if (record == null || string.IsNullOrEmpty(record.StageId)) continue;
                _recordById[record.StageId] = record;
            }
        }
    }
}
