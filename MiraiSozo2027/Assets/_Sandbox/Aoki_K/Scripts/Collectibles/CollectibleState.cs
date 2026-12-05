namespace Aura.Collectibles
{
    /// <summary>
    /// ステージ内収集アイテム（スターコイン等）の1スロットごとの取得状態
    /// </summary>
    public enum CollectibleState
    {
        /// <summary>未取得</summary>
        Uncollected,

        /// <summary>今回のステージ挑戦中に取得済み（クリア確定前）</summary>
        CollectedThisRun,

        /// <summary>過去のクリアで獲得・保存済み（再訪時の既取得状態）</summary>
        AlreadySaved
    }
}
