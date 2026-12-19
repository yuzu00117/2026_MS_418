using System.Collections.Generic;
using Aura.Entities;
using Aura.UI.Hud;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Aura.HudFx
{
    /// <summary>
    /// HUD とゲーム画面にグリッチノイズをかける。
    /// ・ダメージを受けた瞬間: HUD に激しいグリッチ＋ゲーム画面にも短く（カメラに強い衝撃が来たイメージ）
    /// ・HP が少ない間: ときどき HUD が「ジジッ」と乱れる（壊れかけのイメージ）
    /// HUD の画像は、乱れている間だけグリッチ用のマテリアルに差し替え、終わったら元に戻す（デザイナーの画像やプレハブは書き換えない）
    /// </summary>
    [DefaultExecutionOrder(-1000)] // 毎フレーム、ほかの部品が動かす前に「ずらした分」を戻すため
    public class HudGlitchController : PlayerHudElement
    {
        /// <summary>グリッチをかける場所</summary>
        public enum GlitchTarget
        {
            [InspectorName("UI だけ")]
            UiOnly,
            [InspectorName("画面全体（UI とゲーム画面）")]
            UiAndScreen,
        }

        private static readonly int StrengthId = Shader.PropertyToID("_HudGlitchStrength");
        private static readonly int SeedId = Shader.PropertyToID("_HudGlitchSeed");
        // ノイズの模様を変える回数の基準。模様の番号をこの範囲で回す（大きな数で sin の精度が落ちないように）
        private const float SeedWrap = 1000f;
        private const float MinVisibleStrength = 0.001f;
        // 位置のずれは横を主にする（縦に大きく揺れると、乱れより揺れに見えるため）
        private const float VerticalJitterRatio = 0.3f;
        // 模様の番号を進める幅。毎回ばらばらの幅で進めて、同じ模様が続けて出ないようにする
        private const float MinSeedStep = 1f;
        private const float MaxSeedStep = 97f;
        // -1〜1 の値を作るための、よく使われる決まった数（値そのものに意味はなく、結果がばらけるように選ばれている）
        private const float HashScaleA = 12.9898f;
        private const float HashScaleB = 78.233f;
        private const float HashAmplitude = 43758.5453f;
        // HUD が見つかっていないときに、名前で探し直す間隔（秒）。毎フレームは探さない
        private const float UiFindInterval = 0.25f;
        private static readonly string[] DefaultJitterTargetNames = { "LifeRing", "Abilities", "CollectiblePopup", "Crosshair" };

        [Header("参照（空なら名前で探す）")]
        [Tooltip("グリッチをかける UI のいちばん上（PF_UICanvas など）。空なら「HUD」という名前の物の Canvas")]
        [SerializeField] private RectTransform _uiRoot;

        [Tooltip("グリッチの間、位置をガタガタずらす物。空なら LifeRing・Abilities・CollectiblePopup・Crosshair を探す")]
        [SerializeField] private RectTransform[] _jitterTargets;

        [Tooltip("HUD 用のグリッチのシェーダー（Omata/UI/HudGlitch）")]
        [SerializeField] private Shader _uiGlitchShader;

        [Tooltip("ゲーム画面用のグリッチのシェーダー（Hidden/Omata/ScreenGlitch）")]
        [SerializeField] private Shader _screenGlitchShader;

        [Header("ダメージを受けた瞬間")]
        [Tooltip("乱れが続く時間（秒）")]
        [SerializeField, Min(0.01f)] private float _hitDuration = 0.45f;

        [Tooltip("HUD の乱れの強さ（0〜1）")]
        [SerializeField, Range(0f, 1f)] private float _hitStrength = 1f;

        [Tooltip("ゲーム画面の乱れの強さ（0〜1）。0 ならゲーム画面は乱さない")]
        [SerializeField, Range(0f, 1f)] private float _hitScreenStrength = 0.6f;

        [Tooltip("位置がずれる最大の幅（Canvas の単位）")]
        [SerializeField, Min(0f)] private float _hitJitter = 18f;

        [Tooltip("時間による乱れの弱まり方。横が経過時間の割合（0 で受けた瞬間、1 で終わり）、縦が強さの割合")]
        [SerializeField] private AnimationCurve _hitFalloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.25f, 0.8f), new Keyframe(1f, 0f));

        [Header("HP が少ない間")]
        [Tooltip("HP がこの値以下（0 より大きい）の間、ときどき乱れる")]
        [SerializeField, Min(1)] private int _lowHpThreshold = 1;

        [Tooltip("次に乱れるまでの間隔（秒）。この範囲からばらばらに選ぶ")]
        [SerializeField] private Vector2 _lowHpInterval = new Vector2(1.2f, 3.5f);

        [Tooltip("1 回の乱れの長さ（秒）。この範囲からばらばらに選ぶ")]
        [SerializeField] private Vector2 _lowHpBurstDuration = new Vector2(0.06f, 0.2f);

        [Tooltip("乱す場所。「画面全体」なら、UI と一緒にゲーム画面も乱す")]
        [SerializeField] private GlitchTarget _lowHpTarget = GlitchTarget.UiOnly;

        [Tooltip("HUD の乱れの強さ（0〜1）")]
        [SerializeField, Range(0f, 1f)] private float _lowHpStrength = 0.45f;

        [Tooltip("「画面全体」のときの、ゲーム画面の乱れの強さ（0〜1）")]
        [SerializeField, Range(0f, 1f)] private float _lowHpScreenStrength = 0.25f;

        [Tooltip("位置がずれる最大の幅（Canvas の単位）")]
        [SerializeField, Min(0f)] private float _lowHpJitter = 5f;

        [Header("ノイズの動き")]
        [Tooltip("ノイズの模様が切り替わる回数（1 秒あたり）。少ないほどカクカクした古い機械っぽい乱れ方になる")]
        [SerializeField, Min(1f)] private float _patternRate = 24f;

        private readonly List<Graphic> _swappedGraphics = new List<Graphic>();
        private readonly List<Vector2> _appliedOffsets = new List<Vector2>();
        private Material _uiGlitchMaterial;
        private Material _screenGlitchMaterial;
        private ScreenGlitchPass _screenPass;

        private Player _player;
        private float _hitElapsed = float.MaxValue;
        private float _nextLowHpBurstTime;
        private float _lowHpBurstEnd;
        private float _seed;
        private float _nextPatternTime;
        private float _uiStrength;
        private float _screenStrength;
        private float _jitter;
        private float _nextUiFindTime;
        // このグリッチの間に、差し替える画像をもう探したか（1 つも無かったときに、毎フレーム探し直さないため）
        private bool _hasSearchedGraphics;
        private bool _isSuppressed;

        private void Awake()
        {
            if (_uiGlitchShader == null)
            {
                _uiGlitchShader = Shader.Find("Omata/UI/HudGlitch");
            }
            if (_screenGlitchShader == null)
            {
                _screenGlitchShader = Shader.Find("Hidden/Omata/ScreenGlitch");
            }
            if (_uiGlitchShader != null)
            {
                _uiGlitchMaterial = new Material(_uiGlitchShader) { name = "HudGlitch (Runtime)" };
            }
            if (_screenGlitchShader != null)
            {
                _screenGlitchMaterial = new Material(_screenGlitchShader) { name = "ScreenGlitch (Runtime)" };
                _screenPass = new ScreenGlitchPass(_screenGlitchMaterial);
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
        }

        protected override void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
            RemoveJitter();
            RestoreGraphics();
            Shader.SetGlobalFloat(StrengthId, 0f);
            base.OnDisable();
        }

        private void OnDestroy()
        {
            if (_uiGlitchMaterial != null)
            {
                Destroy(_uiGlitchMaterial);
            }
            if (_screenGlitchMaterial != null)
            {
                Destroy(_screenGlitchMaterial);
            }
        }

        protected override void BindPlayer(Player player)
        {
            // HUD（PF_UICanvas）は PlayerStart がプレイヤーを出す直前に作るので、シーンの開始時ではなくここで探す
            ResolveReferences();
            _player = player;
            _player.OnDamageTaken += HandleDamageTaken;
            ScheduleNextLowHpBurst();
        }

        protected override void UnbindPlayer(Player player)
        {
            player.OnDamageTaken -= HandleDamageTaken;
            _player = null;
        }

        /// <summary>ダメージを受けたときのグリッチを、今すぐ出す（ほかの演出から呼んでもよい）</summary>
        public void PlayHitGlitch()
        {
            _hitElapsed = 0f;
        }

        /// <summary>
        /// グリッチを止めておくか。開始の演出など、HUD をほかから動かしている間に、揺れが重なって位置がずれないようにする
        /// </summary>
        public void SetSuppressed(bool isSuppressed)
        {
            _isSuppressed = isSuppressed;
        }

        private void HandleDamageTaken(int damage)
        {
            PlayHitGlitch();
        }

        private void Update()
        {
            // ほかの部品がこのフレームの位置を決める前に、前のフレームでずらした分を戻す
            RemoveJitter();

            // プレイヤーが最初からシーンにいると、HUD が作られる前に BindPlayer が来て HUD を見つけられないので、あとから探し直す
            if (_uiRoot == null && _player != null && Time.unscaledTime >= _nextUiFindTime)
            {
                _nextUiFindTime = Time.unscaledTime + UiFindInterval;
                ResolveReferences();
            }

            float deltaTime = Time.unscaledDeltaTime;
            _hitElapsed += deltaTime;

            float hitRatio = _hitElapsed / _hitDuration;
            float hitWeight = hitRatio < 1f ? Mathf.Clamp01(_hitFalloff.Evaluate(hitRatio)) : 0f;
            float lowHpWeight = UpdateLowHpBurst() ? 1f : 0f;
            if (_isSuppressed)
            {
                hitWeight = 0f;
                lowHpWeight = 0f;
            }

            _uiStrength = Mathf.Max(_hitStrength * hitWeight, _lowHpStrength * lowHpWeight);
            float lowHpScreenStrength = _lowHpTarget == GlitchTarget.UiAndScreen ? _lowHpScreenStrength : 0f;
            _screenStrength = Mathf.Max(_hitScreenStrength * hitWeight, lowHpScreenStrength * lowHpWeight);
            _jitter = Mathf.Max(_hitJitter * hitWeight, _lowHpJitter * lowHpWeight);

            // 模様は毎フレームではなく、決まった回数で切り替える（カクカクした乱れ方にするため）
            if (Time.unscaledTime >= _nextPatternTime)
            {
                _seed = Mathf.Repeat(_seed + Random.Range(MinSeedStep, MaxSeedStep), SeedWrap);
                _nextPatternTime = Time.unscaledTime + 1f / _patternRate;
            }

            Shader.SetGlobalFloat(StrengthId, _uiStrength);
            Shader.SetGlobalFloat(SeedId, _seed);

            if (_uiStrength > MinVisibleStrength)
            {
                SwapGraphics();
            }
            else
            {
                RestoreGraphics();
            }
        }

        private void LateUpdate()
        {
            ApplyJitter();
        }

        // HP が少ない間の「ジジッ」。乱れている最中なら true
        private bool UpdateLowHpBurst()
        {
            bool isLowHp = _player != null && !_player.IsDead && _player.CurrentHp > 0 && _player.CurrentHp <= _lowHpThreshold;
            if (!isLowHp)
            {
                ScheduleNextLowHpBurst();
                return false;
            }
            float now = Time.unscaledTime;
            if (now >= _nextLowHpBurstTime)
            {
                _lowHpBurstEnd = now + Random.Range(_lowHpBurstDuration.x, _lowHpBurstDuration.y);
                _nextLowHpBurstTime = _lowHpBurstEnd + Random.Range(_lowHpInterval.x, _lowHpInterval.y);
            }
            return now < _lowHpBurstEnd;
        }

        private void ScheduleNextLowHpBurst()
        {
            _nextLowHpBurstTime = Time.unscaledTime + Random.Range(_lowHpInterval.x, _lowHpInterval.y);
            _lowHpBurstEnd = 0f;
        }

        //============================================================
        // HUD の画像の差し替え
        //============================================================

        // 乱れている間だけ、普通の UI の見た目の画像をグリッチ用のマテリアルにする。
        // HP の液体など、自分のマテリアルを持っている画像はそのままにする（そちらは位置のずれだけで乱れて見せる）
        private void SwapGraphics()
        {
            if (_hasSearchedGraphics || _uiGlitchMaterial == null || _uiRoot == null)
            {
                return;
            }
            _hasSearchedGraphics = true;
            foreach (Graphic graphic in _uiRoot.GetComponentsInChildren<Graphic>(true))
            {
                bool isPlainImage = graphic is Image || graphic is RawImage;
                if (isPlainImage && graphic.material == graphic.defaultMaterial)
                {
                    graphic.material = _uiGlitchMaterial;
                    _swappedGraphics.Add(graphic);
                }
            }
        }

        private void RestoreGraphics()
        {
            foreach (Graphic graphic in _swappedGraphics)
            {
                if (graphic != null)
                {
                    graphic.material = null;
                }
            }
            _swappedGraphics.Clear();
            _hasSearchedGraphics = false;
        }

        //============================================================
        // 位置のずれ
        //============================================================

        private void ApplyJitter()
        {
            _appliedOffsets.Clear();
            if (_jitterTargets == null)
            {
                return;
            }
            // 模様と同じ番号から決めるので、模様が切り替わるまでは同じずれ方のまま止まる
            for (int i = 0; i < _jitterTargets.Length; i++)
            {
                RectTransform target = _jitterTargets[i];
                Vector2 offset = Vector2.zero;
                if (target != null && _jitter > 0f)
                {
                    offset = new Vector2(GetSignedHash(_seed, i * 2f) * _jitter,
                        GetSignedHash(_seed, i * 2f + 1f) * _jitter * VerticalJitterRatio);
                    target.anchoredPosition += offset;
                }
                _appliedOffsets.Add(offset);
            }
        }

        // 2 つの数から、-1〜1 の決まった値を作る（毎フレーム乱数の箱を作らずに済むように）
        private static float GetSignedHash(float a, float b)
        {
            float value = Mathf.Sin(a * HashScaleA + b * HashScaleB) * HashAmplitude;
            return (value - Mathf.Floor(value)) * 2f - 1f;
        }

        private void RemoveJitter()
        {
            if (_jitterTargets == null)
            {
                return;
            }
            for (int i = 0; i < _appliedOffsets.Count && i < _jitterTargets.Length; i++)
            {
                if (_jitterTargets[i] != null)
                {
                    _jitterTargets[i].anchoredPosition -= _appliedOffsets[i];
                }
            }
            _appliedOffsets.Clear();
        }

        //============================================================
        // ゲーム画面
        //============================================================

        private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (_screenPass == null || _screenStrength <= MinVisibleStrength)
            {
                return;
            }
            // カメラはプレイヤーと一緒にあとから作られたり、演出用のカメラに切り替わったりするので、
            // 決まった 1 台ではなく「ゲームを映している、重ね用でないカメラ」なら全部にかける
            if (camera.cameraType != CameraType.Game)
            {
                return;
            }
            UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
            if (cameraData == null || cameraData.renderType != CameraRenderType.Base || cameraData.scriptableRenderer == null)
            {
                return;
            }
            _screenPass.Setup(_screenStrength, _seed);
            cameraData.scriptableRenderer.EnqueuePass(_screenPass);
        }

        //============================================================
        // 参照
        //============================================================

        private void ResolveReferences()
        {
            if (_uiRoot != null)
            {
                return;
            }
            // 前の HUD が消えて作り直された（プレイヤーが出直した）ときは、ずらす物も探し直す
            RemoveJitter();
            RestoreGraphics();
            if (_jitterTargets != null && _jitterTargets.Length > 0 && _jitterTargets[0] == null)
            {
                _jitterTargets = null;
            }
            Transform hud = HudFxUtility.FindInScene("HUD");
            if (hud != null)
            {
                Canvas canvas = hud.GetComponentInParent<Canvas>();
                _uiRoot = canvas != null ? (RectTransform)canvas.rootCanvas.transform : (RectTransform)hud;
            }
            if ((_jitterTargets == null || _jitterTargets.Length == 0) && _uiRoot != null)
            {
                var targets = new List<RectTransform>();
                foreach (string name in DefaultJitterTargetNames)
                {
                    if (HudFxUtility.FindDeep(_uiRoot, name) is RectTransform found)
                    {
                        targets.Add(found);
                    }
                }
                _jitterTargets = targets.ToArray();
            }
        }

#if UNITY_EDITOR
        [ContextMenu("テスト: ダメージのグリッチを出す")]
        private void DebugPlayHitGlitch()
        {
            PlayHitGlitch();
        }
#endif
    }
}
