using Aura.Inspector;
using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 海などに落ちた物を、落ち始めた場所のエリアにある「戻す場所」へ戻す範囲
    /// 海の下に、横に広いトリガーの当たり判定（BoxCollider の Is Trigger を ON）と一緒に置く
    /// 入ってきた Rigidbody（プレイヤーや箱など）を、「戻す場所」のうち落ち始めた位置にいちばん近い所の少し上へ移し、速さを 0 にする
    /// 落ちた先（この範囲に入った位置）で選ぶと、先のエリアの近くへ落ちたときにギミックを飛ばせてしまうため、落ち始めた位置で選ぶ
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class FallRecoveryZone : MonoBehaviour
    {
        [InspectorLabel("戻す場所")]
        [Tooltip("落ちた物を戻す場所。落ち始めた位置にいちばん近いものへ戻す（各エリアに 1 つずつ置く）。空なら何もしない")]
        [SerializeField] private Transform[] _recoveryPoints = new Transform[0];  ///< 落ちた物を戻す場所

        [InspectorLabel("戻す高さ（m）")]
        [Tooltip("戻す場所から、この分だけ上に出す。床に埋まらないようにする")]
        [SerializeField, Min(0.0f)] private float _heightOffset = 1.0f;  ///< 戻す場所から上に出す高さ（m）

        [InspectorLabel("高さの重み")]
        [Tooltip("落ち始めた位置から戻す場所を選ぶとき、高さの違いを横の距離の何倍として数えるか。大きいほど、同じ高さのエリアの場所が選ばれやすい（0 なら横の位置だけで選ぶ）")]
        [SerializeField, Min(0.0f)] private float _heightWeight = 3.0f;  ///< 高さの違いを横の距離の何倍として数えるか

        // 複数の範囲が同じフレームに Start しても、シーン内の Rigidbody を探すのは一度だけにする
        private static int _trackerAttachedFrame = -1;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void Start()
        {
            AttachTrackers();
        }

        /// @brief シーン内の動く Rigidbody に、落ち始めた位置を記録する部品を付ける
        /// プレイヤーは PlayerStart の Start（この Start より先）で出るので、ここで見つけられる
        private static void AttachTrackers()
        {
            if (_trackerAttachedFrame == Time.frameCount)
            {
                return;
            }
            _trackerAttachedFrame = Time.frameCount;
            foreach (Rigidbody body in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            {
                if (!body.isKinematic && !body.TryGetComponent(out FallRecoveryGroundTracker _))
                {
                    body.gameObject.AddComponent<FallRecoveryGroundTracker>();
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            // 接地判定などのトリガーは体そのものではないので扱わない（本体の当たり判定で戻す）
            Rigidbody body = other.attachedRigidbody;
            if (other.isTrigger || body == null || body.isKinematic)
            {
                return;
            }
            body.TryGetComponent(out FallRecoveryGroundTracker tracker);
            // 同じ体の別の当たり判定から同時に届いた落下は、すでに戻したので無視する
            if (tracker != null && tracker.IsRecoveredThisStep)
            {
                return;
            }
            ReturnToRecoveryPoint(body, tracker);
        }

        /// @brief 落ち始めた位置から「戻す場所」を決めて戻す
        private void ReturnToRecoveryPoint(Rigidbody body, FallRecoveryGroundTracker tracker)
        {
            if (tracker != null)
            {
                tracker.BeginRecovery();
            }
            Transform point = FindRecoveryPoint(body, tracker);
            if (point == null)
            {
                return;
            }
            if (tracker != null)
            {
                tracker.EndRecovery(point);
            }
            MoveTo(body, point.position + Vector3.up * _heightOffset);
        }

        /// @brief 指定した位置へ移し、落ちる勢いを消す
        private static void MoveTo(Rigidbody body, Vector3 position)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = position;
            body.transform.position = position;
        }

        /// @brief 着地しないうちにまた落ちた場所を避けて選ぶ。全部避ける対象なら、避けずに選び直す（何もしないよりよい）
        private Transform FindRecoveryPoint(Rigidbody body, FallRecoveryGroundTracker tracker)
        {
            Transform point = GetNearestPoint(body, tracker, true);
            return point != null ? point : GetNearestPoint(body, tracker, false);
        }

        /// @brief 落ち始めた位置（記録がなければ今の位置）にいちばん近い「戻す場所」を探す
        private Transform GetNearestPoint(Rigidbody body, FallRecoveryGroundTracker tracker, bool skipFailed)
        {
            Vector3 origin = body.position;
            // 記録がない物は、落ちた先の高さが当てにならないので、横の位置（XZ）だけで選ぶ
            float heightWeight = 0.0f;
            if (tracker != null && tracker.HasFallStart)
            {
                origin = tracker.FallStartPosition;
                heightWeight = _heightWeight;
            }
            Transform best = null;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < _recoveryPoints.Length; ++i)
            {
                Transform point = _recoveryPoints[i];
                if (point == null || (skipFailed && tracker != null && tracker.IsFailedPoint(point)))
                {
                    continue;
                }
                Vector3 offset = point.position - origin;
                offset.y *= heightWeight;
                float distance = offset.sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = point;
                }
            }
            return best;
        }
    }
}
