namespace Aura.EnemyAI
{
    /// <summary>
    /// 徘徊ステート。アタッチされた EnemyPatrolBase に移動を委譲し、プレイヤー検知で追跡へ遷移する。
    /// </summary>
    public class EnemyPatrolState : IEnemyState
    {
        private readonly EnemyAIController _controller;

        public EnemyStateId Id => EnemyStateId.Patrol;

        public EnemyPatrolState(EnemyAIController controller)
        {
            _controller = controller;
        }

        public void Enter()
        {
            if (_controller.Patrol != null)
            {
                _controller.Patrol.OnPatrolEnter(_controller.Mover);
            }
            else
            {
                _controller.Mover.Stop();
            }
        }

        public void Tick(float deltaTime)
        {
            if (_controller.Sensor != null && _controller.Sensor.CanDetectTarget())
            {
                _controller.ChangeState(EnemyStateId.Chase);
                return;
            }

            _controller.Patrol?.TickPatrol(_controller.Mover, deltaTime);
        }

        public void Exit()
        {
            _controller.Patrol?.OnPatrolExit(_controller.Mover);
        }
    }
}
