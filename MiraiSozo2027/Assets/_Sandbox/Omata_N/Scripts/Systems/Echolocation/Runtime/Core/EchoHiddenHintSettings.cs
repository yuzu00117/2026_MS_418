using System;
using UnityEngine;

namespace Aura.Echolocation
{
    /// <summary>透明な間に出す、ヒントの見え方の設定。照射中（実体化に移る途中）にも出せる。実体化中は出さない。</summary>
    [Serializable]
    public sealed class EchoHiddenHintSettings : ISerializationCallbackReceiver
    {
        private const float DefaultFullDistance = 3;
        private const float DefaultFadeStartDistance = 15;
        private const float MaximumDistance = 10000;
        // 旧項目が「移し終えた／元から無い」ことを表す値。強さは0未満にならないため、本物の値と区別できる。
        private const float MigratedLegacyIntensity = -1;

        [SerializeField, Tooltip("透明な間の見え方。完全な透明なら何も描きません。")]
        private EchoHiddenHintMode _mode = EchoHiddenHintMode.None;
        [SerializeField, Tooltip("一番濃い時の見た目。距離で変えないときは、いつもこの見た目です。")]
        private EchoHiddenHintAppearance _near = new EchoHiddenHintAppearance();
        [SerializeField, Tooltip("プレイヤーとの距離で、一番薄い時から一番濃い時へなめらかに変えます。")]
        private bool _isDistanceFadeEnabled;
        [SerializeField, Min(0), Tooltip("プレイヤーがこの距離（メートル）まで近づくと、一番濃い時の見た目になります。")]
        private float _fullDistance = DefaultFullDistance;
        [SerializeField, Min(0), Tooltip("プレイヤーがこの距離（メートル）より近づくと、変化が始まります。これより遠い間は一番薄い時の見た目です。")]
        private float _fadeStartDistance = DefaultFadeStartDistance;
        [SerializeField, Tooltip("横は近づき具合（0=変化が始まる距離、1=一番濃くなる距離）、縦は一番濃い時の見た目の混ぜ具合（0=一番薄い時、1=一番濃い時）。")]
        private AnimationCurve _curve = AnimationCurve.Linear(0, 0, 1, 1);
        [SerializeField, Tooltip("一番薄い時の見た目。")]
        private EchoHiddenHintAppearance _far = new EchoHiddenHintAppearance { Intensity = 0 };
        [SerializeField, Tooltip("照射中（実体化に移る途中）にも、透明な間の見え方を重ねて出します。")]
        private bool _isShownWhileIrradiated;
        [SerializeField, Tooltip("実体化に近づくほど見え方を薄くし、実体化した時にちょうど消えるようにします。オフなら、実体化するまで同じ濃さで出します。")]
        private bool _isFadedTowardMaterialization = true;

        // 距離で変える前は、見た目を直接持っていた。読み込んだときに一番濃い時へ移し、以後は使わない。
        [SerializeField, HideInInspector] private Color _color = EchoHiddenHintAppearance.DefaultColor;
        [SerializeField, HideInInspector] private float _intensity = MigratedLegacyIntensity;
        [SerializeField, HideInInspector] private float _scale = 1;
        [SerializeField, HideInInspector] private float _speed = 1;
        [SerializeField, HideInInspector] private float _rainbow = EchoHiddenHintAppearance.DefaultRainbow;

        public EchoHiddenHintMode Mode { get => _mode; set => _mode = value; }
        /// <summary>一番濃い時の見た目。距離で変えないときは、いつもこの見た目。</summary>
        public EchoHiddenHintAppearance Near => _near ??= new EchoHiddenHintAppearance();
        /// <summary>一番薄い時の見た目。</summary>
        public EchoHiddenHintAppearance Far => _far ??= new EchoHiddenHintAppearance { Intensity = 0 };
        public bool IsDistanceFadeEnabled { get => _isDistanceFadeEnabled; set => _isDistanceFadeEnabled = value; }
        public float FullDistance { get => _fullDistance; set => _fullDistance = value; }
        public float FadeStartDistance { get => _fadeStartDistance; set => _fadeStartDistance = value; }
        public AnimationCurve Curve { get => _curve; set => _curve = value; }
        /// <summary>照射中（実体化に移る途中）にも出すか。</summary>
        public bool IsShownWhileIrradiated { get => _isShownWhileIrradiated; set => _isShownWhileIrradiated = value; }
        /// <summary>照射中に出すとき、実体化に近づくほど薄くするか。</summary>
        public bool IsFadedTowardMaterialization { get => _isFadedTowardMaterialization; set => _isFadedTowardMaterialization = value; }

        /// <summary>何か描く設定か。どの距離でも見えないなら、描画処理を丸ごと省く。</summary>
        public bool IsVisible => _mode != EchoHiddenHintMode.None && (Near.Intensity > 0 || (_isDistanceFadeEnabled && Far.Intensity > 0));

        /// <summary>プレイヤーとの距離での、一番濃い時の見た目の混ぜ具合（0=一番薄い時、1=一番濃い時）。</summary>
        public float GetWeight(float distance)
        {
            if (!_isDistanceFadeEnabled) return 1;
            // 2つの距離が逆や同じでも、一番濃くなる距離を境に切り替わるようにして、0で割らないようにする。
            float progress = _fadeStartDistance <= _fullDistance
                ? distance <= _fullDistance ? 1 : 0
                : Mathf.InverseLerp(_fadeStartDistance, _fullDistance, distance);
            // カーブが空のときは、何もしない（直線）のと同じに扱う。
            float weight = _curve != null && _curve.length > 0 ? _curve.Evaluate(progress) : progress;
            return EchoTagColorRule.FiniteClamp(weight, 0, 1, progress);
        }

        /// <summary>プレイヤーとの距離での見た目。</summary>
        public EchoHiddenHintLook GetLook(float distance) => EchoHiddenHintLook.Lerp(Far, Near, GetWeight(distance));

        /// <summary>実体化の状態と進み具合（0～1）での濃さの倍率。0なら出さない。</summary>
        public float GetMaterializationWeight(EchoMaterializationState state, float progress)
        {
            if (state == EchoMaterializationState.Materialized) return 0;
            if (!_isShownWhileIrradiated) return state == EchoMaterializationState.Transparent ? 1 : 0;
            if (!_isFadedTowardMaterialization) return 1;
            // 照射をやめて進み具合が戻っていく間（透明に戻った後も）も同じ式にして、状態が変わる瞬間に濃さが跳ねないようにする。
            return 1 - EchoTagColorRule.FiniteClamp(progress, 0, 1, 0);
        }

        /// <summary>一番濃い時の見た目を、一番薄い時へ写す。</summary>
        public void CopyNearToFar() => _far = Near.Copy();

        public EchoHiddenHintSettings Copy()
        {
            var copy = (EchoHiddenHintSettings)MemberwiseClone();
            copy._near = Near.Copy();
            copy._far = Far.Copy();
            // カーブは参照型のため、写した先で変えても元が変わらないよう、キーごと写す。
            copy._curve = _curve != null ? new AnimationCurve(_curve.keys) : null;
            return copy;
        }

        public void Validate()
        {
            Near.Validate();
            Far.Validate();
            _fullDistance = EchoTagColorRule.FiniteClamp(_fullDistance, 0, MaximumDistance, DefaultFullDistance);
            _fadeStartDistance = EchoTagColorRule.FiniteClamp(_fadeStartDistance, 0, MaximumDistance, DefaultFadeStartDistance);
        }

        void ISerializationCallbackReceiver.OnBeforeSerialize() { }

        void ISerializationCallbackReceiver.OnAfterDeserialize() => MigrateLegacyAppearance();

        /// <summary>距離で変える前の見た目を、一番濃い時へ移す。距離で変えるのはオフのままなので、見え方は変わらない。</summary>
        public void MigrateLegacyAppearance()
        {
            if (_intensity < 0) return;
            var near = Near;
            near.Color = _color;
            near.Intensity = _intensity;
            near.Scale = _scale;
            near.Speed = _speed;
            near.Rainbow = _rainbow;
            _intensity = MigratedLegacyIntensity;
        }
    }
}
