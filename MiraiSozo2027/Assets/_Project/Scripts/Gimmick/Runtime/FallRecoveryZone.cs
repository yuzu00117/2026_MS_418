using Aura.Inspector;
using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 海などに落ちた物を、落ちる前に立っていた足場の中央付近へ戻す範囲
    /// 海の下に、横に広いトリガーの当たり判定（BoxCollider の Is Trigger を ON）と一緒に置く
    /// 入ってきた Rigidbody（プレイヤーや箱など）を、落ちる前に立っていた足場の中央付近の少し上へ移し、速さを 0 にする
    /// 戻す位置はコードで決めるので、ステージ側に戻す場所を置かなくてよい（詳しくは FallRecoveryGroundTracker）
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class FallRecoveryZone : MonoBehaviour
    {
        [InspectorLabel("戻す場所")]
        [Tooltip("予備の戻す場所。落ちる前に立っていた足場が分からないときだけ、いちばん近いものへ戻す。空でもよい")]
        [SerializeField] private Transform[] _recoveryPoints = new Transform[0];  ///< 予備の戻す場所

        [InspectorLabel("戻す高さ（m）")]
        [Tooltip("戻す位置から、この分だけ上に出す。床に埋まらないようにする")]
        [SerializeField, Min(0.0f)] private float _heightOffset = 1.0f;  ///< 戻す位置から上に出す高さ（m）

        // 複数の範囲が同じフレームに Start しても、シーン内を探すのは一度だけにする
        private static int _preparedFrame = -1;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void Start()
        {
            PrepareTrackers();
        }

        /// @brief 透明床などを集め、シーン内の動く Rigidbody に、立っていた足場を覚える部品を付ける
        /// プレイヤーは PlayerStart の Start（この Start より先）で出るので、ここで見つけられる
        private static void PrepareTrackers()
        {
            if (_preparedFrame == Time.frameCount)
            {
                return;
            }
            _preparedFrame = Time.frameCount;
            FallRecoveryGroundTracker.CollectHiddenColliders();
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
            // 後から出てきた物には付いていないので、ここで付ける（足場の記録が無いので、予備の戻す場所へ戻す）
            if (!body.TryGetComponent(out FallRecoveryGroundTracker tracker))
            {
                tracker = body.gameObject.AddComponent<FallRecoveryGroundTracker>();
            }
            // 同じ体の別の当たり判定から同時に届いた落下は、すでに戻したので無視する
            if (!tracker.IsRecoveredThisStep)
            {
                tracker.Recover(_recoveryPoints, _heightOffset);
            }
        }
    }
}
