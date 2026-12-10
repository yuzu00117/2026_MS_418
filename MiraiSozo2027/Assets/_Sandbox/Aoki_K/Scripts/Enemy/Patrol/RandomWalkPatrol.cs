using UnityEngine;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 基準点から指定半径内の NavMesh 上をランダムに徘徊する行動規約。
    /// </summary>
    public class RandomWalkPatrol : EnemyPatrolBase
    {
        private const float RetryWaitOnSampleFailure = 0.5f;
        private const int GizmoCircleSegments = 32;
        private const float GizmoHeightOffset = 0.1f;
        private static readonly Color WanderRangeGizmoColor = new Color(0.3f, 0.9f, 0.5f, 0.85f);

        [Header("RandomWalk Settings")]
        [Tooltip("徘徊の中心点（未設定時は配置時の初期位置を基準にする）")]
        [SerializeField] private Transform _centerPoint;

        [Tooltip("基準点からの最大徘徊半径（m）")]
        [SerializeField, Min(0.5f)] private float _wanderRadius = 6f;

        [Tooltip("目的地到達後の最小待機時間（秒）")]
        [SerializeField, Min(0f)] private float _minWaitTime = 1f;

        [Tooltip("目的地到達後の最大待機時間（秒）")]
        [SerializeField, Min(0f)] private float _maxWaitTime = 3f;

        [Header("NavMesh Sampling")]
        [Tooltip("ランダム候補座標から NavMesh を探索する最大距離（m）")]
        [SerializeField, Min(0.5f)] private float _navMeshSampleDistance = 3f;

        [Tooltip("有効な NavMesh 座標が見つかるまでの最大リトライ回数")]
        [SerializeField, Range(1, 20)] private int _maxSampleAttempts = 8;

        private Vector3 _originPosition;
        private bool _hasOrigin;
        private bool _isWaiting;
        private float _waitTimer;

        public override EnemyPatrolType PatrolType => EnemyPatrolType.RandomWalk;

        private void Awake()
        {
            InitializeOrigin();
        }

        private void OnValidate()
        {
            if (_maxWaitTime < _minWaitTime)
            {
                _maxWaitTime = _minWaitTime;
            }
        }

        public override void OnPatrolEnter(EnemyMover mover)
        {
            if (!_hasOrigin)
            {
                InitializeOrigin();
            }

            _isWaiting = false;
            _waitTimer = 0f;
            MoveToNextRandomPoint(mover);
        }

        public override void TickPatrol(EnemyMover mover, float deltaTime)
        {
            if (_isWaiting)
            {
                _waitTimer -= deltaTime;
                if (_waitTimer <= 0f)
                {
                    _isWaiting = false;
                    MoveToNextRandomPoint(mover);
                }
                return;
            }

            if (mover.HasPathFailed)
            {
                // 到達不能な経路を引いた場合は短時間待機してから別候補を再抽選
                _isWaiting = true;
                _waitTimer = RetryWaitOnSampleFailure;
                mover.Stop();
                return;
            }

            if (!mover.HasReachedDestination)
            {
                return;
            }

            float waitDuration = Random.Range(_minWaitTime, _maxWaitTime);
            if (waitDuration > 0f)
            {
                _isWaiting = true;
                _waitTimer = waitDuration;
                mover.Stop();
            }
            else
            {
                MoveToNextRandomPoint(mover);
            }
        }

        private void InitializeOrigin()
        {
            _originPosition = _centerPoint != null ? _centerPoint.position : transform.position;
            _hasOrigin = true;
        }

        private Vector3 GetCurrentCenter()
        {
            if (_centerPoint != null)
            {
                return _centerPoint.position;
            }

            return _hasOrigin ? _originPosition : transform.position;
        }

        private void MoveToNextRandomPoint(EnemyMover mover)
        {
            Vector3 center = GetCurrentCenter();

            for (int attempt = 0; attempt < _maxSampleAttempts; attempt++)
            {
                Vector2 randomCircle = Random.insideUnitCircle * _wanderRadius;
                Vector3 candidate = new Vector3(
                    center.x + randomCircle.x,
                    center.y,
                    center.z + randomCircle.y);

                if (mover.TrySampleNavMeshPosition(candidate, _navMeshSampleDistance, out Vector3 sampled)
                    && IsWithinWanderRadius(center, sampled))
                {
                    mover.MoveTo(sampled, _patrolSpeed, isImmediate: true);
                    return;
                }
            }

            // NavMesh サンプリングに失敗した場合は短時間待機して再試行
            _isWaiting = true;
            _waitTimer = RetryWaitOnSampleFailure;
            mover.Stop();
        }

        private bool IsWithinWanderRadius(Vector3 center, Vector3 targetPosition)
        {
            float deltaX = targetPosition.x - center.x;
            float deltaZ = targetPosition.z - center.z;
            return (deltaX * deltaX + deltaZ * deltaZ) <= _wanderRadius * _wanderRadius;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 center = Application.isPlaying ? GetCurrentCenter() : (_centerPoint != null ? _centerPoint.position : transform.position);

            Gizmos.color = WanderRangeGizmoColor;
            float step = Mathf.PI * 2f / GizmoCircleSegments;
            Vector3 prev = center + new Vector3(_wanderRadius, GizmoHeightOffset, 0f);

            for (int i = 1; i <= GizmoCircleSegments; i++)
            {
                float rad = step * i;
                Vector3 next = center + new Vector3(Mathf.Cos(rad) * _wanderRadius, GizmoHeightOffset, Mathf.Sin(rad) * _wanderRadius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
