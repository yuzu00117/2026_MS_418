using Aura.UI.Options;
using UnityEngine;

namespace Aura.Sound
{
    /// <summary>音を鳴らすオブジェクトに付け、Inspectorで音を登録して使う。
    /// スクリプトからは Play() / Stop() / Volume で操作する。
    /// BGMは分類をBGM・ループと自動再生をオンにしてシーンに置く。</summary>
    [RequireComponent(typeof(AudioSource), typeof(OptionAudioChannel))]
    public sealed class SoundPlayer : MonoBehaviour
    {
        [Header("Sound")]
        [SerializeField, Tooltip("鳴らす音のファイル。1つの SoundPlayer で1つの音を担当します")]
        private AudioClip _clip;

        [SerializeField, Tooltip("オプション画面のどの音量が効くか。効果音はSE、曲はBGM、声はVoice")]
        private OptionAudioCategory _category = OptionAudioCategory.SE;

        [SerializeField, Tooltip("オフ: 鳴らすたびに重ねて鳴る(攻撃音など)。オン: 1つだけ鳴り続ける(BGM・環境音など)")]
        private bool _isLoop;

        [SerializeField, Range(0f, 1f), Tooltip("この音の最大の大きさ(0〜1)。スクリプトの Volume はこれに掛ける倍率です")]
        private float _volume = 1f;

        [Header("Playback")]
        [SerializeField, Tooltip("シーン開始時に自動で鳴らす。BGMはオン、効果音はふつうオフ")]
        private bool _isPlayOnStart;

        [SerializeField, Min(0f), Tooltip("ループ音の鳴り始め・止めるとき・音量を変えるときに、何秒かけて変えるか。0で即時。ループがオフなら使いません。BGMは1秒くらいがおすすめ")]
        private float _fadeTime = 0.2f;

        [Header("3D")]
        [SerializeField, Tooltip("オン: このオブジェクトの位置から聞こえ、離れると小さくなる。オフ: どこにいても同じ大きさ(BGM・UIの音向け)")]
        private bool _isSpatial;

        [SerializeField, Min(0f), Tooltip("この距離(m)までは同じ大きさで聞こえます。Is Spatial がオンのときだけ使います")]
        private float _minDistance = 1f;

        [SerializeField, Min(0f), Tooltip("この距離(m)で聞こえなくなります。Is Spatial がオンのときだけ使います")]
        private float _maxDistance = 30f;

        private AudioSource _source;
        private OptionAudioChannel _channel;
        private float _targetScale = 1f;
        private float _currentVolume;
        private bool _isPlaying;

        /// <summary>0〜1の倍率。最終音量は _volume * Volume。ループ音はフェードしながら変わる。</summary>
        public float Volume
        {
            get => _targetScale;
            set => _targetScale = Mathf.Clamp01(value);
        }

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _channel = GetComponent<OptionAudioChannel>();

            _channel.Category = _category;
            _source.playOnAwake = false;
            _source.loop = _isLoop;
            _source.clip = _clip;
            _source.spatialBlend = _isSpatial ? 1f : 0f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = _minDistance;
            _source.maxDistance = _maxDistance;
        }

        private void Start()
        {
            // ループ音はフェードインから始める。OptionAudioChannelのAwakeで上書きされないよう、Awakeではなくここで設定する
            if (_isLoop) _channel.BaseVolume = 0f;
            if (_isPlayOnStart) Play();
        }

        private void Update()
        {
            if (!_isLoop) return;

            // ポーズ中もBGMは流すが、効果音は止まった場面に合わないため、BGM以外は音量0へ向かう
            bool isPaused = Time.timeScale == 0f;
            float target = (_isPlaying && !(isPaused && _category != OptionAudioCategory.BGM))
                ? _volume * _targetScale
                : 0f;

            // ポーズ中も進む時間を使う
            if (_fadeTime <= 0f) _currentVolume = target;
            else _currentVolume = Mathf.MoveTowards(_currentVolume, target, Time.unscaledDeltaTime / _fadeTime);

            _channel.BaseVolume = _currentVolume;

            if (!_isPlaying && _currentVolume <= 0f && _source.isPlaying) _source.Stop();
        }

        public void Play()
        {
            if (_clip == null) return;

            if (!_isLoop)
            {
                // 重ねて鳴らすため、AudioSourceの音量を直接変えず OptionAudioChannel を通す
                _channel.BaseVolume = _volume * _targetScale;
                _source.PlayOneShot(_clip);
                return;
            }

            _isPlaying = true;
            if (!_source.isPlaying) _source.Play();
        }

        public void Stop()
        {
            if (_isLoop)
            {
                // フェードアウトしてから止まる
                _isPlaying = false;
                return;
            }

            _source.Stop();
        }
    }
}
