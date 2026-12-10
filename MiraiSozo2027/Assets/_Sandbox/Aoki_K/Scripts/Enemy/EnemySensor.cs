using UnityEngine;
using UnityEngine.Serialization;
using Aura.Core;
using Aura.Entities;

namespace Aura.EnemyAI
{
    /// <summary>
    /// プレイヤーの索敵・見失い・視線遮蔽チェックを担当するコンポーネント。
    /// </summary>
    public class EnemySensor : MonoBehaviour
    {
        private const int RaycastBufferSize = 16;
        private const float FallbackSearchInterval = 0.5f;
        private const float FullViewAngle = 360f;
        private const float HalfFactor = 0.5f;
        private const float MinLineOfSightDistance = 0.001f;
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private const int GizmoCircleSegments = 32;
        private static readonly Color DetectRangeGizmoColor = new Color(1f, 0.85f, 0f, 0.85f);
        private static readonly Color LoseRangeGizmoColor = new Color(1f, 0.45f, 0f, 0.45f);
        private static readonly Color ViewAngleGizmoColor = new Color(1f, 0.25f, 0.25f, 0.85f);

        [Header("Detection Settings")]
        [Tooltip("プレイヤーを検知して追跡を開始する距離（m）")]
        [SerializeField, Min(0.1f)] private float _detectRange = 10f;

        [Tooltip("追跡中のプレイヤーを見失う距離（m）。検知距離以上を推奨")]
        [SerializeField, Min(0.1f)] private float _loseRange = 14f;

        [Tooltip("索敵可能な視界角（度）。360 で全周囲検知")]
        [SerializeField, Range(0f, 360f)] private float _viewAngle = FullViewAngle;

        [Tooltip("追跡中に視線が遮られてから完全に見失うまでの猶予時間（秒）")]
        [SerializeField, Min(0f)] private float _loseTargetDelay = 2f;

        [Header("Line of Sight")]
        [Tooltip("壁などの障害物による視線遮蔽チェックを行うか")]
        [SerializeField] private bool _isLineOfSightRequired = true;

        [Tooltip("視線を遮る障害物レイヤー")]
        [SerializeField] private LayerMask _obstacleMask = ~0;

        [Tooltip("敵側の目線の高さオフセット（m）")]
        [SerializeField, Min(0f)] private float _eyeHeight = 1.2f;

        [Tooltip("プレイヤー側の視認ターゲット高さオフセット（m）")]
        [SerializeField, Min(0f)] private float _targetHeightOffset = 1.0f;

        private readonly RaycastHit[] _raycastBuffer = new RaycastHit[RaycastBufferSize];
        private Player _targetPlayer;
        private float _nextFallbackSearchTime;

        public Transform TargetTransform => _targetPlayer != null ? _targetPlayer.transform : null;
        public bool HasValidTarget => _targetPlayer != null && !_targetPlayer.IsDead;
        public float DetectRange => _detectRange;
        public float LoseRange => _loseRange;
        public float LoseTargetDelay => _loseTargetDelay;

        private void OnEnable()
        {
            GameManager.OnPlayerSpawned += HandlePlayerSpawned;
            RefreshTargetReference();
        }

        private void OnDisable()
        {
            GameManager.OnPlayerSpawned -= HandlePlayerSpawned;
        }

        private void OnValidate()
        {
            if (_loseRange < _detectRange)
            {
                _loseRange = _detectRange;
            }
        }

        private void HandlePlayerSpawned(Player player)
        {
            _targetPlayer = player;
        }

        /// <summary>
        /// GameManager（またはテストシーン上の Player）からターゲット参照を更新する。
        /// </summary>
        public void RefreshTargetReference()
        {
            if (GameManager.Instance != null && GameManager.Instance.CurrentPlayer != null)
            {
                _targetPlayer = GameManager.Instance.CurrentPlayer;
                return;
            }

            if (_targetPlayer == null && Time.time >= _nextFallbackSearchTime)
            {
                _nextFallbackSearchTime = Time.time + FallbackSearchInterval;
                _targetPlayer = FindFirstObjectByType<Player>();
            }
        }

        /// <summary>
        /// 徘徊状態からプレイヤーを新規検知できるか判定する。
        /// </summary>
        public bool CanDetectTarget()
        {
            RefreshTargetReference();

            if (!HasValidTarget)
            {
                return false;
            }

            if (!IsTargetWithinRange(_detectRange))
            {
                return false;
            }

            if (!IsTargetWithinViewAngle())
            {
                return false;
            }

            return HasLineOfSightToTarget();
        }

        /// <summary>
        /// ターゲットが見失い距離（_loseRange）内に留まっているか判定する。
        /// </summary>
        public bool IsWithinLoseRange()
        {
            RefreshTargetReference();
            return HasValidTarget && IsTargetWithinRange(_loseRange);
        }

        /// <summary>
        /// ターゲットが指定距離以内にあるか判定する。
        /// </summary>
        public bool IsTargetWithinRange(float range)
        {
            if (!HasValidTarget)
            {
                return false;
            }

            Vector3 diff = TargetTransform.position - transform.position;
            return diff.sqrMagnitude <= range * range;
        }

        /// <summary>
        /// ターゲットとの間に視線を遮る障害物がないか判定する。
        /// </summary>
        public bool HasLineOfSightToTarget()
        {
            if (!HasValidTarget)
            {
                return false;
            }

            if (!_isLineOfSightRequired)
            {
                return true;
            }

            Vector3 origin = transform.position + Vector3.up * _eyeHeight;
            Vector3 targetPoint = TargetTransform.position + Vector3.up * _targetHeightOffset;
            Vector3 toTarget = targetPoint - origin;
            float distance = toTarget.magnitude;

            if (distance <= MinLineOfSightDistance)
            {
                return true;
            }

            int hitCount = Physics.RaycastNonAlloc(
                origin,
                toTarget / distance,
                _raycastBuffer,
                distance,
                _obstacleMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = _raycastBuffer[i].collider;
                if (hitCollider == null)
                {
                    continue;
                }

                // 自身またはターゲット自身のコライダーは遮蔽物とみなさない
                Transform hitTransform = hitCollider.transform;
                if (hitTransform.IsChildOf(transform) || hitTransform.IsChildOf(TargetTransform))
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        private bool IsTargetWithinViewAngle()
        {
            if (_viewAngle >= FullViewAngle)
            {
                return true;
            }

            Vector3 toTarget = TargetTransform.position - transform.position;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude <= MinDirectionSqrMagnitude)
            {
                return true;
            }

            float halfAngle = _viewAngle * HalfFactor;
            float angle = Vector3.Angle(transform.forward, toTarget.normalized);
            return angle <= halfAngle;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 center = transform.position;

            // 検知範囲
            Gizmos.color = DetectRangeGizmoColor;
            DrawWireCircleXZ(center, _detectRange, GizmoCircleSegments);

            // 見失い範囲
            Gizmos.color = LoseRangeGizmoColor;
            DrawWireCircleXZ(center, _loseRange, GizmoCircleSegments);

            // 視界角（360度未満の場合のみ）
            if (_viewAngle < FullViewAngle)
            {
                Gizmos.color = ViewAngleGizmoColor;
                float halfAngle = _viewAngle * HalfFactor;
                Vector3 leftDir = Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward;
                Vector3 rightDir = Quaternion.Euler(0f, halfAngle, 0f) * transform.forward;
                Vector3 eye = center + Vector3.up * _eyeHeight;
                Gizmos.DrawLine(eye, eye + leftDir * _detectRange);
                Gizmos.DrawLine(eye, eye + rightDir * _detectRange);
            }
        }

        private static void DrawWireCircleXZ(Vector3 center, float radius, int segments)
        {
            float step = Mathf.PI * 2f / segments;
            Vector3 prev = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float rad = step * i;
                Vector3 next = center + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
