using Aura.Core;
using Aura.Entities;
using Aura.PlayerControl;
using UnityEngine;

namespace Aura.PlayerSound
{
    /// <summary>プレイヤーが地面を移動する速さに合わせて、転がる音の音量を変える。シーンに単独で置く。</summary>
    [RequireComponent(typeof(AudioSource))]
    public class RollingSound : MonoBehaviour
    {
        [SerializeField, Tooltip("この速さで最大音量になる")]
        private float _maxSpeed = 8f;

        [SerializeField, Range(0f, 1f), Tooltip("最大音量")]
        private float _maxVolume = 1f;

        [SerializeField, Tooltip("1秒あたりの音量の変化量。床の継ぎ目で音が途切れるのを防ぐ")]
        private float _fadeSpeed = 8f;

        private AudioSource _audioSource;
        private Rigidbody _playerBody;
        private GroundChecker _groundChecker;

        private void Awake()
        {
            _audioSource = GetComponent<AudioSource>();
            _audioSource.volume = 0f;
        }

        private void OnEnable()
        {
            GameManager.OnPlayerSpawned += SetPlayer;
        }

        private void OnDisable()
        {
            GameManager.OnPlayerSpawned -= SetPlayer;
        }

        private void Update()
        {
            float targetVolume = 0f;
            bool isRolling = _playerBody != null && _groundChecker != null
                && _groundChecker.IsGrounded && Time.timeScale > 0f;
            if (isRolling)
            {
                Vector3 velocity = _playerBody.linearVelocity;
                velocity.y = 0f;
                targetVolume = Mathf.Clamp01(velocity.magnitude / _maxSpeed) * _maxVolume;
            }

            // ポーズ中も音を消せるように、止まらない時間を使う
            _audioSource.volume = Mathf.MoveTowards(
                _audioSource.volume, targetVolume, _fadeSpeed * Time.unscaledDeltaTime);
        }

        private void SetPlayer(Player player)
        {
            _playerBody = player.GetComponent<Rigidbody>();
            _groundChecker = player.GetComponentInChildren<GroundChecker>();
        }
    }
}
