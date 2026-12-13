using Aura.Wave;
using UnityEngine;

namespace Aura.Sound
{
    /// <summary>波を撃っている間だけ、SoundPlayer のループ音を鳴らす。フェードや一時停止中の扱いは SoundPlayer に任せる。</summary>
    [RequireComponent(typeof(SoundPlayer))]
    public class WaveEmitterSound : MonoBehaviour
    {
        [SerializeField, Tooltip("音を鳴らす元の波。空なら親から探す")]
        private WaveEmitter _emitter;

        private SoundPlayer _soundPlayer;
        private bool _wasFiring;

        private void Awake()
        {
            _soundPlayer = GetComponent<SoundPlayer>();
            if (_emitter == null)
            {
                _emitter = GetComponentInParent<WaveEmitter>();
            }
        }

        private void Update()
        {
            bool isFiring = _emitter != null && _emitter.IsFiring;
            if (isFiring == _wasFiring) return;

            _wasFiring = isFiring;
            if (isFiring) _soundPlayer.Play();
            else _soundPlayer.Stop();
        }
    }
}
