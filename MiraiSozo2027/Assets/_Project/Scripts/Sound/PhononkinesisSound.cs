using Aura.Kinesis;
using UnityEngine;

namespace Aura.Sound
{
    /// <summary>念力で物をつかんでいる間だけ、SoundPlayer のループ音を鳴らす。フェードや一時停止中の扱いは SoundPlayer に任せる。</summary>
    [RequireComponent(typeof(SoundPlayer))]
    public class PhononkinesisSound : MonoBehaviour
    {
        [SerializeField, Tooltip("音を鳴らす元の念力。空なら親から探す")]
        private Phononkinesis _kinesis;
        private NewPhononkinesis _newKinesis;

        private SoundPlayer _soundPlayer;
        private bool _wasHolding;

        private void Awake()
        {
            _soundPlayer = GetComponent<SoundPlayer>();
            if (_kinesis == null)
            {
                _kinesis = GetComponentInParent<Phononkinesis>();
            }
            _newKinesis = GetComponentInParent<NewPhononkinesis>();
        }

        private void Update()
        {
            bool isHolding = (_kinesis != null && _kinesis.CurrentState == Phononkinesis.State.Holding)
                || (_newKinesis != null && _newKinesis.IsHolding);
            if (isHolding == _wasHolding) return;

            _wasHolding = isHolding;
            if (isHolding) _soundPlayer.Play();
            else _soundPlayer.Stop();
        }
    }
}
