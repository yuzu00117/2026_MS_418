using UnityEngine;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵の徘徊行動規約の抽象基底クラス。
    /// 新しい徘徊パターンを追加する場合は本クラスを継承して実装する。
    /// </summary>
    public abstract class EnemyPatrolBase : MonoBehaviour
    {
        [Header("Patrol Movement")]
        [Tooltip("徘徊時の移動速度（m/s）")]
        [SerializeField, Min(0.1f)] protected float _patrolSpeed = 2.5f;

        public float PatrolSpeed => _patrolSpeed;

        /// <summary>
        /// このコンポーネントが対応する行動規約種別
        /// </summary>
        public abstract EnemyPatrolType PatrolType { get; }

        /// <summary>
        /// 徘徊ステートに入ったときの初期化処理。
        /// </summary>
        public virtual void OnPatrolEnter(EnemyMover mover) { }

        /// <summary>
        /// 徘徊ステート中の毎フレーム更新処理。
        /// </summary>
        public abstract void TickPatrol(EnemyMover mover, float deltaTime);

        /// <summary>
        /// 徘徊ステートを抜けるときの終了処理。
        /// </summary>
        public virtual void OnPatrolExit(EnemyMover mover) { }
    }
}
