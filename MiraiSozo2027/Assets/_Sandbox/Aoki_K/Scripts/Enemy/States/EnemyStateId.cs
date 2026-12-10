namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵AIのステート種別。
    /// 将来的に Stun などの拡張ステートを追加する際はここに識別子を追加し、
    /// 対応する IEnemyState 実装を EnemyAIController へ登録する。
    /// </summary>
    public enum EnemyStateId
    {
        Patrol,
        Chase,
        Attack,
        Stun,
    }
}
