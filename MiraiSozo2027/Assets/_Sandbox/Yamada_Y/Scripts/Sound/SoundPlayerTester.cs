using Aura.Sound;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aura.Sandbox.YamadaY
{
    /// <summary>キー1〜5で SoundPlayer の動きを確かめる(確認用)。</summary>
    public sealed class SoundPlayerTester : MonoBehaviour
    {
        [SerializeField] private SoundPlayer _oneShotSound;
        [SerializeField] private SoundPlayer _loopSound;
        [SerializeField] private SoundPlayer _bgm;

        private static readonly float[] LoopVolumes = { 1f, 0.5f, 0.2f };
        private int _volumeIndex;
        private bool _isLoopOn;

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.digit1Key.wasPressedThisFrame && _oneShotSound != null)
            {
                _oneShotSound.Play();
            }

            if (keyboard.digit2Key.wasPressedThisFrame && _loopSound != null)
            {
                _isLoopOn = !_isLoopOn;
                if (_isLoopOn) _loopSound.Play();
                else _loopSound.Stop();
            }

            if (keyboard.digit3Key.wasPressedThisFrame && _loopSound != null)
            {
                _volumeIndex = (_volumeIndex + 1) % LoopVolumes.Length;
                _loopSound.Volume = LoopVolumes[_volumeIndex];
            }

            if (keyboard.digit4Key.wasPressedThisFrame && _bgm != null)
            {
                _bgm.Play();
            }

            if (keyboard.digit5Key.wasPressedThisFrame && _bgm != null)
            {
                _bgm.Stop();
            }
        }
    }
}
