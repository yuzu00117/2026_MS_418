namespace Aura.EnemyAI
{
    /// <summary>
    /// 攻撃ステート。実際の攻撃処理は EnemyAttackBase 派生コンポーネントへ委譲する。
    /// </summary>
    public class EnemyAttackState : IEnemyState
    {
        private readonly EnemyAIController _controller;

        public EnemyStateId Id => EnemyStateId.Attack;

        public EnemyAttackState(EnemyAIController controller)
        {
            _controller = controller;
        }

        public void Enter()
        {
            _controller.Mover.Stop();

            EnemySensor sensor = _controller.Sensor;
            if (_controller.Attack == null || sensor == null || !sensor.HasValidTarget)
            {
                _controller.ChangeState(EnemyStateId.Patrol);
                return;
            }

            _controller.Attack.BeginAttack(sensor.TargetTransform);
        }

        public void Tick(float deltaTime)
        {
            EnemySensor sensor = _controller.Sensor;
            if (_controller.Attack == null || sensor == null || !sensor.HasValidTarget)
            {
                _controller.ChangeState(EnemyStateId.Patrol);
                return;
            }

            _controller.Mover.FaceTarget(sensor.TargetTransform.position, deltaTime);
            _controller.Attack.TickAttack(sensor.TargetTransform, deltaTime);

            if (!_controller.Attack.IsAttacking)
            {
                if (sensor.IsWithinLoseRange() && sensor.HasLineOfSightToTarget())
                {
                    _controller.ChangeState(EnemyStateId.Chase);
                }
                else
                {
                    _controller.ChangeState(EnemyStateId.Patrol);
                }
            }
        }

        public void Exit()
        {
            _controller.Attack?.CancelAttack();
        }
    }
}
