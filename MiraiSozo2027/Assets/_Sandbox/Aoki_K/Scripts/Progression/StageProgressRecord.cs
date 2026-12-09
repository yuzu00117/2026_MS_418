using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aura.Progression
{
    /// <summary>
    /// 1ステージ分の進捗データ（JSON シリアライズ用）
    /// </summary>
    [Serializable]
    public class StageProgressRecord
    {
        [SerializeField] private string _stageId = string.Empty;
        [SerializeField] private bool _isCleared;
        [SerializeField] private List<int> _collectedSlots = new List<int>();

        public string StageId => _stageId;
        public bool IsCleared => _isCleared;
        public IReadOnlyList<int> CollectedSlots => _collectedSlots;

        public StageProgressRecord()
        {
        }

        public StageProgressRecord(string stageId)
        {
            _stageId = stageId ?? string.Empty;
        }

        public void MarkCleared()
        {
            _isCleared = true;
        }

        /// <summary>
        /// 取得済みスロットを既存データと和集合マージする（一度獲得したスロットが消えないようにする）
        /// </summary>
        public void MergeCollectedSlots(IReadOnlyCollection<int> slots)
        {
            if (slots == null) return;

            if (_collectedSlots == null)
            {
                _collectedSlots = new List<int>();
            }

            bool hasAdded = false;
            foreach (int slot in slots)
            {
                if (slot < 0) continue;
                if (!_collectedSlots.Contains(slot))
                {
                    _collectedSlots.Add(slot);
                    hasAdded = true;
                }
            }

            if (hasAdded)
            {
                _collectedSlots.Sort();
            }
        }
    }
}
