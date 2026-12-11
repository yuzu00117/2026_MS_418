namespace Aura.EnemyAI
{
    /// <summary>
    /// 攻撃ステート。実際の攻撃処理は EnemyAttackBase 派生コンポーネントへ委譲し、
    /// 発射モーション完了後は指定時間その場で硬直（Idle待機）してから次行動へ移る。
    /// </summary>
    public class EnemyAttackState : IEnemyState
    {
        private readonly EnemyAIController _controller;
        private bool _isInStiffPhase;
        private float _stiffElapsed;

        public EnemyStateId Id => EnemyStateId.Attack;

        /// <summary>
        /// 発射後の硬直（その場待機）フェーズ中か（将来の硬直アニメーション連携用）
        /// </summary>
        public bool IsInStiffPhase => _isInStiffPhase;

        public EnemyAttackState(EnemyAIController controller)
        {
            _controller = controller;
        }

        public void Enter()
        {
            _isInStiffPhase = false;
            _stiffElapsed = 0f;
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

            // 発射硬直フェーズ：移動も旋回もせずその場で待機する
            if (_isInStiffPhase)
            {
                _stiffElapsed += deltaTime;
                if (_stiffElapsed >= _controller.Attack.PostAttackStiffDuration)
                {
                    _isInStiffPhase = false;
                    TransitionAfterAttack(sensor);
                }
                return;
            }

            // 攻撃フェーズ（チャージ〜発射余韻）：移動は停止したままターゲットへ旋回する
            _controller.Mover.FaceTarget(sensor.TargetTransform.position, deltaTime);
            _controller.Attack.TickAttack(sensor.TargetTransform, deltaTime);

            if (!_controller.Attack.IsAttacking)
            {
                if (_controller.Attack.PostAttackStiffDuration > 0f)
                {
                    _isInStiffPhase = true;
                    _stiffElapsed = 0f;
                    return;
                }

                TransitionAfterAttack(sensor);
            }
        }

        public void Exit()
        {
            _isInStiffPhase = false;
            _stiffElapsed = 0f;
            _controller.Attack?.CancelAttack();
        }

        private void TransitionAfterAttack(EnemySensor sensor)
        {
            // 硬直明け時点で即攻撃可能なら Chase を挟まず直接再攻撃し、1フレームの微移動を防ぐ
            if (_controller.Attack.CanAttack(sensor.TargetTransform))
            {
                _controller.ChangeState(EnemyStateId.Attack, isForceReenter: true);
                return;
            }

            if (sensor.IsWithinLoseRange())
            {
                _controller.ChangeState(EnemyStateId.Chase);
            }
            else
            {
                _controller.ChangeState(EnemyStateId.Patrol);
            }
        }
    }
}
