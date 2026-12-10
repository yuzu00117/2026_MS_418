using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Aura.EnemyAI
{
    /// <summary>
    /// 設定された複数の Transform の位置（NavMesh上のXZ位置）を順に巡回する行動規約。
    /// 編集時は Enemy の子オブジェクトとして巡回ポイントを管理し、実行開始時にワールド座標をキャッシュすることで
    /// 敵の移動に伴って子ポイントが一緒に動いてしまう問題を防ぐ。
    /// </summary>
    public class Point2PointPatrol : EnemyPatrolBase
    {
        public const string PatrolPointsContainerName = "PatrolPoints";
        private const float DefaultWaitDuration = 0.5f;
        private const float RetryWaitOnPathFailure = 0.5f;
        private const float GizmoHeightOffset = 0.15f;
        private const float GizmoPointSphereRadius = 0.25f;
        private static readonly Color GizmoPointColor = new Color(0.2f, 0.85f, 1f, 0.9f);
        private static readonly Color GizmoLineColor = new Color(0.2f, 0.85f, 1f, 0.8f);
        private static readonly Color GizmoLoopBackLineColor = new Color(0.2f, 0.85f, 1f, 0.45f);

        [Header("Point2Point Settings")]
        [Tooltip("巡回する経由点（Transform）のリスト。複数点まで動的に追加可能")]
        [SerializeField] private List<Transform> _points = new List<Transform>();

        [Tooltip("最終ポイント到達後の巡回方法")]
        [SerializeField] private PatrolLoopMode _loopMode = PatrolLoopMode.Loop;

        [Tooltip("各ポイント到達後に次の移動を開始するまでの待機時間（秒）")]
        [SerializeField, Min(0f)] private float _waitDuration = DefaultWaitDuration;

        private readonly List<Vector3> _cachedWorldPoints = new List<Vector3>();
        private int _currentIndex;
        private int _direction = 1;
        private bool _isWaiting;
        private float _waitTimer;

        public override EnemyPatrolType PatrolType => EnemyPatrolType.Point2Point;
        public IReadOnlyList<Transform> Points => _points;

        private void Awake()
        {
            CacheWorldPoints();
        }

        public override void OnPatrolEnter(EnemyMover mover)
        {
            if (_cachedWorldPoints.Count == 0)
            {
                CacheWorldPoints();
            }

            _isWaiting = false;
            _waitTimer = 0f;

            if (_cachedWorldPoints.Count == 0)
            {
                mover.Stop();
                return;
            }

            _currentIndex = Mathf.Clamp(_currentIndex, 0, _cachedWorldPoints.Count - 1);
            mover.MoveTo(_cachedWorldPoints[_currentIndex], _patrolSpeed, isImmediate: true);
        }

        public override void TickPatrol(EnemyMover mover, float deltaTime)
        {
            if (_cachedWorldPoints.Count == 0)
            {
                return;
            }

            if (_isWaiting)
            {
                _waitTimer -= deltaTime;
                if (_waitTimer <= 0f)
                {
                    _isWaiting = false;
                    AdvanceIndex();
                    mover.MoveTo(_cachedWorldPoints[_currentIndex], _patrolSpeed, isImmediate: true);
                }
                return;
            }

            if (mover.HasPathFailed)
            {
                if (_cachedWorldPoints.Count <= 1)
                {
                    mover.Stop();
                    return;
                }

                // 到達不能な経由点の場合は短時間待機して次の経由点へスキップする
                _isWaiting = true;
                _waitTimer = RetryWaitOnPathFailure;
                mover.Stop();
                return;
            }

            if (!mover.HasReachedDestination)
            {
                return;
            }

            // 1点のみの場合はその地点に留まる
            if (_cachedWorldPoints.Count <= 1)
            {
                mover.Stop();
                return;
            }

            if (_waitDuration > 0f)
            {
                _isWaiting = true;
                _waitTimer = _waitDuration;
                mover.Stop();
            }
            else
            {
                AdvanceIndex();
                mover.MoveTo(_cachedWorldPoints[_currentIndex], _patrolSpeed, isImmediate: true);
            }
        }

        private void CacheWorldPoints()
        {
            _cachedWorldPoints.Clear();

            for (int i = 0; i < _points.Count; i++)
            {
                if (_points[i] != null)
                {
                    _cachedWorldPoints.Add(_points[i].position);
                }
            }

            // 有効なポイントが1つもない場合は現在位置をフォールバックとして使用
            if (_cachedWorldPoints.Count == 0)
            {
                _cachedWorldPoints.Add(transform.position);
            }
        }

        private void AdvanceIndex()
        {
            int count = _cachedWorldPoints.Count;
            if (count <= 1)
            {
                _currentIndex = 0;
                return;
            }

            if (_loopMode == PatrolLoopMode.Loop)
            {
                _currentIndex = (_currentIndex + 1) % count;
            }
            else
            {
                int next = _currentIndex + _direction;
                if (next >= count || next < 0)
                {
                    _direction = -_direction;
                    next = _currentIndex + _direction;
                }
                _currentIndex = Mathf.Clamp(next, 0, count - 1);
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Transform active = Selection.activeTransform;
            if (active == null || (active != transform && !active.IsChildOf(transform)))
            {
                return;
            }

            DrawPatrolRouteGizmos();
        }

        private void DrawPatrolRouteGizmos()
        {
            bool isUsingRuntimeCache = Application.isPlaying && _cachedWorldPoints.Count > 0;
            int count = isUsingRuntimeCache ? _cachedWorldPoints.Count : _points.Count;
            if (count == 0)
            {
                return;
            }

            Vector3? firstPos = null;
            Vector3? prevPos = null;

            for (int i = 0; i < count; i++)
            {
                Vector3 pos;
                if (isUsingRuntimeCache)
                {
                    pos = _cachedWorldPoints[i];
                }
                else
                {
                    if (_points[i] == null) continue;
                    pos = _points[i].position;
                }

                Gizmos.color = (isUsingRuntimeCache && i == _currentIndex)
                    ? Color.green
                    : GizmoPointColor;
                Gizmos.DrawSphere(pos + Vector3.up * GizmoHeightOffset, GizmoPointSphereRadius);

                if (prevPos.HasValue)
                {
                    Gizmos.color = GizmoLineColor;
                    Gizmos.DrawLine(prevPos.Value + Vector3.up * GizmoHeightOffset, pos + Vector3.up * GizmoHeightOffset);
                }
                else
                {
                    firstPos = pos;
                }

                prevPos = pos;
            }

            if (_loopMode == PatrolLoopMode.Loop && firstPos.HasValue && prevPos.HasValue && count >= 2)
            {
                Gizmos.color = GizmoLoopBackLineColor;
                Gizmos.DrawLine(prevPos.Value + Vector3.up * GizmoHeightOffset, firstPos.Value + Vector3.up * GizmoHeightOffset);
            }
        }
#endif
    }
}
