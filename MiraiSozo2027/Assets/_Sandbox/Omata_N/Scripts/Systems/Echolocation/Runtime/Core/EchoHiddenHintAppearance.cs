using System;
using UnityEngine;

namespace Aura.Echolocation
{
    /// <summary>透明な時のヒントの、1つの見た目（一番濃い時・一番薄い時）。</summary>
    [Serializable]
    public sealed class EchoHiddenHintAppearance
    {
        internal const float MinimumScale = 0.1f;
        internal const float MaximumScale = 5;
        internal const float MaximumSpeed = 5;
        internal const float DefaultIntensity = 0.5f;
        internal const float DefaultRainbow = 0.5f;
        internal static readonly Color DefaultColor = new Color(0.6f, 0.9f, 1, 0.6f);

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

        public Color Color { get => _color; set => _color = value; }
        public float Intensity { get => _intensity; set => _intensity = value; }
        public float Scale { get => _scale; set => _scale = value; }
        public float Speed { get => _speed; set => _speed = value; }
        public float Rainbow { get => _rainbow; set => _rainbow = value; }

        public EchoHiddenHintAppearance Copy() => (EchoHiddenHintAppearance)MemberwiseClone();

        public void Validate()
        {
            _intensity = EchoTagColorRule.FiniteClamp(_intensity, 0, 1, DefaultIntensity);
            _scale = EchoTagColorRule.FiniteClamp(_scale, MinimumScale, MaximumScale, 1);
            _speed = EchoTagColorRule.FiniteClamp(_speed, 0, MaximumSpeed, 1);
            _rainbow = EchoTagColorRule.FiniteClamp(_rainbow, 0, 1, DefaultRainbow);
        }
    }

    /// <summary>距離に合わせて混ぜた後の、描画にそのまま渡す見た目。毎フレーム作るため確保の無い構造体にする。</summary>
    public readonly struct EchoHiddenHintLook
    {
        public Color Color { get; }
        public float Intensity { get; }
        public float Scale { get; }
        public float Speed { get; }
        public float Rainbow { get; }

        public EchoHiddenHintLook(Color color, float intensity, float scale, float speed, float rainbow)
        {
            Color = color;
            Intensity = intensity;
            Scale = scale;
            Speed = speed;
            Rainbow = rainbow;
        }

        /// <summary>tが0ならfrom、1ならtoの見た目。</summary>
        public static EchoHiddenHintLook Lerp(EchoHiddenHintAppearance from, EchoHiddenHintAppearance to, float t) => new EchoHiddenHintLook(
            Color.Lerp(from.Color, to.Color, t),
            Mathf.Lerp(from.Intensity, to.Intensity, t),
            Mathf.Lerp(from.Scale, to.Scale, t),
            Mathf.Lerp(from.Speed, to.Speed, t),
            Mathf.Lerp(from.Rainbow, to.Rainbow, t));

        /// <summary>強さだけをfactor倍にした見た目。色や模様は変えずに薄くする。</summary>
        public EchoHiddenHintLook ScaleIntensity(float factor) => new EchoHiddenHintLook(Color, Intensity * factor, Scale, Speed, Rainbow);
    }
}
