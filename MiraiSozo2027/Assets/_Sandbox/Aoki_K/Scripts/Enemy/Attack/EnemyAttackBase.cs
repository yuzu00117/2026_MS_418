using UnityEngine;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵の攻撃処理の抽象基底クラス。
    /// ビーム攻撃や体当たりなど、具体的な攻撃実装はこのクラスを継承して作成する。
    /// </summary>
    public abstract class EnemyAttackBase : MonoBehaviour
    {
        private const float DefaultPostAttackStiffDuration = 1.5f;

        [Header("Attack Range")]
        [Tooltip("攻撃を開始できる最大距離（m）")]
        [SerializeField, Min(0.1f)] protected float _attackRange = 3f;

        [Header("Post-Attack Stiff")]
        [Tooltip("発射モーション終了後、Idle状態でその場に待機する発射硬直時間（秒）")]
        [SerializeField, Min(0f)] protected float _postAttackStiffDuration = DefaultPostAttackStiffDuration;

        public float AttackRange => _attackRange;
        public float PostAttackStiffDuration => _postAttackStiffDuration;

        /// <summary>
        /// 現在攻撃モーション・照射等の実行中か
        /// </summary>
        public abstract bool IsAttacking { get; }

        /// <summary>
        /// 攻撃開始から硬直終了までの合計時間（秒）。0以下の場合は不定長。
        /// </summary>
        public virtual float TotalAttackDuration => 0f;

        /// <summary>
        /// ターゲットに対して攻撃を開始できる条件を満たしているか
        /// </summary>
        public virtual bool CanAttack(Transform target)
        {
            if (target == null)
            {
                return false;
            }

            Vector3 diff = target.position - transform.position;
            return diff.sqrMagnitude <= _attackRange * _attackRange;
        }

        /// <summary>
        /// 攻撃を開始する。
        /// </summary>
        public abstract void BeginAttack(Transform target);

        /// <summary>
        /// 攻撃中の毎フレーム更新処理。
        /// </summary>
        public abstract void TickAttack(Transform target, float deltaTime);

        /// <summary>
        /// スタンや死亡などで攻撃を中断する際の後片付け。
        /// </summary>
        public abstract void CancelAttack();
    }
}
