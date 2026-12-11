using UnityEngine;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 溜め演出のあと、直進弾（EnemyProjectile）を発射する敵の遠距離攻撃コンポーネント。
    /// </summary>
    public class EnemyBallAttack : EnemyAttackBase
    {
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private const float ReferenceChargeVfxDuration = 0.56f;
        private const float MinChargeDurationForVfxSync = 0.05f;
        private const float DefaultChargeDuration = 0.84f;
        private const float DefaultPostFireRecovery = 0.4f;
        private const float DefaultPostFireChargeVfxLifetime = 1.0f;
        private const float DefaultProjectileSpeed = 12f;
        private const float DefaultProjectileLifetime = 2.0f;
        private const int DefaultDamage = 1;
        private const float DefaultAimHeightOffset = 1.0f;
        private static readonly Vector3 DefaultFallbackMuzzleOffset = new Vector3(0f, 1.2f, 0.8f);

        private const int GizmoCircleSegments = 32;
        private const float GizmoRangeHeightOffset = 0.05f;
        private const float GizmoMuzzleSphereRadius = 0.15f;
        private static readonly Color GizmoAttackRangeColor = new Color(1f, 0.2f, 0.2f, 0.65f);

        [Header("Prefabs")]
        [Tooltip("溜め〜発射フラッシュ用のVFXプレファブ（任意）")]
        [SerializeField] private GameObject _chargeVfxPrefab;

        [Tooltip("発射する弾丸プレファブ（EnemyProjectile 付き）")]
        [SerializeField] private EnemyProjectile _projectilePrefab;

        [Header("Muzzle & Aim")]
        [Tooltip("発射位置のTransform（未設定時は敵ローカルの _fallbackMuzzleOffset を使用）")]
        [SerializeField] private Transform _muzzlePoint;

        [Tooltip("_muzzlePoint 未設定時のローカル発射オフセット")]
        [SerializeField] private Vector3 _fallbackMuzzleOffset = DefaultFallbackMuzzleOffset;

        [Tooltip("ターゲットの足元から狙う高さオフセット（m）")]
        [SerializeField, Min(0f)] private float _aimHeightOffset = DefaultAimHeightOffset;

        [Tooltip("true: ターゲット座標へ向けて発射 / false: Muzzle（未設定時はEnemy）の正面方向へ発射")]
        [SerializeField] private bool _isAimingAtTarget = true;

        [Header("Timing")]
        [Tooltip("溜め開始から弾を発射するまでの時間（秒）")]
        [SerializeField, Min(0f)] private float _chargeDuration = DefaultChargeDuration;

        [Tooltip("発射後の攻撃モーション余韻時間（秒）。終了後に発射硬直（Idle待機）へ移る")]
        [SerializeField, Min(0f)] private float _postFireRecovery = DefaultPostFireRecovery;

        [Tooltip("チャージ時間（_chargeDuration）に合わせて溜めVFXの再生速度を自動補正するか")]
        [SerializeField] private bool _isChargeVfxSpeedSynced = true;

        [Tooltip("発射後の溜め・フラッシュVFXを残して自動破棄するまでの追加時間（秒）")]
        [SerializeField, Min(0.1f)] private float _postFireChargeVfxLifetime = DefaultPostFireChargeVfxLifetime;

        [Header("Projectile Settings")]
        [Tooltip("弾速（m/s）")]
        [SerializeField, Min(0.1f)] private float _projectileSpeed = DefaultProjectileSpeed;

        [Tooltip("弾の寿命（秒）")]
        [SerializeField, Min(0.1f)] private float _projectileLifetime = DefaultProjectileLifetime;

        [Tooltip("ヒット時に与えるダメージ量（段階数）")]
        [SerializeField, Min(1)] private int _damage = DefaultDamage;

        [Header("Attack Condition")]
        [Tooltip("攻撃開始時に EnemySensor の視線チェック（遮蔽なし）を要求するか")]
        [SerializeField] private bool _isLineOfSightRequired = true;

        private EnemySensor _sensor;
        private bool _isAttacking;
        private bool _hasFired;
        private float _elapsedTime;
        private GameObject _activeChargeVfx;

        public override bool IsAttacking => _isAttacking;
        public override float TotalAttackDuration => _chargeDuration + _postFireRecovery;

        private void Awake()
        {
            _sensor = GetComponent<EnemySensor>();
        }

        private void OnDisable()
        {
            CancelAttack();
        }

        public override bool CanAttack(Transform target)
        {
            if (_isAttacking || _projectilePrefab == null)
            {
                return false;
            }

            if (!base.CanAttack(target))
            {
                return false;
            }

            if (_isLineOfSightRequired && _sensor != null && !_sensor.HasLineOfSightToTarget())
            {
                return false;
            }

            return true;
        }

        public override void BeginAttack(Transform target)
        {
            if (_projectilePrefab == null)
            {
                Debug.LogWarning($"[EnemyBallAttack] _projectilePrefab が未設定です: {name}");
                _isAttacking = false;
                return;
            }

            _isAttacking = true;
            _hasFired = false;
            _elapsedTime = 0f;

            SpawnChargeVfx();

            if (_chargeDuration <= 0f)
            {
                FireProjectile(target);
            }
        }

        public override void TickAttack(Transform target, float deltaTime)
        {
            if (!_isAttacking)
            {
                return;
            }

            _elapsedTime += deltaTime;

            if (!_hasFired && _elapsedTime >= _chargeDuration)
            {
                FireProjectile(target);
            }

            if (_hasFired && _elapsedTime >= _chargeDuration + _postFireRecovery)
            {
                _isAttacking = false;
            }
        }

        public override void CancelAttack()
        {
            _isAttacking = false;

            // 発射前に中断された場合のみ、再生中の溜めVFXを即座に破棄する
            if (!_hasFired && _activeChargeVfx != null)
            {
                Destroy(_activeChargeVfx);
                _activeChargeVfx = null;
            }
        }

        private void SpawnChargeVfx()
        {
            if (_activeChargeVfx != null)
            {
                Destroy(_activeChargeVfx);
                _activeChargeVfx = null;
            }

            if (_chargeVfxPrefab == null)
            {
                return;
            }

            Transform parent = _muzzlePoint != null ? _muzzlePoint : transform;
            Vector3 spawnPos = GetMuzzlePosition();
            Quaternion spawnRot = _muzzlePoint != null ? _muzzlePoint.rotation : transform.rotation;

            _activeChargeVfx = Instantiate(_chargeVfxPrefab, spawnPos, spawnRot, parent);

            // 基準の0.56sからチャージ時間を変えても発射フラッシュのタイミングがズレないよう再生速度を補正する
            float speedScale = (_isChargeVfxSpeedSynced && _chargeDuration >= MinChargeDurationForVfxSync)
                ? ReferenceChargeVfxDuration / _chargeDuration
                : 1f;

            ParticleSystem[] systems = _activeChargeVfx.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                if (!Mathf.Approximately(speedScale, 1f))
                {
                    ParticleSystem.MainModule main = systems[i].main;
                    main.simulationSpeed *= speedScale;
                }
                systems[i].Play(false);
            }
        }

        private void FireProjectile(Transform target)
        {
            _hasFired = true;

            // 発射フラッシュ（flareImpact / halo）が最後まで再生されるよう遅延破棄に切り替え
            if (_activeChargeVfx != null)
            {
                Destroy(_activeChargeVfx, _postFireChargeVfxLifetime);
                _activeChargeVfx = null;
            }

            Vector3 spawnPos = GetMuzzlePosition();
            Vector3 direction = ComputeAimDirection(spawnPos, target);

            EnemyProjectile projectile = Instantiate(
                _projectilePrefab,
                spawnPos,
                Quaternion.LookRotation(direction, Vector3.up));

            projectile.Launch(direction, _projectileSpeed, _projectileLifetime, _damage, transform);
        }

        private Vector3 GetMuzzlePosition()
        {
            return _muzzlePoint != null
                ? _muzzlePoint.position
                : transform.TransformPoint(_fallbackMuzzleOffset);
        }

        private Vector3 ComputeAimDirection(Vector3 spawnPos, Transform target)
        {
            if (_isAimingAtTarget && target != null)
            {
                Vector3 aimPoint = target.position + Vector3.up * _aimHeightOffset;
                Vector3 toTarget = aimPoint - spawnPos;
                if (toTarget.sqrMagnitude > MinDirectionSqrMagnitude)
                {
                    return toTarget.normalized;
                }
            }

            Vector3 forward = _muzzlePoint != null ? _muzzlePoint.forward : transform.forward;
            return forward.sqrMagnitude > MinDirectionSqrMagnitude ? forward.normalized : transform.forward;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = GizmoAttackRangeColor;
            float step = Mathf.PI * 2f / GizmoCircleSegments;
            Vector3 center = transform.position;
            Vector3 prev = center + new Vector3(_attackRange, GizmoRangeHeightOffset, 0f);
            for (int i = 1; i <= GizmoCircleSegments; i++)
            {
                float rad = step * i;
                Vector3 next = center + new Vector3(
                    Mathf.Cos(rad) * _attackRange,
                    GizmoRangeHeightOffset,
                    Mathf.Sin(rad) * _attackRange);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }

            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(GetMuzzlePosition(), GizmoMuzzleSphereRadius);
        }
    }
}
