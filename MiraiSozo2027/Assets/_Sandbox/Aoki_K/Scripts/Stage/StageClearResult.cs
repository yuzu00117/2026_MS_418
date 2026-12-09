using System.Collections.Generic;
using Aura.Collectibles;
using Aura.StageSelect;
using SceneFlow;

namespace Aura.Stage
{
    /// <summary>
    /// StageManager から StageResultUI へ渡すクリア結果の読み取り専用スナップショット
    /// </summary>
    public sealed class StageClearResult
    {
        public string StageId { get; }
        public string StageDisplayName { get; }
        public StageData StageData { get; }
        public IReadOnlyList<CollectibleState> SlotStates { get; }
        public int NewlyCollectedCount { get; }
        public int TotalCollectedCount { get; }
        public int TotalSlotCount { get; }
        public SceneReference StageSelectScene { get; }
        public SceneReference NextStageScene { get; }
        public SceneReference RetryScene { get; }

        public StageClearResult(
            string stageId,
            string stageDisplayName,
            StageData stageData,
            CollectibleState[] slotStates,
            SceneReference stageSelectScene,
            SceneReference nextStageScene,
            SceneReference retryScene)
        {
            StageId = stageId;
            StageDisplayName = stageDisplayName;
            StageData = stageData;
            SlotStates = slotStates;
            TotalSlotCount = slotStates != null ? slotStates.Length : 0;

            int newlyCount = 0;
            int totalCount = 0;
            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (slotStates[i] == CollectibleState.CollectedThisRun)
                {
                    newlyCount++;
                    totalCount++;
                }
                else if (slotStates[i] == CollectibleState.AlreadySaved)
                {
                    totalCount++;
                }
            }

            NewlyCollectedCount = newlyCount;
            TotalCollectedCount = totalCount;
            StageSelectScene = stageSelectScene;
            NextStageScene = nextStageScene;
            RetryScene = retryScene;
        }
    }
}
