using System;
using System.Collections.Generic;

namespace Aura.StageSelect
{
    /// <summary>
    /// 仮実装用の進捗プロバイダ。すべてのステージを解放済み・未クリア・未収集として扱う。
    /// </summary>
    public sealed class AllUnlockedStageProgress : IStageProgressProvider
    {
        public bool IsUnlocked(StageData stageData) => stageData != null;

        public bool IsCleared(StageData stageData) => false;

        public IReadOnlyCollection<int> GetCollectedSlots(StageData stageData) => Array.Empty<int>();
    }
}
