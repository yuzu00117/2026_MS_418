using UnityEngine;
using Aura.Combat;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵が発射する直進弾プロジェクタイル。
    /// SphereCast によるすり抜け防止判定・ダメージ付与・着弾爆発VFX生成・寿命管理を担当する。
    /// </summary>
    public class EnemyProjectile : MonoBehaviour
    {
        private const int HitBufferSize = 16;
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private const float MinSpeed = 0.1f;
        private const float MinLifetime = 0.05f;
        private const int MinDamage = 1;
        private const float DefaultHitRadius = 0.4f;
        private const float DefaultImpactVfxLifetime = 2.0f;
        private static readonly Color HitRadiusGizmoColor = new Color(1f, 0.35f, 0.1f, 0.85f);

        [Header("Hit Detection")]
        [Tooltip("弾の当たり判定半径（m）。飛翔VFXの見た目の球サイズに合わせる")]
        [SerializeField, Min(0.05f)] private float _hitRadius = DefaultHitRadius;

        [Tooltip("ダメージを与える対象レイヤー（Player など）")]
        [SerializeField] private LayerMask _targetLayers = ~0;

        [Tooltip("着弾して消滅する障害物レイヤー（壁・床など）")]
        [SerializeField] private LayerMask _obstacleLayers = ~0;

        [Tooltip("当たり判定から除外するレイヤー（他の敵や特定ギミック等）")]
        [SerializeField] private LayerMask _ignoreLayers = 0;

        [Header("Impact VFX")]
        [Tooltip("着弾時・消滅時に生成する爆発VFXプレファブ")]
        [SerializeField] private GameObject _impactVfxPrefab;

        [Tooltip("生成した爆発VFXを自動破棄するまでの時間（秒）")]
        [SerializeField, Min(0.1f)] private float _impactVfxLifetime = DefaultImpactVfxLifetime;

        [Tooltip("寿命切れで消滅した際にも爆発VFXを再生するか")]
        [SerializeField] private bool _isImpactOnTimeoutEnabled = true;

        private readonly RaycastHit[] _castHits = new RaycastHit[HitBufferSize];
        private readonly Collider[] _overlapHits = new Collider[HitBufferSize];

        private Vector3 _direction;
        private float _speed;
        private float _remainingLifetime;
        private int _damage;
        private Transform _ownerRoot;
        private bool _isLaunched;
        private bool _hasImpacted;

        /// <summary>
        /// 発射パラメータを設定して弾を飛翔開始する。
        /// </summary>
        public void Launch(Vector3 direction, float speed, float lifetime, int damage, Transform ownerRoot)
        {
            _direction = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : transform.forward;
            _speed = Mathf.Max(MinSpeed, speed);
            _remainingLifetime = Mathf.Max(MinLifetime, lifetime);
            _damage = Mathf.Max(MinDamage, damage);
            _ownerRoot = ownerRoot;
            _isLaunched = true;
            _hasImpacted = false;

            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
            PlayAllParticleSystems(gameObject);

            // 発射瞬間にすでに重なっている対象（至近距離）を判定
            CheckInitialOverlap();
        }

        private void Update()
        {
            if (!_isLaunched || _hasImpacted)
            {
                return;
            }

            float dt = Time.deltaTime;
            float moveDistance = _speed * dt;

            if (TryDetectHitAlongStep(moveDistance, out Collider hitCollider, out Vector3 hitPoint, out Vector3 hitNormal))
            {
                HandleImpact(hitCollider, hitPoint, hitNormal);
                return;
            }

            transform.position += _direction * moveDistance;

            _remainingLifetime -= dt;
            if (_remainingLifetime <= 0f)
            {
                HandleTimeout();
            }
        }

        private void CheckInitialOverlap()
        {
            int combinedMask = GetDetectionLayerMask();
            if (combinedMask == 0)
            {
                return;
            }

            int count = Physics.OverlapSphereNonAlloc(
                transform.position,
                _hitRadius,
                _overlapHits,
                combinedMask,
                QueryTriggerInteraction.Ignore);

            Collider obstacleCandidate = null;

            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapHits[i];
                if (IsIgnoredCollider(col))
                {
                    continue;
                }

                // ダメージ対象を優先
                if (IsInLayerMask(col.gameObject.layer, _targetLayers))
                {
                    IDamageable damageable = col.GetComponentInParent<IDamageable>();
                    if (damageable != null && !damageable.IsDead)
                    {
                        HandleImpact(col, transform.position, -_direction);
                        return;
                    }
                }

                if (obstacleCandidate == null && IsInLayerMask(col.gameObject.layer, _obstacleLayers))
                {
                    obstacleCandidate = col;
                }
            }

            if (obstacleCandidate != null)
            {
                HandleImpact(obstacleCandidate, transform.position, -_direction);
            }
        }

        private bool TryDetectHitAlongStep(
            float moveDistance,
            out Collider closestCollider,
            out Vector3 closestPoint,
            out Vector3 closestNormal)
        {
            closestCollider = null;
            closestPoint = transform.position;
            closestNormal = -_direction;

            int combinedMask = GetDetectionLayerMask();
            if (combinedMask == 0)
            {
                return false;
            }

            int hitCount = Physics.SphereCastNonAlloc(
                transform.position,
                _hitRadius,
                _direction,
                _castHits,
                moveDistance,
                combinedMask,
                QueryTriggerInteraction.Ignore);

            float minDistance = float.PositiveInfinity;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _castHits[i];
                if (IsIgnoredCollider(hit.collider))
                {
                    continue;
                }

                if (hit.distance < minDistance)
                {
                    minDistance = hit.distance;
                    closestCollider = hit.collider;
                    closestPoint = hit.distance > 0f ? hit.point : transform.position;
                    closestNormal = hit.normal.sqrMagnitude > MinDirectionSqrMagnitude ? hit.normal : -_direction;
                }
            }

            return closestCollider != null;
        }

        private void HandleImpact(Collider hitCollider, Vector3 hitPoint, Vector3 hitNormal)
        {
            if (_hasImpacted)
            {
                return;
            }

            _hasImpacted = true;

            if (hitCollider != null && IsInLayerMask(hitCollider.gameObject.layer, _targetLayers))
            {
                IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();
                if (damageable != null && !damageable.IsDead)
                {
                    damageable.TakeDamage(_damage);
                }
            }

            SpawnImpactVfx(hitPoint, hitNormal);
            Destroy(gameObject);
        }

        private void HandleTimeout()
        {
            if (_hasImpacted)
            {
                return;
            }

            _hasImpacted = true;

            if (_isImpactOnTimeoutEnabled)
            {
                SpawnImpactVfx(transform.position, -_direction);
            }

            Destroy(gameObject);
        }

        private void SpawnImpactVfx(Vector3 position, Vector3 normal)
        {
            if (_impactVfxPrefab == null)
            {
                return;
            }

            Quaternion rotation = normal.sqrMagnitude > MinDirectionSqrMagnitude
                ? Quaternion.LookRotation(normal, Vector3.up)
                : Quaternion.identity;

            GameObject impactObj = Instantiate(_impactVfxPrefab, position, rotation);
            PlayAllParticleSystems(impactObj);
            Destroy(impactObj, _impactVfxLifetime);
        }

        private int GetDetectionLayerMask()
        {
            return (_targetLayers.value | _obstacleLayers.value) & ~_ignoreLayers.value;
        }

        private bool IsIgnoredCollider(Collider col)
        {
            if (col == null)
            {
                return true;
            }

            if (IsInLayerMask(col.gameObject.layer, _ignoreLayers))
            {
                return true;
            }

            Transform t = col.transform;
            if (t.IsChildOf(transform))
            {
                return true;
            }

            if (_ownerRoot != null && t.IsChildOf(_ownerRoot))
            {
                return true;
            }

            return false;
        }

        private static bool IsInLayerMask(int layer, LayerMask mask)
        {
            return (mask.value & (1 << layer)) != 0;
        }

        private static void PlayAllParticleSystems(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                systems[i].Play(false);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = HitRadiusGizmoColor;
            Gizmos.DrawWireSphere(transform.position, _hitRadius);
        }
    }
}
