using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aura.Progression
{
    /// <summary>
    /// セーブファイル全体のルートデータモデル（JSON シリアライズ用）
    /// </summary>
    [Serializable]
    public class GameSaveData
    {
        public const int CurrentVersion = 1;

        [SerializeField] private int _version = CurrentVersion;
        [SerializeField] private string _lastSavedUtc = string.Empty;
        [SerializeField] private List<StageProgressRecord> _stages = new List<StageProgressRecord>();

        public int Version => _version;
        public string LastSavedUtc => _lastSavedUtc;
        public List<StageProgressRecord> Stages
        {
            get
            {
                if (_stages == null)
                {
                    _stages = new List<StageProgressRecord>();
                }
                return _stages;
            }
        }

        public void TouchSaveTimestamp()
        {
            _version = CurrentVersion;
            _lastSavedUtc = DateTime.UtcNow.ToString("o");
        }
    }
}
