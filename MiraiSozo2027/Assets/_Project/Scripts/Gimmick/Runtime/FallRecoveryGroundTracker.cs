using System.Collections.Generic;
using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 落ちた物を、落ちる前に立っていた足場の中央付近へ戻す
    /// FallRecoveryZone が、動く Rigidbody（プレイヤーや箱など）に自動で付ける。手で付ける必要はない
    /// 戻す先は「動かず、ゲーム開始時からある足場」だけ。透明床（エコーで現れる床）や動く床の上には戻さない
    /// 跳んだり落ちたりして乗った小さな足場（海の岩など）も戻す先にしない。そこへ戻すと、元の場所へ帰れず詰むことがあるため
    /// 落下判定の範囲が無い場所で落ちても、立っていた足場から大きく落ちたら戻す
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
        // 跳んだり落ちたりして乗った足場でも、縦横ともにこの大きさ以上なら戻す先にする（m）。海の岩や柱の上などの小さな足場を除くため
        private const float LargeGroundSize = 8.0f;
        // 落下判定の範囲が無い所へ落ちたときの保険。立っていた位置からこれ以上落ちたら戻す（m）。ステージ内の正規の落差より十分大きくする
        private const float LostFallDistance = 30.0f;
        // 落下判定の範囲を通らずに戻すときの、戻す位置から上に出す高さ（m）
        private const float DefaultHeightOffset = 1.0f;
        // 戻す位置を、足場の中央から立っていた位置へ向かって何段階で試すか
        private const int SearchSteps = 4;
        // 足場の面を上から探すとき、足場の上端からさらにこの高さから調べる（m）
        private const float ProbeHeight = 2.0f;
        // 戻す位置に物があるか調べるとき、体の大きさをこの割合に縮める（足場の面や細かな飾りに触れただけで「ふさがっている」としないため）
        private const float OverlapShrink = 0.9f;
        // 戻す位置に物があるか調べるとき、足場の面からこれだけ浮かせる（m）
        private const float OverlapClearance = 0.1f;

        // ゲーム開始時に当たり判定が無かった物（透明床など、ギミックで現れる足場）。戻す先にしない
        private static readonly HashSet<Collider> _hiddenColliders = new HashSet<Collider>();

        private readonly RaycastHit[] _hits = new RaycastHit[MaxHits];
        private readonly Collider[] _overlaps = new Collider[MaxHits];
        private Rigidbody _body;
        // 毎回探すとメモリの確保が増えるため、最初に自分の当たり判定をまとめて覚えておく
        private Collider[] _colliders;
        // 戻す先に使う足場と、その上に立っていた位置
        private Collider _ground;
        // 直前の物理演算で立っていた足場（空中なら null）。歩いて乗り移ったかを見分ける
        private Collider _previousGround;
        private Vector3 _groundPosition;
        // 立っていたとき、足場の面から体の位置（Rigidbody の位置）までの高さ
        private float _feetHeight;
        // 直前に調べた足場と、戻す先に使えるか（同じ足場の上にいる間、毎回親をたどらないため）
        private Collider _checkedGround;
        private bool _isCheckedGroundUsable;
        // 戻した後、まだ着地しないうちに続けて落ちた回数。増えるほど確実な場所へ戻す
        private int _failedCount;
        // 戻した物理演算の時刻。同じ時刻に別の当たり判定からも落下が届いたとき、二重に戻さないようにする
        private float _recoveredAt = float.NegativeInfinity;

        /// @brief この物理演算の時刻に、すでに戻したか
        public bool IsRecoveredThisStep => Mathf.Approximately(_recoveredAt, Time.fixedTime);

        /// @brief ゲーム開始時に当たり判定が無い物を集める。透明床は自分の OnEnable で当たり判定を消すので、Start で呼ぶ
        public static void CollectHiddenColliders()
        {
            _hiddenColliders.Clear();
            foreach (Collider collider in FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!collider.enabled || !collider.gameObject.activeInHierarchy)
                {
                    _hiddenColliders.Add(collider);
                }
            }
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        private void FixedUpdate()
        {
            if (TryGetGround(out RaycastHit hit))
            {
                UpdateGround(hit);
                _previousGround = hit.collider;
                return;
            }
            _previousGround = null;
            // 落下判定の範囲が無い所へ落ちても、落ち続けないようにする
            if (_ground != null && !IsRecoveredThisStep && _body.position.y < _groundPosition.y - LostFallDistance)
            {
                Recover(null, DefaultHeightOffset);
            }
        }

        private void UpdateGround(RaycastHit hit)
        {
            // 着地できたので、前に戻した場所は問題なかった
            _failedCount = 0;
            if (!IsUsableGround(hit.collider) || !CanRememberGround(hit.collider))
            {
                return;
            }
            _ground = hit.collider;
            _groundPosition = _body.position;
            _feetHeight = _body.position.y - hit.point.y;
        }

        /// @brief 戻す先として覚えてよいか。今の戻す先から歩いて乗り移った足場か、跳んで乗っても十分に広い足場だけ
        /// 跳んで乗った岩などを覚えると、そこへ戻されたときに元の場所へ跳び戻れず詰むため
        private bool CanRememberGround(Collider ground)
        {
            if (_ground == null || ground == _ground || _previousGround == _ground)
            {
                return true;
            }
            Vector3 size = ground.bounds.size;
            return size.x >= LargeGroundSize && size.z >= LargeGroundSize;
        }

        /// @brief 戻す先に使える足場か。動く足場は戻ったときにそこにあるとは限らず、透明床は見えない間は乗れないため使わない
        private bool IsUsableGround(Collider ground)
        {
            if (ground != _checkedGround)
            {
                _checkedGround = ground;
                _isCheckedGroundUsable = ground.attachedRigidbody == null && !_hiddenColliders.Contains(ground) &&
                    ground.GetComponentInParent<GimmickMotion>() == null;
            }
            return _isCheckedGroundUsable;
        }

        /// @brief 落ちる前に立っていた足場へ戻す。足場の記録が無いときは、予備の「戻す場所」のうち近いものへ戻す
        public void Recover(Transform[] fallbackPoints, float heightOffset)
        {
            if (TryFindRecoveryPosition(fallbackPoints, out Vector3 position))
            {
                MoveTo(position + Vector3.up * heightOffset);
            }
            _recoveredAt = Time.fixedTime;
            ++_failedCount;
        }

        /// @brief 初めは足場の中央付近、そこへ戻してもまた落ちたら立っていた位置、それでも落ちたら予備の「戻す場所」を使う
        private bool TryFindRecoveryPosition(Transform[] fallbackPoints, out Vector3 position)
        {
            if (_ground != null && _failedCount == 0 && TryFindOpenSpot(out position))
            {
                return true;
            }
            if (_ground != null && _failedCount <= 1)
            {
                position = _groundPosition;
                return true;
            }
            if (TryGetNearestPoint(fallbackPoints, out position))
            {
                return true;
            }
            position = _groundPosition;
            return _ground != null;
        }

        /// @brief 足場の中央から立っていた位置へ向かって、足場の上で物にふさがれていない所を探す
        private bool TryFindOpenSpot(out Vector3 position)
        {
            Vector3 center = _ground.bounds.center;
            for (int i = 0; i <= SearchSteps; ++i)
            {
                Vector3 target = Vector3.Lerp(center, _groundPosition, (float)i / SearchSteps);
                if (TryGetGroundPoint(target, out Vector3 point) && IsOpen(point))
                {
                    position = point + Vector3.up * _feetHeight;
                    return true;
                }
            }
            position = Vector3.zero;
            return false;
        }

        /// @brief 指定した横の位置で、足場の上の面を探す（足場の上に置かれた物ではなく、足場そのものだけを調べる）
        private bool TryGetGroundPoint(Vector3 target, out Vector3 point)
        {
            Bounds bounds = _ground.bounds;
            var ray = new Ray(new Vector3(target.x, bounds.max.y + ProbeHeight, target.z), Vector3.down);
            bool isHit = _ground.Raycast(ray, out RaycastHit hit, bounds.size.y + ProbeHeight * 2.0f);
            point = hit.point;
            return isHit && hit.normal.y >= MinGroundNormalY;
        }

        /// @brief その位置に体が収まるか（柱や台座などにめり込む所へは戻さない）
        private bool IsOpen(Vector3 point)
        {
            if (!TryGetBodyBounds(out Bounds bounds))
            {
                return true;
            }
            Vector3 center = point + Vector3.up * (bounds.extents.y + OverlapClearance);
            int count = Physics.OverlapBoxNonAlloc(center, bounds.extents * OverlapShrink, _overlaps, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; ++i)
            {
                if (_overlaps[i].attachedRigidbody != _body)
                {
                    return false;
                }
            }
            return true;
        }

        /// @brief 予備の「戻す場所」のうち、立っていた位置（記録が無ければ今の位置）に横の位置がいちばん近いもの
        private bool TryGetNearestPoint(Transform[] points, out Vector3 position)
        {
            position = Vector3.zero;
            if (points == null)
            {
                return false;
            }
            Vector3 origin = _ground != null ? _groundPosition : _body.position;
            float bestDistance = float.PositiveInfinity;
            foreach (Transform point in points)
            {
                if (point == null)
                {
                    continue;
                }
                Vector3 offset = point.position - origin;
                offset.y = 0.0f;
                if (offset.sqrMagnitude < bestDistance)
                {
                    bestDistance = offset.sqrMagnitude;
                    position = point.position;
                }
            }
            return !float.IsPositiveInfinity(bestDistance);
        }

        /// @brief 指定した位置へ移し、落ちる勢いを消す
        private void MoveTo(Vector3 position)
        {
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = position;
            _body.transform.position = position;
        }

        /// @brief 体の中心から真下へ調べ、自分以外の足場が足元のすぐ下にあるか
        private bool TryGetGround(out RaycastHit ground)
        {
            ground = default;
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
                    ground = hit;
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
