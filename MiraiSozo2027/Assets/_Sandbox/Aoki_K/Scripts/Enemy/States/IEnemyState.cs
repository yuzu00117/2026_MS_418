namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵AIの各ステートが実装する共通インターフェース。
    /// </summary>
    public interface IEnemyState
    {
        EnemyStateId Id { get; }
        void Enter();
        void Tick(float deltaTime);
        void Exit();
    }
}
