namespace Aura.EnemyAI
{
    /// <summary>
    /// 徘徊ステートで使用する行動規約の種類。
    /// </summary>
    public enum EnemyPatrolType
    {
        /// <summary>徘徊移動を行わずその場で待機する</summary>
        None,
        /// <summary>設定された複数の Transform（XZ位置）を順に巡回する</summary>
        Point2Point,
        /// <summary>指定範囲内の NavMesh 上をランダムに徘徊する</summary>
        RandomWalk,
    }
}
