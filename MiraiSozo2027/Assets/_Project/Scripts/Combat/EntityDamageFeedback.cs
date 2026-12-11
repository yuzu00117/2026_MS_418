using Aura.Cameras;
using Aura.Entities;
using UnityEngine;

namespace Aura.Combat
{
    /// <summary>
    /// Entity（敵・プレイヤー等）の被弾・撃破イベントを購読して演出を再生するコンポーネント。
    /// 状態管理（Entity / Enemy）と演出（カメラシェイク等）の責務を分離する。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Entity))]
    public class EntityDamageFeedback : MonoBehaviour
    {
        private const float DefaultHitShakeStrength = 0.08f;
        private const float DefaultHitShakeDuration = 0.15f;
        private const float DefaultDeathShakeStrength = 0.18f;
        private const float DefaultDeathShakeDuration = 0.25f;
        private const float DefaultVfxLifetime = 1.5f;

        [Header("Camera Shake（被弾時）")]
        [Tooltip("ダメージを受けたときにカメラシェイクを再生するか")]
        [SerializeField] private bool _isHitShakeEnabled = true;

        [Tooltip("被弾時のカメラシェイク強度")]
        [SerializeField, Min(0f)] private float _hitShakeStrength = DefaultHitShakeStrength;

        [Tooltip("被弾時のカメラシェイク時間（秒）")]
        [SerializeField, Min(0f)] private float _hitShakeDuration = DefaultHitShakeDuration;

        [Header("Camera Shake（撃破時）")]
        [Tooltip("HPが0になって撃破されたときにカメラシェイクを再生するか")]
        [SerializeField] private bool _isDeathShakeEnabled = true;

        [Tooltip("撃破時のカメラシェイク強度")]
        [SerializeField, Min(0f)] private float _deathShakeStrength = DefaultDeathShakeStrength;

        [Tooltip("撃破時のカメラシェイク時間（秒）")]
        [SerializeField, Min(0f)] private float _deathShakeDuration = DefaultDeathShakeDuration;

        [Header("VFX（エフェクト）")]
        [Tooltip("エフェクトの発生位置（未設定時はこのオブジェクトの位置を使用）")]
        [SerializeField] private Transform _vfxSpawnPoint;

        [Tooltip("被弾時に生成するヒットエフェクトのプレファブ")]
        [SerializeField] private GameObject _hitVfxPrefab;

        [Tooltip("撃破時に生成するエフェクトのプレファブ（未設定時は被弾用プレファブを使用）")]
        [SerializeField] private GameObject _deathVfxPrefab;

        [Tooltip("生成したエフェクトを自動破棄するまでの時間（秒）")]
        [SerializeField, Min(0.1f)] private float _vfxLifetime = DefaultVfxLifetime;

        private Entity _entity;

        private void Awake()
        {
            _entity = GetComponent<Entity>();
        }

        private void OnEnable()
        {
            if (_entity == null) return;
            _entity.OnDamageTaken += HandleDamageTaken;
            _entity.OnDied += HandleDied;
        }

        private void OnDisable()
        {
            if (_entity == null) return;
            _entity.OnDamageTaken -= HandleDamageTaken;
            _entity.OnDied -= HandleDied;
        }

        private void HandleDamageTaken(int damage)
        {
            bool isFatalHit = _entity != null && _entity.CurrentHp <= 0;

            // 撃破に至る一撃では直後に OnDied が発火するため、撃破シェイク有効時は二重再生を防ぐ
            if (_isHitShakeEnabled && !(isFatalHit && _isDeathShakeEnabled))
            {
                CameraShakeUtility.Play(_hitShakeStrength, _hitShakeDuration);
            }

            // 撃破時は HandleDied 側で撃破用（またはフォールバックの被弾用）VFXを1回だけ生成する
            if (!isFatalHit)
            {
                SpawnVfx(_hitVfxPrefab);
            }
        }

        private void HandleDied()
        {
            if (_isDeathShakeEnabled)
            {
                CameraShakeUtility.Play(_deathShakeStrength, _deathShakeDuration);
            }

            GameObject deathVfx = _deathVfxPrefab != null ? _deathVfxPrefab : _hitVfxPrefab;
            SpawnVfx(deathVfx);
        }

        private void SpawnVfx(GameObject vfxPrefab)
        {
            if (vfxPrefab == null) return;

            Vector3 spawnPosition = _vfxSpawnPoint != null ? _vfxSpawnPoint.position : transform.position;
            GameObject vfxInstance = Instantiate(vfxPrefab, spawnPosition, Quaternion.identity);
            PlayAllParticleSystems(vfxInstance);
            Destroy(vfxInstance, _vfxLifetime);
        }

        private static void PlayAllParticleSystems(GameObject root)
        {
            if (root == null) return;

            ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                if (!systems[i].isPlaying)
                {
                    systems[i].Play(false);
                }
            }
        }
    }
}
