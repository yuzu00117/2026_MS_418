using System;
using UnityEngine;
using Aura.Entities;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵のAI制御とステート遷移を統括するコントローラー（脳）。
    /// 移動は EnemyMover、索敵は EnemySensor、徘徊は EnemyPatrolBase、攻撃は EnemyAttackBase へ委譲する。
    /// </summary>
    [RequireComponent(typeof(EnemyMover))]
    [RequireComponent(typeof(EnemySensor))]
    public class EnemyAIController : MonoBehaviour
    {
        [Header("Patrol Settings")]
        [Tooltip("徘徊ステートで使用する行動規約")]
        [SerializeField] private EnemyPatrolType _patrolType = EnemyPatrolType.None;

        [Header("Chase Settings")]
        [Tooltip("追跡時の移動速度（m/s）")]
        [SerializeField, Min(0.1f)] private float _chaseSpeed = 4.5f;

        [Header("Component References (未設定時は自動取得)")]
        [SerializeField] private Enemy _enemy;
        [SerializeField] private EnemyMover _mover;
        [SerializeField] private EnemySensor _sensor;
        [SerializeField] private EnemyPatrolBase _patrol;
        [SerializeField] private EnemyAttackBase _attack;

        private readonly EnemyStateMachine _stateMachine = new EnemyStateMachine();
        private EnemyAttackState _attackState;
        private bool _isStopped;

        public EnemyPatrolType PatrolType => _patrolType;
        public float ChaseSpeed => _chaseSpeed;
        public Enemy Enemy => _enemy;
        public EnemyMover Mover => _mover;
        public EnemySensor Sensor => _sensor;
        public EnemyPatrolBase Patrol => _patrol;
        public EnemyAttackBase Attack => _attack;

        /// <summary>
        /// 現在のステート
        /// </summary>
        public EnemyStateId CurrentStateId => _stateMachine.CurrentStateId;

        /// <summary>
        /// 攻撃後の発射硬直中かどうか（将来の硬直アニメーション連携用）
        /// </summary>
        public bool IsInPostAttackStiff =>
            CurrentStateId == EnemyStateId.Attack && _attackState != null && _attackState.IsInStiffPhase;

        /// <summary>
        /// ステートが遷移したときに発火するイベント（遷移前, 遷移後）
        /// </summary>
        public event Action<EnemyStateId, EnemyStateId> OnStateChanged;

        private void Awake()
        {
            ResolveReferences();
            SetupStateMachine();
        }

        private void OnEnable()
        {
            if (_enemy != null)
            {
                _enemy.OnDied += HandleEnemyDied;
            }
        }

        private void Start()
        {
            if (_enemy != null && _enemy.IsDead)
            {
                StopAI();
                return;
            }

            _isStopped = false;
            _stateMachine.Initialize(EnemyStateId.Patrol);
        }

        private void Update()
        {
            if (_isStopped)
            {
                return;
            }

            if (_enemy != null && _enemy.IsDead)
            {
                StopAI();
                return;
            }

            _stateMachine.Tick(Time.deltaTime);
        }

        private void OnDisable()
        {
            if (_enemy != null)
            {
                _enemy.OnDied -= HandleEnemyDied;
            }
        }

        /// <summary>
        /// 指定ステートへ遷移する。
        /// </summary>
        public void ChangeState(EnemyStateId nextState, bool isForceReenter = false)
        {
            if (_isStopped)
            {
                return;
            }

            _stateMachine.ChangeState(nextState, isForceReenter);
        }

        /// <summary>
        /// 将来のスタン等の拡張ステートを外部から登録する。
        /// </summary>
        public void RegisterState(IEnemyState state)
        {
            if (state is EnemyAttackState attackState)
            {
                _attackState = attackState;
            }

            _stateMachine.RegisterState(state);
        }

        /// <summary>
        /// AIの駆動・移動・攻撃を即座に停止する。
        /// </summary>
        public void StopAI()
        {
            if (_isStopped)
            {
                return;
            }

            _isStopped = true;
            _stateMachine.Stop();
            _attack?.CancelAttack();
            _mover?.Stop();
        }

        private void ResolveReferences()
        {
            if (_enemy == null) _enemy = GetComponent<Enemy>();
            if (_mover == null) _mover = GetComponent<EnemyMover>();
            if (_sensor == null) _sensor = GetComponent<EnemySensor>();
            if (_patrol == null) _patrol = GetComponent<EnemyPatrolBase>();
            if (_attack == null) _attack = GetComponent<EnemyAttackBase>();
        }

        private void SetupStateMachine()
        {
            _attackState = new EnemyAttackState(this);
            _stateMachine.RegisterState(new EnemyPatrolState(this));
            _stateMachine.RegisterState(new EnemyChaseState(this));
            _stateMachine.RegisterState(_attackState);
            _stateMachine.OnStateChanged += HandleStateChanged;
        }

        private void HandleStateChanged(EnemyStateId previous, EnemyStateId current)
        {
            OnStateChanged?.Invoke(previous, current);
        }

        private void HandleEnemyDied()
        {
            StopAI();
            enabled = false;
        }
    }
}
