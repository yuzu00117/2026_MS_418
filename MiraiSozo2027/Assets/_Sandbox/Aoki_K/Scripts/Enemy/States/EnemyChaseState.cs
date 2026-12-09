namespace Aura.EnemyAI
{
    /// <summary>
    /// 追跡ステート。EnemyMover を用いてプレイヤーへ接近し、
    /// 攻撃可能になれば攻撃へ、見失えば徘徊へ遷移する。
    /// </summary>
    public class EnemyChaseState : IEnemyState
    {
        private readonly EnemyAIController _controller;
        private float _lostSightTimer;

        public EnemyStateId Id => EnemyStateId.Chase;

        public EnemyChaseState(EnemyAIController controller)
        {
            _controller = controller;
        }

        public void Enter()
        {
            _lostSightTimer = 0f;

            if (_controller.Sensor != null && _controller.Sensor.HasValidTarget)
            {
                _controller.Mover.MoveTo(
                    _controller.Sensor.TargetTransform.position,
                    _controller.ChaseSpeed,
                    forceImmediate: true);
            }
        }

        public void Tick(float deltaTime)
        {
            EnemySensor sensor = _controller.Sensor;
            if (sensor == null || !sensor.IsWithinLoseRange())
            {
                _controller.ChangeState(EnemyStateId.Patrol);
                return;
            }

            if (sensor.HasLineOfSightToTarget())
            {
                _lostSightTimer = 0f;
            }
            else
            {
                _lostSightTimer += deltaTime;
                if (_lostSightTimer >= sensor.LoseTargetDelay)
                {
                    _controller.ChangeState(EnemyStateId.Patrol);
                    return;
                }
            }

            if (_controller.Attack != null && _controller.Attack.CanAttack(sensor.TargetTransform))
            {
                _controller.ChangeState(EnemyStateId.Attack);
                return;
            }

            _controller.Mover.MoveTo(sensor.TargetTransform.position, _controller.ChaseSpeed);
        }

        public void Exit()
        {
            _lostSightTimer = 0f;
        }
    }
}
