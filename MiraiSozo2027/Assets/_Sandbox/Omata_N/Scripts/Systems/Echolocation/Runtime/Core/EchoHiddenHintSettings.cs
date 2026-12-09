using System;
using UnityEngine;

namespace Aura.Echolocation
{
    /// <summary>透明な間だけ出す、ヒントの見え方の設定。照射中・実体化中は出さない。</summary>
    [Serializable]
    public sealed class EchoHiddenHintSettings
    {
        internal const float MinimumScale = 0.1f;
        internal const float MaximumScale = 5;
        internal const float MaximumSpeed = 5;
        private const float DefaultIntensity = 0.5f;
        private const float DefaultRainbow = 0.5f;
        private static readonly Color DefaultColor = new Color(0.6f, 0.9f, 1, 0.6f);

        [SerializeField, Tooltip("透明な間の見え方。完全な透明なら何も描きません。")]
        private EchoHiddenHintMode _mode = EchoHiddenHintMode.None;
        [SerializeField, Tooltip("光やちらつきの色。陽炎では、ふちにうっすら混ぜる色です。アルファは不透明度。")]
        private Color _color = DefaultColor;
        [SerializeField, Range(0, 1), Tooltip("見え方の強さ。0なら何も見えません。")]
        private float _intensity = DefaultIntensity;
        [SerializeField, Range(MinimumScale, MaximumScale), Tooltip("模様の細かさ。大きいほど細かくなります。")]
        private float _scale = 1;
        [SerializeField, Range(0, MaximumSpeed), Tooltip("模様の動く速さ。0なら止まります。")]
        private float _speed = 1;
        [SerializeField, Range(0, 1), Tooltip("陽炎だけで使う。ゆがみのふちを虹色ににじませる強さ。0なら色はにじみません。")]
        private float _rainbow = DefaultRainbow;

        public EchoHiddenHintMode Mode { get => _mode; set => _mode = value; }
        public Color Color { get => _color; set => _color = value; }
        public float Intensity { get => _intensity; set => _intensity = value; }
        public float Scale { get => _scale; set => _scale = value; }
        public float Speed { get => _speed; set => _speed = value; }
        public float Rainbow { get => _rainbow; set => _rainbow = value; }
        /// <summary>何か描く設定か。描かないなら描画処理を丸ごと省く。</summary>
        public bool IsVisible => _mode != EchoHiddenHintMode.None && _intensity > 0;

        public EchoHiddenHintSettings Copy() => (EchoHiddenHintSettings)MemberwiseClone();

        public void Validate()
        {
            _intensity = EchoTagColorRule.FiniteClamp(_intensity, 0, 1, DefaultIntensity);
            _scale = EchoTagColorRule.FiniteClamp(_scale, MinimumScale, MaximumScale, 1);
            _speed = EchoTagColorRule.FiniteClamp(_speed, 0, MaximumSpeed, 1);
            _rainbow = EchoTagColorRule.FiniteClamp(_rainbow, 0, 1, DefaultRainbow);
        }
    }
}
