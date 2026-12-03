namespace Aura.StageSelect
{
    /// <summary>
    /// ステージの解放・クリア状態を照会する窓口。
    /// 将来セーブデータやクリア管理システムと連携する際は、このインターフェースを実装して差し替える。
    /// </summary>
    public interface IStageProgressProvider
    {
        /// <summary>指定ステージが選択・挑戦可能な状態か</summary>
        bool IsUnlocked(StageData stageData);

        /// <summary>指定ステージがクリア済みか</summary>
        bool IsCleared(StageData stageData);
    }
}
