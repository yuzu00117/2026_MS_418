using UnityEngine;
using UnityEngine.AI;

namespace Aura.EnemyAI
{
    /// <summary>
    /// NavMeshAgent を介して敵の移動・停止・旋回を担当する共通コンポーネント。
    /// 徘徊（Point2Point / RandomWalk）と追跡のすべての移動処理をここに集約する。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyMover : MonoBehaviour
    {
        private const float MinMoveSpeed = 0.01f;
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private const float DefaultArrivalTolerance = 0.25f;
        private const float DefaultTurnSpeed = 360f;
        private const float DefaultDestinationUpdateInterval = 0.15f;
        private const float DefaultDestinationChangeThreshold = 0.2f;

        [Header("Navigation Settings")]
        [Tooltip("目的地に到達したとみなす追加の許容距離（m）")]
        [SerializeField, Min(0.01f)] private float _arrivalTolerance = DefaultArrivalTolerance;

        [Tooltip("FaceTarget 使用時の旋回速度（度/秒）")]
        [SerializeField, Min(1f)] private float _turnSpeed = DefaultTurnSpeed;

        [Tooltip("追跡など連続移動時の経路再計算の最小間隔（秒）")]
        [SerializeField, Min(0.01f)] private float _destinationUpdateInterval = DefaultDestinationUpdateInterval;

        [Tooltip("前回の目的地からこの距離以上変化したときのみ経路を更新する（m）")]
        [SerializeField, Min(0.01f)] private float _destinationChangeThreshold = DefaultDestinationChangeThreshold;

        private NavMeshAgent _agent;
        private bool _hasDestination;
        private bool _hasDestinationRequestFailed;
        private Vector3 _lastDestination;
        private float _lastDestinationUpdateTime = float.NegativeInfinity;

        public NavMeshAgent Agent => _agent;

        /// <summary>
        /// NavMeshAgent が有効かつ NavMesh 上に配置されているか
        /// </summary>
        public bool IsOnNavMesh => _agent != null && _agent.enabled && _agent.isOnNavMesh;

        /// <summary>
        /// 設定された目的地へ到達したか（pathPending 中や到達不能パスの誤判定を防ぐ）
        /// </summary>
        public bool HasReachedDestination
        {
            get
            {
                if (!_hasDestination || !IsOnNavMesh || _agent.pathPending)
                {
                    return false;
                }

                if (_hasDestinationRequestFailed || _agent.pathStatus != NavMeshPathStatus.PathComplete)
                {
                    return false;
                }

                float reachDistance = _agent.stoppingDistance + _arrivalTolerance;
                if (!_agent.hasPath)
                {
                    Vector3 toDestination = _lastDestination - transform.position;
                    toDestination.y = 0f;
                    return toDestination.sqrMagnitude <= reachDistance * reachDistance;
                }

                return _agent.remainingDistance <= reachDistance;
            }
        }

        /// <summary>
        /// 目的地への経路が無効、または部分経路で行き止まりまで到達しそれ以上進めないか
        /// </summary>
        public bool HasPathFailed
        {
            get
            {
                if (!_hasDestination || !IsOnNavMesh || _agent.pathPending)
                {
                    return false;
                }

                if (_hasDestinationRequestFailed || _agent.pathStatus == NavMeshPathStatus.PathInvalid)
                {
                    return true;
                }

                if (_agent.pathStatus == NavMeshPathStatus.PathPartial)
                {
                    float reachDistance = _agent.stoppingDistance + _arrivalTolerance;
                    return !_agent.hasPath || _agent.remainingDistance <= reachDistance;
                }

                return false;
            }
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
        }

        /// <summary>
        /// 指定したワールド座標へ移動する。
        /// 連続呼び出し時は一定間隔・一定移動量で経路再計算を間引く。
        /// </summary>
        public void MoveTo(Vector3 targetPosition, float speed, bool isImmediate = false)
        {
            if (!IsOnNavMesh)
            {
                return;
            }

            _agent.speed = Mathf.Max(MinMoveSpeed, speed);
            _agent.isStopped = false;

            float sqrThreshold = _destinationChangeThreshold * _destinationChangeThreshold;
            bool hasIntervalElapsed = (Time.time - _lastDestinationUpdateTime) >= _destinationUpdateInterval;
            bool hasTargetMoved = (targetPosition - _lastDestination).sqrMagnitude >= sqrThreshold;

            if (isImmediate || !_hasDestination || (hasIntervalElapsed && hasTargetMoved))
            {
                bool hasSetDestination = _agent.SetDestination(targetPosition);
                _lastDestination = targetPosition;
                _lastDestinationUpdateTime = Time.time;
                _hasDestination = true;
                _hasDestinationRequestFailed = !hasSetDestination;
            }
        }

        /// <summary>
        /// 移動を即座に停止し、現在の経路を破棄する。
        /// </summary>
        public void Stop()
        {
            _hasDestination = false;
            _hasDestinationRequestFailed = false;

            if (!IsOnNavMesh)
            {
                return;
            }

            _agent.isStopped = true;
            _agent.ResetPath();
        }

        /// <summary>
        /// 指定座標の方向へ水平（XZ平面）に滑らかに旋回する。
        /// </summary>
        public void FaceTarget(Vector3 targetPosition, float deltaTime)
        {
            Vector3 direction = targetPosition - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude <= MinDirectionSqrMagnitude)
            {
                return;
            }

            Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _turnSpeed * deltaTime);
        }

        /// <summary>
        /// 指定座標の付近にある NavMesh 上の有効な座標を取得する。
        /// </summary>
        public bool TrySampleNavMeshPosition(Vector3 sourcePosition, float maxDistance, out Vector3 sampledPosition)
        {
            int areaMask = _agent != null ? _agent.areaMask : NavMesh.AllAreas;
            if (NavMesh.SamplePosition(sourcePosition, out NavMeshHit hit, maxDistance, areaMask))
            {
                sampledPosition = hit.position;
                return true;
            }

            sampledPosition = sourcePosition;
            return false;
        }
    }
}
