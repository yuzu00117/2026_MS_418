using System.Collections.Generic;
using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 落ちた物を「落ち始めた場所」のエリアへ戻すため、足場から離れた瞬間の位置と落ちた距離を記録する
    /// FallRecoveryZone が、動く Rigidbody（プレイヤーや箱など）に自動で付ける。手で付ける必要はない
    /// 落ちた先（海に入った位置）ではなく落ち始めた位置で戻す場所を決めるので、先のエリアの近くへ落ちてもギミックを飛ばせない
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

        private readonly RaycastHit[] _hits = new RaycastHit[MaxHits];
        // 戻した後、まだ一度も着地しないうちにまた落ちた「戻す場所」。足場から外れていると考え、着地するまで選ばない
        private readonly HashSet<Transform> _failedPoints = new HashSet<Transform>();
        private Rigidbody _body;
        // 毎回探すとメモリの確保が増えるため、最初に自分の当たり判定をまとめて覚えておく
        private Collider[] _colliders;
        private Transform _lastRecoveryPoint;
        // 戻した物理演算の時刻。同じ時刻に別の当たり判定からも落下が届いたとき、二重に戻さないようにする
        private float _recoveredAt = float.NegativeInfinity;

        /// @brief 落ち始めた位置を一度でも記録したか
        public bool HasFallStart { get; private set; }

        /// @brief 落ち始めた位置（足場から離れて高さが変わり始めた瞬間の位置）。足場の上にいる間は今いる位置
        public Vector3 FallStartPosition { get; private set; }

        /// @brief 足場から離れていて、落下距離を測っている最中か
        public bool IsFalling { get; private set; }

        /// @brief 落ち始めた位置から下がった距離（m）。足場の上にいる間は 0
        public float FallDistance => IsFalling ? Mathf.Max(0.0f, FallStartPosition.y - _body.position.y) : 0.0f;

        /// @brief この物理演算の時刻に、すでに戻したか
        public bool IsRecoveredThisStep => Mathf.Approximately(_recoveredAt, Time.fixedTime);

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        private void FixedUpdate()
        {
            if (TryGetGround())
            {
                UpdateGrounded();
                return;
            }
            // 足場から離れた瞬間から落下として測る。落ち始めた位置は、最後に足場の上にいた位置のまま残す
            IsFalling = true;
        }

        /// @brief 足場の上にいる間は、今いる位置を「落ち始める位置」の候補として更新し続ける
        private void UpdateGrounded()
        {
            HasFallStart = true;
            FallStartPosition = _body.position;
            IsFalling = false;
            // 着地できたので、前に戻した場所は問題なかった
            _lastRecoveryPoint = null;
            _failedPoints.Clear();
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

        /// @brief 戻した場所を覚える。着地しないうちにまた落ちたら、次は別の場所を選ぶ
        /// 落ち始めた位置はそのまま残す（戻した場所が足場から外れていても、元のエリアの近くから選び直せるように）
        public void EndRecovery(Transform point)
        {
            _lastRecoveryPoint = point;
            _recoveredAt = Time.fixedTime;
        }

        /// @brief 体の中心から真下へ調べ、自分以外の足場が足元のすぐ下にあるか
        private bool TryGetGround()
        {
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
