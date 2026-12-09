using System.Collections.Generic;

namespace Aura.StageSelect
{
    /// <summary>
    /// ステージの解放・クリア・収集状態を照会する窓口。
    /// セーブデータや進捗管理システムと連携する際は、このインターフェースを実装して差し替える。
    /// </summary>
    public interface IStageProgressProvider
    {
        /// <summary>指定ステージが選択・挑戦可能な状態か</summary>
        bool IsUnlocked(StageData stageData);

        /// <summary>指定ステージがクリア済みか</summary>
        bool IsCleared(StageData stageData);

        /// <summary>指定ステージで獲得・保存済みの収集スロット番号一覧を返す</summary>
        IReadOnlyCollection<int> GetCollectedSlots(StageData stageData);
    }
}
