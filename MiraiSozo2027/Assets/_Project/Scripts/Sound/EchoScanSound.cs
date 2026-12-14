using Aura.Echolocation;
using UnityEngine;

namespace Aura.Sound
{
    /// <summary>スキャン(エコーロケーション)をオンにしている間だけ、SoundPlayer のループ音を鳴らす。フェードや一時停止中の扱いは SoundPlayer に任せる。</summary>
    [RequireComponent(typeof(SoundPlayer))]
    public class EchoScanSound : MonoBehaviour
    {
        [SerializeField, Tooltip("音を鳴らす元のスキャン。空なら親から探す")]
        private EchoController _echo;

        private SoundPlayer _soundPlayer;
        private bool _wasScanning;

        private void Awake()
        {
            _soundPlayer = GetComponent<SoundPlayer>();
            if (_echo == null)
            {
                _echo = GetComponentInParent<EchoController>();
            }
        }

        private void Update()
        {
            bool isScanning = _echo != null && _echo.IsScanRequested;
            if (isScanning == _wasScanning) return;

            _wasScanning = isScanning;
            if (isScanning) _soundPlayer.Play();
            else _soundPlayer.Stop();
        }
    }
}
