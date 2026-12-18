using Aura.Entities;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// HP を、容器に入った液体の水位で表示する。HP が減ると水位がなめらかに下がり、液面が揺れる。
    /// 液体は「MS/UI/LiquidFill」シェーダーのマテリアルで描く（液体の色・波など）。液体が入る形は「液体の画像」の Image の画像で決める。
    /// デザイナーの HP の UI（リング＋中身）では、液体の画像に UI_HP_InnerFill を使い、縁はデザインの側で描いてあるので、マテリアルの縁の太さは 0 にする。
    /// リングの HP で色が変わる部分（UI_HP_RingCore）も、液体とは別の色の設定で、残りの HP に合わせて色を変える
    /// </summary>
    public class PlayerLifeLiquidUI : PlayerHudElement
    {
        // 波を進める時間を戻す周期。sin の周期（2π）の整数倍で戻すと、戻した瞬間も波がつながる
        private const float WaveTimeWrapPeriod = Mathf.PI * 2f * 1000f;

        private static readonly int FillId = Shader.PropertyToID("_Fill");
        private static readonly int SloshId = Shader.PropertyToID("_Slosh");
        private static readonly int LiquidColorId = Shader.PropertyToID("_LiquidColor");
        private static readonly int FillBottomId = Shader.PropertyToID("_FillBottom");
        private static readonly int FillTopId = Shader.PropertyToID("_FillTop");
        private static readonly int InsetId = Shader.PropertyToID("_Inset");
        private static readonly int WaveAmplitudeId = Shader.PropertyToID("_WaveAmplitude");
        private static readonly int WaveTimeId = Shader.PropertyToID("_WaveTime");

        [Header("参照")]
        [Tooltip("液体を描く画像（液体が入る形。UI_HP_InnerFill など）。空ならこの GameObject の Image")]
        [SerializeField] private Image _image;

        [Tooltip("液体を描くマテリアル（MS/UI/LiquidFill）。実行中はこれを複製して使うので、元のマテリアルは書き換えない。空なら Image に入っているマテリアル")]
        [SerializeField] private Material _liquidMaterial;

        [Header("水位の範囲")]
        [Tooltip("オンにすると、マテリアルの「水位 0 / 1 の高さ」の代わりに下の値を使う（同じマテリアルで形の違う容器を並べるとき用）\n" +
                 "コンポーネントの右上の︙ →「水位の範囲を画像から合わせる」で、画像の形から自動で入れられる")]
        [SerializeField, FormerlySerializedAs("_overrideFillRange")] private bool _isFillRangeOverridden = false;

        [Tooltip("水位 0（HP が 0）の液体の高さ（UV。画像の下端が 0、上端が 1）")]
        [SerializeField, Range(0f, 1f)] private float _fillBottom = 0.06f;

        [Tooltip("水位 1（HP が満タン）の液体の高さ（UV）")]
        [SerializeField, Range(0f, 1f)] private float _fillTop = 0.7f;

        [Header("HP ごとの水位")]
        [Tooltip("オンにすると、残りの HP の割合ごとの水位（液体の高さ）を下の線で決める。オフなら HP の割合がそのまま水位になる")]
        [SerializeField, FormerlySerializedAs("_useHpFillCurve")] private bool _isUsingHpFillCurve = false;

        [Tooltip("残りの HP の割合ごとの水位。横が HP の割合（左が 0、右が満タン）、縦が水位（0 で空、1 でいっぱい）。\n" +
                 "例: HP が半分でも水位を 7 割にしたい、HP 1 でも少しだけ水を残したい、などに使う")]
        [SerializeField] private AnimationCurve _fillByHp = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [Header("水位の動き")]
        [Tooltip("水位が目標へ近づく速さ。大きいほど速い。0 ならすぐ合わせる")]
        [SerializeField, Min(0f)] private float _fillSharpness = 4f;

        [Tooltip("HP が変わった瞬間に足す、液面の揺れの強さ（UV）")]
        [SerializeField, Range(0f, 0.2f)] private float _sloshOnChange = 0.05f;

        [Tooltip("揺れが収まる速さ。大きいほど早く収まる")]
        [SerializeField, Min(0f)] private float _sloshDecay = 2.5f;

        [Header("波の荒れ具合")]
        [Tooltip("オンにすると、残りの HP の割合で波の荒れ具合（波の上下の大きさ）を変える（マテリアルの「波の高さ」の代わりに下の線の値を使う）")]
        [SerializeField, FormerlySerializedAs("_useHpWaveHeight")] private bool _isUsingHpWaveHeight = false;

        [Tooltip("残りの HP の割合ごとの波の高さ（UV）。横が HP の割合（左が 0、右が満タン）、縦が波の高さ。\n" +
                 "例: HP が減るほど波を高くすると、ピンチのときに液体が荒れて見える。\n" +
                 "満タン・空の近くでは、マテリアルの「満タン・空の近くで波を静める範囲」でさらに小さくなる（0 にすると静めない）")]
        [SerializeField] private AnimationCurve _waveHeightByHp = new AnimationCurve(
            new Keyframe(0f, 0.035f), new Keyframe(1f, 0.012f));

        [Header("波の速さ")]
        [Tooltip("オンにすると、残りの HP の割合で波の動く速さを変える（マテリアルの「波の速さ」の代わりに下の線の値を使う）。\n" +
                 "オフなら、マテリアルの「波の速さ」でずっと同じ速さ")]
        [SerializeField, FormerlySerializedAs("_useHpWaveSpeed")] private bool _isUsingHpWaveSpeed = false;

        [Tooltip("残りの HP の割合ごとの波の速さ。横が HP の割合（左が 0、右が満タン）、縦が速さ（マテリアルの「波の速さ」と同じ単位。0 で止まる）。\n" +
                 "例: HP が減るほど速くすると、ピンチのときに液体がせわしなく揺れる")]
        [SerializeField] private AnimationCurve _waveSpeedByHp = new AnimationCurve(
            new Keyframe(0f, 6f), new Keyframe(1f, 2.5f));

        [Header("液体の色")]
        [Tooltip("オンにすると、残りの HP の割合で液体の色を変える（右が満タン、左が空）")]
        [SerializeField, FormerlySerializedAs("_useHpColor")] private bool _isUsingHpColor = false;

        [Tooltip("残りの HP の割合ごとの液体の色")]
        [SerializeField] private Gradient _hpColor = CreateDefaultGradient();

        [Header("リングの色（液体とは別の色の設定）")]
        [Tooltip("残りの HP で色を変える、リングの画像（UI_HP_RingCore など）。空なら何もしない。白い画像に色を掛けて使う")]
        [SerializeField] private Image _ringCoreImage;

        [Tooltip("残りの HP の割合ごとのリングの色（右が満タン、左が空）")]
        [SerializeField] private Gradient _ringCoreColor = CreateDefaultRingGradient();

        [Header("テスト用")]
        [Tooltip("オンにすると、HP の代わりに下の「テスト用の水位」を使う（プレイヤーがいなくても見た目を確かめられる）")]
        [SerializeField, FormerlySerializedAs("_useTestFill")] private bool _isUsingTestFill = false;

        [Tooltip("テスト用の水位（0〜1）")]
        [SerializeField, Range(0f, 1f)] private float _testFill = 1f;

        private Material _runtimeMaterial;
        private float _targetFill = 1f;
        private float _displayFill = 1f;
        private float _slosh;
        private float _previousTestFill = -1f;
        private float _waveTime;

        private void Awake()
        {
            if (_image == null)
            {
                _image = GetComponent<Image>();
            }
            Material source = _liquidMaterial != null ? _liquidMaterial : (_image != null ? _image.material : null);
            if (_image != null && source != null)
            {
                // 同じマテリアルを使うほかの UI や、マテリアルのアセットそのものを書き換えないよう複製する
                _runtimeMaterial = new Material(source) { name = $"{source.name} (Runtime)" };
                _image.material = _runtimeMaterial;
                if (_isFillRangeOverridden)
                {
                    _runtimeMaterial.SetFloat(FillBottomId, _fillBottom);
                    _runtimeMaterial.SetFloat(FillTopId, _fillTop);
                }
            }
        }

        private void OnDestroy()
        {
            if (_runtimeMaterial != null)
            {
                Destroy(_runtimeMaterial);
            }
        }

        protected override void BindPlayer(Player player)
        {
            player.OnHpChanged += HandleHpChanged;
            _targetFill = GetRatio(player.CurrentHp, player.MaxHp);
            // 出てきたときは、満タンから下がっていく演出にせず、今の水位から始める
            _displayFill = _targetFill;
        }

        protected override void UnbindPlayer(Player player)
        {
            player.OnHpChanged -= HandleHpChanged;
        }

        private void HandleHpChanged(int currentHp, int maxHp)
        {
            SetTarget(GetRatio(currentHp, maxHp));
        }

        private void SetTarget(float fill)
        {
            if (!Mathf.Approximately(fill, _targetFill))
            {
                _slosh += _sloshOnChange;
            }
            _targetFill = fill;
        }

        private static float GetRatio(int currentHp, int maxHp)
        {
            return maxHp > 0 ? Mathf.Clamp01((float)currentHp / maxHp) : 0f;
        }

        private void Update()
        {
            if (_runtimeMaterial == null)
            {
                return;
            }

            if (_isUsingTestFill && !Mathf.Approximately(_testFill, _previousTestFill))
            {
                _previousTestFill = _testFill;
                SetTarget(_testFill);
            }

            // ポーズ中も HUD の演出は止めないよう、時間の流れに左右されない時間で進める
            float deltaTime = Time.unscaledDeltaTime;
            float rate = _fillSharpness <= 0f ? 1f : 1f - Mathf.Exp(-_fillSharpness * deltaTime);
            _displayFill = Mathf.Lerp(_displayFill, _targetFill, rate);
            _slosh = Mathf.Max(0f, _slosh - _slosh * _sloshDecay * deltaTime);

            // _displayFill は HP の割合。水位だけは、線で決めた高さに置きかえて渡す（色や波は HP の割合のまま決める）
            float level = _isUsingHpFillCurve && _fillByHp != null ? Mathf.Clamp01(_fillByHp.Evaluate(_displayFill)) : _displayFill;
            _runtimeMaterial.SetFloat(FillId, level);
            _runtimeMaterial.SetFloat(SloshId, _slosh);
            if (_isUsingHpColor && _hpColor != null)
            {
                _runtimeMaterial.SetColor(LiquidColorId, _hpColor.Evaluate(_displayFill));
            }
            if (_isUsingHpWaveHeight && _waveHeightByHp != null)
            {
                _runtimeMaterial.SetFloat(WaveAmplitudeId, Mathf.Max(0f, _waveHeightByHp.Evaluate(_displayFill)));
            }
            if (_isUsingHpWaveSpeed && _waveSpeedByHp != null)
            {
                // 速さを変えても波が飛ばないよう、毎フレームの進みを足し上げる。大きくなりすぎて精度が落ちないよう、適当な所で戻す
                _waveTime += Mathf.Max(0f, _waveSpeedByHp.Evaluate(_displayFill)) * deltaTime;
                _waveTime = Mathf.Repeat(_waveTime, WaveTimeWrapPeriod);
                _runtimeMaterial.SetFloat(WaveTimeId, _waveTime);
            }
            else
            {
                _runtimeMaterial.SetFloat(WaveTimeId, -1f);
            }
            if (_ringCoreImage != null && _ringCoreColor != null)
            {
                // 水位と同じく、なめらかに動いている割合で色を決め、液体と一緒に少しずつ変わるようにする
                _ringCoreImage.color = _ringCoreColor.Evaluate(_displayFill);
            }
        }

        private static Gradient CreateDefaultRingGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.25f, 0.35f), 0f),
                    new GradientColorKey(new Color(1f, 0.8f, 0.3f), 0.5f),
                    new GradientColorKey(new Color(0.55f, 0.95f, 1f), 1f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        private static Gradient CreateDefaultGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.3f, 0.3f), 0f),
                    new GradientColorKey(new Color(1f, 0.85f, 0.25f), 0.5f),
                    new GradientColorKey(new Color(0.25f, 0.85f, 0.75f), 1f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

#if UNITY_EDITOR
        /// <summary>
        /// 画像の形から、液体が入る所（縁の太さだけ内側）の一番下と一番上を求め、「水位の範囲」に入れる。
        /// HP が 0 で液体が空、満タンでちょうど一番上まで入るようになる。成功したら true
        /// </summary>
        [ContextMenu("水位の範囲を画像から合わせる")]
        public bool FitFillRangeToSprite()
        {
            Image image = _image != null ? _image : GetComponent<Image>();
            Material material = _liquidMaterial != null ? _liquidMaterial : (image != null ? image.material : null);
            Sprite sprite = image != null ? image.sprite : null;
            if (sprite == null || material == null)
            {
                Debug.LogWarning($"[{nameof(PlayerLifeLiquidUI)}] 画像かマテリアルが入っていないので、水位の範囲を合わせられません", this);
                return false;
            }
            float inset = material.HasProperty(InsetId) ? material.GetFloat(InsetId) : 0f;
            if (!LiquidShapeAnalyzer.TryGetInnerRange(sprite, inset, out float bottom, out float top))
            {
                Debug.LogWarning($"[{nameof(PlayerLifeLiquidUI)}] 画像の中に液体が入る所が見つかりません（縁の太さが太すぎるかもしれません）", this);
                return false;
            }
            UnityEditor.Undo.RecordObject(this, "水位の範囲を画像から合わせる");
            _isFillRangeOverridden = true;
            _fillBottom = bottom;
            _fillTop = top;
            UnityEditor.EditorUtility.SetDirty(this);
            return true;
        }

        [ContextMenu("テスト: プレイヤーに 1 ダメージ")]
        private void DebugDamage()
        {
            if (Application.isPlaying && TargetPlayer != null)
            {
                TargetPlayer.TakeDamage(1);
            }
        }
#endif
    }
}
