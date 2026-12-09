using MiraiSozo.Options;
using UnityEngine;

namespace Aura.PlayerControl
{
    /// <summary>プレイヤーが地面を移動する速さに合わせて、転がる音の音量を変える。プレイヤーの子に置く。</summary>
    [RequireComponent(typeof(AudioSource), typeof(OptionAudioChannel))]
    public class RollingSound : MonoBehaviour
    {
        [SerializeField, Tooltip("この速さで最大音量になる")]
        private float _maxSpeed = 8f;

        [SerializeField, Range(0f, 1f), Tooltip("最大音量")]
        private float _maxVolume = 1f;

        [SerializeField, Tooltip("1秒あたりの音量の変化量。床の継ぎ目で音が途切れるのを防ぐ")]
        private float _fadeSpeed = 8f;

        // AudioSourceの音量を直接変えるとオプションの効果音音量が効かないため、これを通して変える
        private OptionAudioChannel _audioChannel;
        private AudioSource _audioSource;
        private Rigidbody _playerBody;
        private GroundChecker _groundChecker;
        private float _volume;

        private void Awake()
        {
            _audioChannel = GetComponent<OptionAudioChannel>();
            _audioSource = GetComponent<AudioSource>();
            _playerBody = GetComponentInParent<Rigidbody>();
            if (_playerBody != null)
            {
                _groundChecker = _playerBody.GetComponentInChildren<GroundChecker>();
            }
        }

        private void Update()
        {
            float targetVolume = 0f;
            bool isRolling = _groundChecker != null && _groundChecker.IsGrounded && Time.timeScale > 0f;
            if (isRolling)
            {
                Vector3 velocity = _playerBody.linearVelocity;
                velocity.y = 0f;
                targetVolume = Mathf.Clamp01(velocity.magnitude / _maxSpeed) * _maxVolume;
            }

            // ポーズ中も音を消せるように、止まらない時間を使う
            _volume = Mathf.MoveTowards(_volume, targetVolume, _fadeSpeed * Time.unscaledDeltaTime);
            _audioChannel.BaseVolume = _volume;

            // 音量0でも再生中は計算が残るため一時停止する。UnPauseなら続きから鳴るので継ぎ目が出ない
            if (_volume <= 0f && _audioSource.isPlaying)
            {
                _audioSource.Pause();
            }
            else if (targetVolume > 0f && !_audioSource.isPlaying)
            {
                _audioSource.UnPause();
            }
        }
    }
}
