using System.Collections.Generic;
using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 落ちた物を、落ちる少し前に立っていた場所へ戻すため、足場の上にいた位置を覚える
    /// FallRecoveryZone が、動く Rigidbody（プレイヤーや箱など）に自動で付ける。手で付ける必要はない
    /// 戻す先は自分で歩いて来た場所なので、落ちることでギミックを解かずに先へ進むことはできない
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class FallRecoveryGroundTracker : MonoBehaviour
    {
        // 体の下端から、この距離までに足場があれば「立っている」とみなす（m）
        private const float GroundCheckDistance = 0.3f;
        // 法線の上向き成分がこれより小さい面（壁や急な斜面）は足場とみなさない
        private const float MinGroundNormalY = 0.6f;
        // 自分の当たり判定と足場の両方に当たっても足場を見つけられるよう、一度に受け取る数
        private const int MaxHits = 8;
        // 足場の端から落ちたとき、端ぎりぎりへ戻さないよう、最後に立っていた時刻よりこの秒数だけ前の位置へ戻す
        private const float SafeDelaySeconds = 0.3f;
        // 覚えておく長さ（秒）。SafeDelaySeconds より長くする
        private const float HistorySeconds = 1.0f;

        private readonly RaycastHit[] _hits = new RaycastHit[MaxHits];
        // 動かない足場の上にいた位置と時刻（古い順）
        private readonly Queue<(float Time, Vector3 Position)> _safeHistory = new Queue<(float, Vector3)>();
        // 戻した後、まだ一度も着地しないうちにまた落ちた「戻す場所」。足場から外れていると考え、着地するまで選ばない
        private readonly HashSet<Transform> _failedPoints = new HashSet<Transform>();
        private Rigidbody _body;
        // 毎回探すとメモリの確保が増えるため、最初に自分の当たり判定をまとめて覚えておく
        private Collider[] _colliders;
        private Transform _lastRecoveryPoint;
        // 落ちる前の場所へ戻したが、まだ着地していない（そこへ戻しても落ちるなら、次は「戻す場所」を使う）
        private bool _isReturningToSafePosition;
        // 戻した物理演算の時刻。同じ時刻に別の当たり判定からも落下が届いたとき、二重に戻さないようにする
        private float _recoveredAt = float.NegativeInfinity;

        /// @brief 足場の上にいた位置を一度でも記録したか
        public bool HasGroundPosition { get; private set; }

        /// @brief 最後に足場の上にいたときの位置（動く足場も含む。「戻す場所」を選ぶ目安に使う）
        public Vector3 LastGroundPosition { get; private set; }

        /// @brief この物理演算の時刻に、すでに戻したか
        public bool IsRecoveredThisStep => Mathf.Approximately(_recoveredAt, Time.fixedTime);

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        private void FixedUpdate()
        {
            if (!TryGetGround(out Collider ground))
            {
                return;
            }
            HasGroundPosition = true;
            LastGroundPosition = _body.position;
            // 着地できたので、前に戻した場所は問題なかった
            _isReturningToSafePosition = false;
            _lastRecoveryPoint = null;
            _failedPoints.Clear();
            if (IsStaticGround(ground))
            {
                RecordSafePosition();
            }
        }

        /// @brief 動く足場（ギミックで動く床や、Rigidbody のある箱など）は、戻ったときにそこにあるとは限らないので記録しない
        private static bool IsStaticGround(Collider ground)
        {
            return ground.attachedRigidbody == null && ground.GetComponentInParent<GimmickMotion>() == null;
        }

        private void RecordSafePosition()
        {
            float now = Time.fixedTime;
            _safeHistory.Enqueue((now, _body.position));
            while (_safeHistory.Count > 0 && _safeHistory.Peek().Time < now - HistorySeconds)
            {
                _safeHistory.Dequeue();
            }
        }

        /// @brief 落ちる少し前に、動かない足場の上にいた位置。そこへ戻してもまた落ちたときは使わない
        public bool TryGetSafePosition(out Vector3 position)
        {
            position = Vector3.zero;
            if (_isReturningToSafePosition || _safeHistory.Count == 0)
            {
                return false;
            }
            float limit = LastSafeTime() - SafeDelaySeconds;
            bool found = false;
            foreach ((float time, Vector3 entry) in _safeHistory)
            {
                // 古い順に並んでいるので、条件を満たす最後のものが「少し前」の位置になる
                if (!found || time <= limit)
                {
                    position = entry;
                    found = true;
                }
            }
            return found;
        }

        private float LastSafeTime()
        {
            float last = float.NegativeInfinity;
            foreach ((float time, Vector3 _) in _safeHistory)
            {
                last = time;
            }
            return last;
        }

        /// @brief 落ちる前の場所へ戻した直後に呼ぶ
        public void NotifyReturnedToSafePosition()
        {
            _isReturningToSafePosition = true;
            _recoveredAt = Time.fixedTime;
            // 戻した後の位置から記録し直す（すぐにまた落ちても、さっきの古い位置へは戻さない）
            _safeHistory.Clear();
        }

        /// @brief 「戻す場所」へ戻す直前に呼ぶ。前に戻してから一度も着地していなければ、その場所を「使えない」とする
        public void BeginRecovery()
        {
            if (_lastRecoveryPoint != null)
            {
                _failedPoints.Add(_lastRecoveryPoint);
            }
        }

        /// @brief 着地しないうちにまた落ちた場所か（選ばないようにする）
        public bool IsFailedPoint(Transform point) => _failedPoints.Contains(point);

        /// @brief 「戻す場所」へ戻した場所を覚える。着地しないうちにまた落ちたら、次は別の場所を選ぶ
        public void EndRecovery(Transform point)
        {
            _lastRecoveryPoint = point;
            _recoveredAt = Time.fixedTime;
            _safeHistory.Clear();
        }

        /// @brief 体の中心から真下へ調べ、自分以外の足場が足元のすぐ下にあれば返す
        private bool TryGetGround(out Collider ground)
        {
            ground = null;
            if (!TryGetBodyBounds(out Bounds bounds))
            {
                return false;
            }
            float distance = bounds.extents.y + GroundCheckDistance;
            int count = Physics.RaycastNonAlloc(bounds.center, Vector3.down, _hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; ++i)
            {
                RaycastHit hit = _hits[i];
                if (hit.collider.attachedRigidbody != _body && hit.normal.y >= MinGroundNormalY)
                {
                    ground = hit.collider;
                    return true;
                }
            }
            return false;
        }

        /// @brief 自分の当たり判定（トリガーを除く）をまとめた範囲
        private bool TryGetBodyBounds(out Bounds bounds)
        {
            bounds = default;
            bool found = false;
            foreach (Collider collider in _colliders)
            {
                if (collider == null || collider.isTrigger || !collider.enabled || collider.attachedRigidbody != _body)
                {
                    continue;
                }
                if (found)
                {
                    bounds.Encapsulate(collider.bounds);
                }
                else
                {
                    bounds = collider.bounds;
                    found = true;
                }
            }
            return found;
        }
    }
}
