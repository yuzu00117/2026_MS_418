using System.Collections.Generic;
using UnityEngine;
using Aura.PlayerControl;

namespace Aura.Kinesis
{
    [RequireComponent(typeof(Rigidbody))]
    public class PhononkinesisTarget : MonoBehaviour
    {
        public enum ReleaseBehavior
        {
            Auto,               // 初期設定を維持（元々浮いていれば浮いたまま、重力なら落下）
            AlwaysStayFloating, // 手放したら必ず空中で静止固定する（Kinematic化）
            AlwaysGravity       // 手放したら必ず重力で落下する
        }

        [Header("Settings")]
        [Tooltip("手放した（配置確定した）ときの挙動")]
        [SerializeField] private ReleaseBehavior _releaseBehavior = ReleaseBehavior.Auto;
        [Tooltip("手放したときの慣性減衰率（0～1、0で慣性なし）")]
        [SerializeField] private float _inertiaDamping = 0.5f; // 手放したときの慣性保持率（0～1、0で慣性なし）
        [Tooltip("接触時の法線Y成分がこの値の負値以下なら上に乗っていると判定（0～1）")]
        //上方向にいるかどうかの判定用の変数
        [SerializeField] private float _diagonalUpwardThreshold = 0.7f;

        [Tooltip("念力で掴めるかどうかのフラグ")]
        [SerializeField] private bool _canBeGrabbed = true;
        public bool CanBeGrabbed => _canBeGrabbed;

        private const string LowFrictionMaterialName = "PhononkinesisLowFrictionRuntime";
        private const float ObstacleContactFreshStepMultiplier = 1.5f;
        private const float MinObstacleNormalSqrMagnitude = 0.0001f;

        [Tooltip("掴んでいる間も回転できるか。OFF（通常）なら掴んだ物は回らない。\n" +
                 "軸を中心に回って動く物だけ ON にする")]
        [SerializeField] private bool _canRotateWhileHeld = false;
        public bool CanRotateWhileHeld => _canRotateWhileHeld;

        [Tooltip("掴んでいる間だけ摩擦を 0 にして壁・床への引っかかりを減らすか")]
        [SerializeField] private bool _isLowFrictionWhileHeld = true;

        public Rigidbody Rb { get; private set; }

        // 有効な対象の一覧。強調表示で周りの対象を探すときに、毎フレーム全体を探し直さずに済むようにする。
        private static readonly List<PhononkinesisTarget> s_activeTargets = new List<PhononkinesisTarget>();
        private static PhysicsMaterial s_lowFrictionMaterial;
        /// <summary>今シーンにある有効な対象の一覧。</summary>
        public static IReadOnlyList<PhononkinesisTarget> ActiveTargets => s_activeTargets;

        private readonly List<Collider> _cachedColliders = new List<Collider>();
        private readonly List<PhysicsMaterial> _originalMaterials = new List<PhysicsMaterial>();
        private bool _hasAppliedLowFriction;
        private float _lastObstacleContactFixedTime = float.NegativeInfinity;
        private Vector3 _obstacleContactNormalSum;
        private int _obstacleContactCount;

        private bool _initialUseGravity;
        private bool _initialIsKinematic;
        private float _initialLinearDamping;
        private RigidbodyConstraints _initialConstraints;

        public bool IsTouchingPlayer { get; private set; }
        public bool IsPlayerRiding { get; private set; }

        private void Awake()
        {
            Rb = GetComponent<Rigidbody>();
            _initialUseGravity = Rb.useGravity;
            _initialIsKinematic = Rb.isKinematic;
            _initialLinearDamping = Rb.linearDamping;
            _initialConstraints = Rb.constraints;
        }

        private void OnEnable()
        {
            s_activeTargets.Add(this);
        }

        private void OnDisable()
        {
            RestoreOriginalMaterials();
            ResetObstacleContacts();
            s_activeTargets.Remove(this);
        }

        // ドメインのリロードを切っていても、前回のプレイの一覧が残らないようにする。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActiveTargets()
        {
            s_activeTargets.Clear();
            s_lowFrictionMaterial = null;
        }

        private void OnCollisionStay(Collision collision)
        {
            bool isPlayer = collision.gameObject.CompareTag("Player") ||
                collision.gameObject.GetComponent<PlayerController>() != null;

            if (isPlayer)
            {
                IsTouchingPlayer = true;

                // 接触面の法線をチェック
                IsPlayerRiding = false;
                for (int i = 0; i < collision.contactCount; i++)
                {
                    if (collision.GetContact(i).normal.y < -_diagonalUpwardThreshold)
                    {
                        IsPlayerRiding = true;
                        break;
                    }
                }
                return;
            }

            // プレイヤー以外の障害物（壁・床・段差等）の接触法線を物理ステップ単位で集計する
            if (!Mathf.Approximately(_lastObstacleContactFixedTime, Time.fixedTime))
            {
                _lastObstacleContactFixedTime = Time.fixedTime;
                _obstacleContactNormalSum = Vector3.zero;
                _obstacleContactCount = 0;
            }

            for (int i = 0; i < collision.contactCount; i++)
            {
                _obstacleContactNormalSum += collision.GetContact(i).normal;
                _obstacleContactCount++;
            }
        }

        private void OnCollisionExit(Collision collision)
        {
            if(collision.gameObject.CompareTag("Player") || 
            collision.gameObject.GetComponent<PlayerController>() != null)
            {
                IsTouchingPlayer = false;
                IsPlayerRiding = false;
            }
        }

        /// <summary>
        /// 掴まれた瞬間の処理（物理で運べるように一時調整）
        /// </summary>
        public void OnGrabbed()
        {
            Rb.isKinematic = false;
            Rb.useGravity = false;
            Rb.linearDamping = 1.0f; // ブレ防止
            // 回って動く物（レバーなど）は、回転を止めると動けなくなるので止めない
            Rb.constraints = _canRotateWhileHeld
                ? _initialConstraints
                : _initialConstraints | RigidbodyConstraints.FreezeRotation;
            IsTouchingPlayer = false;
            IsPlayerRiding = false;
            ResetObstacleContacts();

            if (_isLowFrictionWhileHeld && !_canRotateWhileHeld)
            {
                ApplyLowFrictionMaterials();
            }
        }

        /// <summary>
        /// 手放された（配置確定）瞬間の処理
        /// </summary>
        public void OnReleased()
        {
            switch (_releaseBehavior)
            {
                case ReleaseBehavior.Auto:
                    // 元々の設定に忠実に復帰
                    Rb.linearVelocity *= _inertiaDamping; // 少し減速して落下
                    Rb.angularVelocity = Vector3.zero;
                    Rb.isKinematic = _initialIsKinematic;
                    Rb.useGravity = _initialUseGravity;
                    break;

                case ReleaseBehavior.AlwaysStayFloating:
                    // 空中でピタッと静止固定
                    Rb.linearVelocity = Vector3.zero;
                    Rb.angularVelocity = Vector3.zero;
                    Rb.isKinematic = true;
                    Rb.useGravity = false;
                    break;

                case ReleaseBehavior.AlwaysGravity:
                    // 通常の物理落下
                    Rb.linearVelocity *= _inertiaDamping; // 少し減速して落下
                    Rb.isKinematic = false;
                    Rb.useGravity = true;
                    break;
            }

            Rb.linearDamping = _initialLinearDamping;
            Rb.constraints = _initialConstraints;
            IsTouchingPlayer = false;
            IsPlayerRiding = false;
            ResetObstacleContacts();
            RestoreOriginalMaterials();
        }

        /// <summary>
        /// 直近の物理ステップでプレイヤー以外の障害物（壁・床等）と接触していれば、
        /// 障害物から離れる向き（平均接触法線）を取得する。
        /// </summary>
        public bool TryGetObstacleContactNormal(out Vector3 normal)
        {
            bool isFresh = _obstacleContactCount > 0 &&
                (Time.fixedTime - _lastObstacleContactFixedTime) <= Time.fixedDeltaTime * ObstacleContactFreshStepMultiplier;

            if (isFresh && _obstacleContactNormalSum.sqrMagnitude > MinObstacleNormalSqrMagnitude)
            {
                normal = _obstacleContactNormalSum.normalized;
                return true;
            }

            normal = Vector3.zero;
            return false;
        }

        private void ResetObstacleContacts()
        {
            _lastObstacleContactFixedTime = float.NegativeInfinity;
            _obstacleContactNormalSum = Vector3.zero;
            _obstacleContactCount = 0;
        }

        private void ApplyLowFrictionMaterials()
        {
            if (_hasAppliedLowFriction) return;

            _cachedColliders.Clear();
            _originalMaterials.Clear();
            GetComponentsInChildren(true, _cachedColliders);

            PhysicsMaterial lowFriction = GetOrCreateLowFrictionMaterial();
            for (int i = 0; i < _cachedColliders.Count; i++)
            {
                Collider col = _cachedColliders[i];
                if (col == null || col.isTrigger)
                {
                    _originalMaterials.Add(null);
                    continue;
                }

                _originalMaterials.Add(col.sharedMaterial);
                col.sharedMaterial = lowFriction;
            }

            _hasAppliedLowFriction = true;
        }

        private void RestoreOriginalMaterials()
        {
            if (!_hasAppliedLowFriction) return;

            int count = Mathf.Min(_cachedColliders.Count, _originalMaterials.Count);
            for (int i = 0; i < count; i++)
            {
                Collider col = _cachedColliders[i];
                if (col != null && !col.isTrigger)
                {
                    col.sharedMaterial = _originalMaterials[i];
                }
            }

            _cachedColliders.Clear();
            _originalMaterials.Clear();
            _hasAppliedLowFriction = false;
        }

        private static PhysicsMaterial GetOrCreateLowFrictionMaterial()
        {
            if (s_lowFrictionMaterial == null)
            {
                s_lowFrictionMaterial = new PhysicsMaterial(LowFrictionMaterialName)
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            return s_lowFrictionMaterial;
        }

    }
}
