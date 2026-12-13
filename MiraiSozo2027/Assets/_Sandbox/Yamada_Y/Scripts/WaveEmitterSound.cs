using Aura.UI.Options;
using Aura.Wave;
using UnityEngine;

namespace Aura.Sandbox.YamadaY
{
    /// <summary>波を撃っている間だけ、ループ音を鳴らす。離したら短く小さくしてから止める。</summary>
    [RequireComponent(typeof(AudioSource), typeof(OptionAudioChannel))]
    public class WaveEmitterSound : MonoBehaviour
    {
        [SerializeField, Tooltip("音を鳴らす元の波。空なら親から探す")]
        private WaveEmitter _emitter;

        [SerializeField, Range(0f, 1f), Tooltip("最大音量")]
        private float _maxVolume = 1f;

        [SerializeField, Tooltip("1秒あたりの音量の変化量。大きいほど鳴り始め・鳴り終わりが速い")]
        private float _fadeSpeed = 10f;

        // AudioSourceの音量を直接変えるとオプションの効果音音量が効かないため、これを通して変える
        private OptionAudioChannel _audioChannel;
        private AudioSource _audioSource;
        private float _volume;

        private void Awake()
        {
            _audioChannel = GetComponent<OptionAudioChannel>();
            _audioSource = GetComponent<AudioSource>();
            _audioSource.loop = true;
            _audioSource.playOnAwake = false;
            if (_emitter == null)
            {
                _emitter = GetComponentInParent<WaveEmitter>();
            }
        }

        private void Update()
        {
            bool isFiring = _emitter != null && _emitter.IsFiring && Time.timeScale > 0f;
            float targetVolume = isFiring ? _maxVolume : 0f;

            // ポーズ中も音を消せるように、止まらない時間を使う
            _volume = Mathf.MoveTowards(_volume, targetVolume, _fadeSpeed * Time.unscaledDeltaTime);
            _audioChannel.BaseVolume = _volume;

            if (isFiring && !_audioSource.isPlaying)
            {
                _audioSource.Play();
            }
            else if (_volume <= 0f && _audioSource.isPlaying)
            {
                _audioSource.Stop();
            }
        }
    }
}
