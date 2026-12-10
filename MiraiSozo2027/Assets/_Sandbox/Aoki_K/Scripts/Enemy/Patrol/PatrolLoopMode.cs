namespace Aura.EnemyAI
{
    /// <summary>
    /// Point2Point 巡回時の終端での折り返し方式。
    /// </summary>
    public enum PatrolLoopMode
    {
        /// <summary>終端の次は先頭（0番）へ戻る（0→1→2→0）</summary>
        Loop,
        /// <summary>終端で逆方向へ折り返す（0→1→2→1→0）</summary>
        PingPong,
    }
}
