using System;
using System.Collections;
using System.Collections.Generic;
using Aura.Core;
using Aura.Sound;
using Aura.UI.Options;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Aura.HudFx
{
    /// <summary>
    /// シーンが始まったときの「ロボットの電源が入っていく」演出。
    /// ① 真っ暗な画面の中央に、HP の容器の形だけが電源のアイコンのように点く
    /// ② HP のリングが点き、左上のいつもの位置へ動く
    /// ③ 水位が空から今の HP まで上がる
    /// ④ アイコンは画面を縦に 4 等分する 3 本の線の上に大きく出る。HP から六角形のパネルでできた音波の輪が画面の外まで広がり続け、
    ///    輪が通り過ぎたアイコンから順に共鳴して点き、点いたらいつもの位置・大きさへ戻る
    /// ⑤ 六角形のパネルが中央から外へ順に開いて、視界が広がる
    /// ⑥ 中央のクロスヘアが点く
    /// ⑦ 動けるようになる
    /// 試しの演出なので、プレハブは書き換えず、今の HUD（PF_UICanvas）の部品を名前で探して動かす
    /// </summary>
    // アイコンの大きさは AbilityHudUI が毎フレーム Update で決める。共鳴でふくらませた分を、その前に外しておくため先に動かす
    [DefaultExecutionOrder(-100)]
    public class HudBootSequence : MonoBehaviour
    {
        /// <summary>BGM を鳴らし始めるとき</summary>
        public enum BgmStartTiming
        {
            [InspectorName("演出に関係なく、いつもどおり鳴らす")]
            Unchanged,
            [InspectorName("⑤ 視界が開き始めたら")]
            RevealStarted,
            [InspectorName("⑤ 視界が開ききったら")]
            RevealFinished,
            [InspectorName("⑦ 動けるようになったら")]
            Finished,
        }

        private static readonly int FillId = Shader.PropertyToID("_Fill");
        private static readonly int EmptyColorId = Shader.PropertyToID("_EmptyColor");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int CellSizeId = Shader.PropertyToID("_CellSize");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int WaveCenterId = Shader.PropertyToID("_WaveCenter");
        private static readonly int WaveRadiusId = Shader.PropertyToID("_WaveRadius");
        private static readonly int WaveWidthId = Shader.PropertyToID("_WaveWidth");
        private static readonly int WaveColorId = Shader.PropertyToID("_WaveColor");

        // HP の液体のマテリアルは PlayerLifeLiquidUI が実行中に複製して名前の最後に付ける。
        // 複製でない（元のアセットの）マテリアルを書き換えると、プレイをやめても戻らないので、複製のときだけ触る
        private const string RuntimeMaterialSuffix = "(Runtime)";
        private const float FlickerOffAlpha = 0.08f;
        private const int OverlaySortingOffset = -1;
        // アイコンの小さな輪の尾の長さ（輪の半径に対する割合）
        private const float IconWaveWidthRatio = 0.6f;
        // 大きさの倍率は直径に対して決めているので、輪の半径にするときに掛ける
        private const float RadiusPerDiameter = 0.5f;
        // HUD を名前で探し直す間隔（秒）。ふつうはプレイヤーが出たときの通知で見つかるので、探すのは念のためで、毎フレームは探さない
        private const float HudFindInterval = 0.25f;

        [Header("参照（空なら名前で探す）")]
        [Tooltip("HUD のいちばん上（「HUD」）")]
        [SerializeField] private RectTransform _hudRoot;

        [Tooltip("HP のリング（「LifeRing」）")]
        [SerializeField] private RectTransform _lifeRing;

        [Tooltip("HP の液体の画像（「InnerFill」）")]
        [SerializeField] private Image _lifeFill;

        [Tooltip("HP のリングの、液体以外の画像（「InnerBack」「RingBack」「RingCore」）")]
        [SerializeField] private RectTransform[] _lifeLayers;

        [Tooltip("アビリティのアイコン。並べた順に、画面を縦に 4 等分する線の上へ左から出る（空なら「Icon_Echolocation」「Icon_Beam」「Icon_Kinesis」の順）")]
        [SerializeField] private RectTransform[] _abilityIcons;

        [Tooltip("中央のクロスヘア（「Crosshair」）")]
        [SerializeField] private RectTransform _crosshair;

        [Tooltip("視界を開くシェーダー（Omata/UI/BootReveal）")]
        [SerializeField] private Shader _revealShader;

        [Tooltip("音波の輪を六角形のパネルで描くシェーダー（Omata/UI/HexWave）")]
        [SerializeField] private Shader _waveShader;

        [Header("再生")]
        [Tooltip("オンなら、シーンが始まったらすぐ再生する")]
        [SerializeField] private bool _isPlayingOnStart = true;

        [Tooltip("オンなら、演出の間はプレイヤーを動かせないようにし、ポーズもできないようにする")]
        [SerializeField] private bool _isLockingPlayer = true;

        [Tooltip("HUD（PF_UICanvas）が出てくるのを待つ最長の時間（秒）。過ぎても出てこなければ、演出をやめて画面を明るくする")]
        [SerializeField, Min(0f)] private float _hudWaitTimeout = 5f;

        [Tooltip("真っ暗になってから ① が始まるまでの時間（秒）")]
        [SerializeField, Min(0f)] private float _startDelay = 0.5f;

        [Header("① 電源が入る")]
        [Tooltip("容器の形が点くまでの時間（秒）。この間にチカチカする")]
        [SerializeField, Min(0.01f)] private float _powerOnDuration = 0.6f;

        [Tooltip("チカチカする回数")]
        [SerializeField, Min(0)] private int _powerOnFlickerCount = 3;

        [Tooltip("中央に出すときの大きさ（いつもの大きさに対する倍率）")]
        [SerializeField, Min(0.1f)] private float _centerScale = 1.8f;

        [Tooltip("容器の形を光らせる色（液体の空の部分の色として出す）")]
        [SerializeField] private Color _silhouetteColor = new Color(0.35f, 0.95f, 1f, 0.9f);

        [Header("② HP のリング")]
        [Tooltip("リングが点くまでの時間（秒）。この間にチカチカする")]
        [SerializeField, Min(0.01f)] private float _ringOnDuration = 0.35f;

        [Tooltip("リングが点いてから動き出すまでの時間（秒）")]
        [SerializeField, Min(0f)] private float _holdBeforeMove = 0.2f;

        [Tooltip("いつもの位置まで動く時間（秒）")]
        [SerializeField, Min(0.01f)] private float _moveDuration = 0.7f;

        [Header("③ 水位")]
        [Tooltip("空から今の HP の水位まで上がる時間（秒）")]
        [SerializeField, Min(0.01f)] private float _fillDuration = 1f;

        [Header("④ アイコン")]
        [Tooltip("HP から広がる音波の輪が 1 秒に広がる距離（画面の高さの何倍）。輪は画面の外に出るまで広がり続け、通り過ぎたアイコンから点く")]
        [SerializeField, Min(0.01f)] private float _mainWaveSpeed = 1.4f;

        [Tooltip("HP から広がる音波の輪の尾の長さ（画面の高さに対する割合）")]
        [SerializeField, Min(0f)] private float _mainWaveWidth = 0.25f;

        [Tooltip("アイコンが点くまでの時間（秒）。この間にチカチカする")]
        [SerializeField, Min(0.01f)] private float _iconOnDuration = 0.3f;

        [Tooltip("アイコンがチカチカする回数")]
        [SerializeField, Min(0)] private int _iconFlickerCount = 2;

        [Tooltip("アイコンが点くときに出る小さな輪の大きさ（アイコンの大きさに対する倍率）")]
        [SerializeField, Min(0f)] private float _iconRippleScale = 2.2f;

        [Tooltip("アイコンの小さな輪が広がりきる時間（秒）")]
        [SerializeField, Min(0.01f)] private float _iconRippleDuration = 0.45f;

        [Tooltip("共鳴するときに、アイコンがいちばん大きくなる倍率")]
        [SerializeField, Min(1f)] private float _iconResonanceScale = 1.25f;

        [Tooltip("点くときのアイコンの大きさ（いつもの大きさに対する倍率）。アイコンは画面を縦に 4 等分する 3 本の線の上に、並べた順に左から出る")]
        [SerializeField, Min(0.1f)] private float _iconStageScale = 2.5f;

        [Tooltip("点くときのアイコンの高さ（画面の下が 0、上が 1）")]
        [SerializeField, Range(0f, 1f)] private float _iconStageHeight = 0.5f;

        [Tooltip("アイコンが点いてから、いつもの位置へ動き出すまでの時間（秒）")]
        [SerializeField, Min(0f)] private float _iconHoldDuration = 0.25f;

        [Tooltip("アイコンがいつもの位置・大きさへ戻る時間（秒）")]
        [SerializeField, Min(0.01f)] private float _iconReturnDuration = 0.5f;

        [Tooltip("音波の輪の色")]
        [SerializeField] private Color _rippleColor = new Color(0.35f, 0.95f, 1f, 0.8f);

        [Header("⑤ 視界")]
        [Tooltip("視界が開ききる時間（秒）")]
        [SerializeField, Min(0.01f)] private float _revealDuration = 2.2f;

        [Tooltip("六角形のパネルの大きさ（画面のピクセル）。④ の音波の輪（HP から広がる輪、アイコンから出る輪）も同じ大きさにして、模様をそろえる")]
        [SerializeField, Min(4f)] private float _revealCellSize = 56f;

        [Tooltip("パネルが開くときに光る縁の色")]
        [SerializeField] private Color _revealEdgeColor = new Color(0.35f, 0.95f, 1f, 1f);

        [Header("⑥ クロスヘア")]
        [Tooltip("クロスヘアが点くまでの時間（秒）")]
        [SerializeField, Min(0.01f)] private float _crosshairDuration = 0.35f;

        [Tooltip("点き始めの大きさ（いつもの大きさに対する倍率）。小さくなりながら点く")]
        [SerializeField, Min(0.1f)] private float _crosshairStartScale = 1.6f;

        [Header("BGM")]
        [Tooltip("BGM を鳴らし始めるとき。それまでは BGM を止めておき、そのときに曲の頭から鳴らす（フェードインは BGM の SoundPlayer の設定のまま）")]
        [SerializeField] private BgmStartTiming _bgmStartTiming = BgmStartTiming.RevealStarted;

        [Tooltip("待たせる BGM。ここに入れた物は、演出の後に必ず鳴らす。空なら、このシーンにある「分類が BGM」の SoundPlayer のうち、シーンの開始で鳴り始めた物だけを待たせる")]
        [SerializeField] private SoundPlayer[] _bgmPlayers;

        [Tooltip("演出の間は止めておくグリッチ。空なら同じ GameObject から探す")]
        [SerializeField] private HudGlitchController _glitchController;

        [Header("音などを付ける場所")]
        [Tooltip("① で容器の形が点き始めたとき")]
        [SerializeField] private UnityEvent _onPowerOn;

        [Tooltip("④ でアイコンが 1 つ点き始めるたび")]
        [SerializeField] private UnityEvent _onIconLit;

        [Tooltip("⑤ で視界が開き始めたとき")]
        [SerializeField] private UnityEvent _onRevealStarted;

        [Tooltip("⑦ で動けるようになったとき")]
        [SerializeField] private UnityEvent _onFinished;

        private CanvasGroup[] _lifeLayerGroups;
        private CanvasGroup[] _iconGroups;
        private CanvasGroup _crosshairGroup;
        // アイコンの位置と大きさは AbilityHudUI が毎フレーム決めるので、その上に演出の分だけを重ねる。
        // _iconSwells は共鳴でふくらませる倍率（1 でそのまま）、_iconReturnRatios は線の上（0）からいつもの所（1）へ戻った割合
        private float[] _iconSwells;
        private float[] _iconReturnRatios;
        private Vector3[] _iconNaturalPositions;
        private Vector3[] _iconNaturalScales;
        private bool[] _isIconOverrideApplied;
        private int _returningIconCount;
        // 音波の輪は、マテリアルと、それを貼った板を同じ番号で持つ。板は HUD の子なので HUD と一緒に先に消えることがあり、
        // そのときもマテリアルは自分で消さないと残ってしまうため、板とは別に持っておく
        private readonly List<Material> _activeWaveMaterials = new List<Material>();
        private readonly List<Image> _activeWaveImages = new List<Image>();
        private Canvas _overlayCanvas;
        private Material _revealMaterial;
        private Material _liquidMaterial;

        private bool _isPlaying;
        private bool _isPauseBlocked;
        private bool _isInputLocked;
        private bool _isCheckingHeldBgm;
        private Vector3 _crosshairHomeScale;
        private bool _hasCrosshairHome;
        private bool _isFillOverridden;
        private float _fillOverrideRatio;
        private bool _isEmptyColorOverridden;
        private Color _emptyColorOverride;
        private Color _originalEmptyColor;
        private bool _hasOriginalEmptyColor;
        private bool _hasRingHome;
        private readonly List<SoundPlayer> _heldBgmPlayers = new List<SoundPlayer>();
        private readonly List<float> _heldBgmVolumes = new List<float>();
        private readonly List<AudioSource> _heldBgmSources = new List<AudioSource>();
        // 演出を始めた時点で鳴っていたか（鳴っていた物は、シーン開始で鳴らない設定でも待たせて、後で鳴らし直す）
        private readonly List<bool> _wasHeldBgmPlaying = new List<bool>();
        private Vector3 _ringHomeCenter;
        private Vector3 _ringHomeScale;
        private Vector3 _screenCenter;
        private bool _isHudPrepared;

        private void Awake()
        {
            if (_glitchController == null)
            {
                _glitchController = GetComponent<HudGlitchController>();
            }
        }

        private void Start()
        {
            if (_isPlayingOnStart)
            {
                Play();
            }
        }

        private void OnEnable()
        {
            GameManager.OnPlayerSpawned += HandlePlayerSpawned;
        }

        private void OnDisable()
        {
            GameManager.OnPlayerSpawned -= HandlePlayerSpawned;
            // 音波の輪は演出が終わった後も画面の外まで広がっていることがあるので、再生中でなくても片付ける
            StopAllCoroutines();
            DestroyWaves();
            if (_isPlaying)
            {
                // 途中で止められても、HUD を見えない・動けないままにしない
                Finish();
            }
        }

        /// <summary>演出を始める。再生中なら何もしない</summary>
        public void Play()
        {
            if (_isPlaying)
            {
                return;
            }
            StartCoroutine(PlaySequence());
        }

        // HUD は PlayerStart がプレイヤーを出す直前に作る。同じフレームのうちに隠して、一瞬見えてしまうのを防ぐ
        private void HandlePlayerSpawned(Aura.Entities.Player player)
        {
            if (_isPlaying)
            {
                TryPrepareHud();
            }
        }

        private void Update()
        {
            // 前のフレームに重ねた分を外し、AbilityHudUI が本来の位置と大きさから計算できるようにする
            RemoveIconOverride();
            if (_isCheckingHeldBgm)
            {
                SortOutHeldBgm();
            }
            // プレイヤーが出てきたときに操作が有効にされるので、演出の間は毎フレーム止め直す
            if (_isInputLocked && GameManager.Actions != null && GameManager.Actions.Player.enabled)
            {
                GameManager.Actions.Player.Disable();
            }
        }

        private void LateUpdate()
        {
            ApplyIconOverride();
            if (!_isPlaying)
            {
                return;
            }
            // PlayerLifeLiquidUI が Update で決めた水位を、演出の間だけ上書きする
            Material material = GetLiquidMaterial();
            if (material == null)
            {
                return;
            }
            if (!_hasOriginalEmptyColor)
            {
                _originalEmptyColor = material.GetColor(EmptyColorId);
                _hasOriginalEmptyColor = true;
            }
            if (_isFillOverridden)
            {
                // ここで読める値は、このフレームに PlayerLifeLiquidUI が決めた「今の HP の水位」
                float hpLevel = material.GetFloat(FillId);
                material.SetFloat(FillId, hpLevel * _fillOverrideRatio);
            }
            if (_isEmptyColorOverridden)
            {
                material.SetColor(EmptyColorId, _emptyColorOverride);
            }
        }

        private IEnumerator PlaySequence()
        {
            _isPlaying = true;
            _isHudPrepared = false;
            // 演出の間は HUD を動かしているので、グリッチの揺れが重なって位置がずれないように止めておく
            if (_glitchController != null)
            {
                _glitchController.SetSuppressed(true);
            }
            BeginLock();
            HoldBgm();
            // HUD より先に真っ暗にしておく（シーンの景色が一瞬見えないように）
            CreateOverlay();

            // HUD が出てくるまで待つ
            float waitEnd = Time.unscaledTime + _hudWaitTimeout;
            float nextFindTime = Time.unscaledTime;
            while (!_isHudPrepared)
            {
                if (Time.unscaledTime >= nextFindTime)
                {
                    TryPrepareHud();
                    nextFindTime = Time.unscaledTime + HudFindInterval;
                    if (_isHudPrepared)
                    {
                        break;
                    }
                }
                if (Time.unscaledTime >= waitEnd)
                {
                    Debug.LogWarning("[HudBootSequence] HUD（LifeRing）が見つからないので、開始の演出をやめます", this);
                    Finish();
                    yield break;
                }
                yield return null;
            }
            Vector3 homeScale = _ringHomeScale;
            Vector3 homeCenter = _ringHomeCenter;
            Vector3 screenCenter = _screenCenter;

            yield return WaitUnscaled(_startDelay);

            // ① 容器の形だけが、電源のアイコンのように点く
            _onPowerOn?.Invoke();
            yield return Flicker(alpha => _emptyColorOverride = MultiplyAlpha(_silhouetteColor, alpha), _powerOnDuration, _powerOnFlickerCount);

            // ② リングが点いてから、いつもの位置へ動く
            yield return Flicker(alpha => SetAlpha(_lifeLayerGroups, alpha), _ringOnDuration, _powerOnFlickerCount);
            yield return WaitUnscaled(_holdBeforeMove);
            yield return Animate(_moveDuration, t =>
            {
                float eased = EaseInOut(t);
                PlaceRing(Vector3.LerpUnclamped(screenCenter, homeCenter, eased), Vector3.LerpUnclamped(homeScale * _centerScale, homeScale, eased));
            });

            // ③ 水位が空から今の HP まで上がり、光っていた空の部分はいつもの色に戻る
            Color emptyColor = _hasOriginalEmptyColor ? _originalEmptyColor : Color.clear;
            yield return Animate(_fillDuration, t =>
            {
                float eased = EaseOut(t);
                _fillOverrideRatio = eased;
                _emptyColorOverride = Color.Lerp(_silhouetteColor, emptyColor, eased);
            });
            _isFillOverridden = false;
            _isEmptyColorOverridden = false;

            // ④ HP から音波の輪が画面の外まで広がり続け、輪が通り過ぎたアイコンから順に共鳴して点く。
            // 輪の半径は時間だけで決まるので、輪を描く処理とは別に、ここでも同じ式で半径を求めて通り過ぎたかを見る
            Vector2 waveCenter = ToScreenPixel(GetRingCenter());
            float waveStartTime = Time.unscaledTime;
            StartCoroutine(PlayMainWave(waveCenter));
            var isLit = new bool[_abilityIcons.Length];
            int unlitCount = 0;
            foreach (RectTransform icon in _abilityIcons)
            {
                if (icon != null)
                {
                    unlitCount++;
                }
            }
            while (unlitCount > 0)
            {
                float radius = GetMainWaveRadius(Time.unscaledTime - waveStartTime);
                for (int i = 0; i < _abilityIcons.Length; i++)
                {
                    RectTransform icon = _abilityIcons[i];
                    if (isLit[i])
                    {
                        continue;
                    }
                    if (icon == null)
                    {
                        // 途中で消えたアイコンは待たない（待ち続けると演出が終わらず、動けないままになる）
                        isLit[i] = true;
                        unlitCount--;
                        continue;
                    }
                    if (radius < Vector2.Distance(waveCenter, GetIconStageCenter(i)))
                    {
                        continue;
                    }
                    isLit[i] = true;
                    unlitCount--;
                    ResonateIcon(i);
                }
                yield return null;
            }
            // 全部のアイコンがいつもの位置へ戻りきるまで待つ
            while (_returningIconCount > 0)
            {
                yield return null;
            }

            // ⑤ 視界が中央から開く
            _onRevealStarted?.Invoke();
            StartBgmIf(BgmStartTiming.RevealStarted);
            yield return Animate(_revealDuration, t =>
            {
                if (_revealMaterial != null)
                {
                    _revealMaterial.SetFloat(ProgressId, t);
                }
            });
            DestroyOverlay();
            StartBgmIf(BgmStartTiming.RevealFinished);

            // ⑥ クロスヘアが小さくなりながら点く
            if (_crosshair != null && _hasCrosshairHome)
            {
                Vector3 crosshairScale = _crosshairHomeScale;
                StartCoroutine(Flicker(alpha => SetAlpha(_crosshairGroup, alpha), _crosshairDuration, 1));
                yield return Animate(_crosshairDuration, t =>
                {
                    _crosshair.localScale = Vector3.LerpUnclamped(crosshairScale * _crosshairStartScale, crosshairScale, EaseOut(t));
                });
            }

            // ⑦ 動けるようにする
            Finish();
            _onFinished?.Invoke();
        }

        // HUD を見つけて、全部隠し、HP のリングを画面の中央に置く。HUD がまだ無ければ false
        private bool TryPrepareHud()
        {
            if (_isHudPrepared)
            {
                return true;
            }
            ResolveReferences();
            if (_lifeRing == null)
            {
                return false;
            }

            _ringHomeScale = _lifeRing.localScale;
            _ringHomeCenter = GetRingCenter();
            _hasRingHome = true;
            // ⑥ で大きさを変えるので、途中で止まっても戻せるように覚えておく
            if (_crosshair != null)
            {
                _crosshairHomeScale = _crosshair.localScale;
                _hasCrosshairHome = true;
            }
            _screenCenter = _hudRoot != null ? _hudRoot.TransformPoint(_hudRoot.rect.center) : _ringHomeCenter;

            // 真っ黒な板を、HUD の 1 つ奥に並べ直す
            Canvas hudCanvas = _hudRoot != null ? _hudRoot.GetComponentInParent<Canvas>() : null;
            if (_overlayCanvas != null && hudCanvas != null)
            {
                _overlayCanvas.sortingOrder = hudCanvas.rootCanvas.sortingOrder + OverlaySortingOffset;
            }

            // アイコンの位置と大きさは AbilityHudUI が決めるので、ここでは覚えず、重ねる分だけを持つ。
            // 最初は線の上（戻った割合 0）に置いておく
            int iconCount = _abilityIcons.Length;
            _iconSwells = new float[iconCount];
            _iconReturnRatios = new float[iconCount];
            _iconNaturalPositions = new Vector3[iconCount];
            _iconNaturalScales = new Vector3[iconCount];
            _isIconOverrideApplied = new bool[iconCount];
            _returningIconCount = 0;
            for (int i = 0; i < iconCount; i++)
            {
                _iconSwells[i] = 1f;
                _iconReturnRatios[i] = 0f;
            }
            SetAlpha(_lifeLayerGroups, 0f);
            SetAlpha(_iconGroups, 0f);
            SetAlpha(_crosshairGroup, 0f);
            PlaceRing(_screenCenter, _ringHomeScale * _centerScale);
            _isFillOverridden = true;
            _fillOverrideRatio = 0f;
            _isEmptyColorOverridden = true;
            _emptyColorOverride = Color.clear;
            _isHudPrepared = true;
            return true;
        }

        // 途中で止まったときも呼ばれるので、見た目と操作を必ずいつもの状態に戻す
        private void Finish()
        {
            _isFillOverridden = false;
            _isEmptyColorOverridden = false;
            Material material = GetLiquidMaterial();
            if (material != null && _hasOriginalEmptyColor)
            {
                material.SetColor(EmptyColorId, _originalEmptyColor);
            }
            if (_hasRingHome && _lifeRing != null)
            {
                PlaceRing(_ringHomeCenter, _ringHomeScale);
                _hasRingHome = false;
            }
            if (_hasCrosshairHome && _crosshair != null)
            {
                _crosshair.localScale = _crosshairHomeScale;
            }
            _hasCrosshairHome = false;
            RemoveIconOverride();
            ResetIconOverride();
            SetAlpha(_lifeLayerGroups, 1f);
            SetAlpha(_iconGroups, 1f);
            SetAlpha(_crosshairGroup, 1f);
            DestroyOverlay();
            EndLock();
            // ここまでに鳴らし始めていなければ（途中で止まったときも）、ここで鳴らす
            ReleaseBgm();
            if (_glitchController != null)
            {
                _glitchController.SetSuppressed(false);
            }
            _isPlaying = false;
        }

        //============================================================
        // 操作とポーズを止める
        //============================================================

        private void BeginLock()
        {
            if (!_isLockingPlayer)
            {
                return;
            }
            if (GameManager.Actions != null)
            {
                GameManager.Actions.Player.Disable();
            }
            _isInputLocked = true;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.AddPauseBlocker(this);
                _isPauseBlocked = true;
            }
        }

        // 設定（_isLockingPlayer）が途中で変えられても戻し忘れないよう、実際に止めたかどうかで戻す
        private void EndLock()
        {
            if (_isPauseBlocked && GameManager.Instance != null)
            {
                GameManager.Instance.RemovePauseBlocker(this);
            }
            _isPauseBlocked = false;
            if (!_isInputLocked)
            {
                return;
            }
            _isInputLocked = false;
            bool isPaused = GameManager.Instance != null && GameManager.Instance.IsPaused;
            if (GameManager.Actions != null && !isPaused)
            {
                GameManager.Actions.Player.Enable();
            }
        }

        //============================================================
        // BGM を待たせる
        //============================================================

        // BGM の SoundPlayer は、シーンが始まると自分の Start で鳴り始める。
        // このクラスは実行順を早くしてあるので、その Start より前にここが来る。音量の倍率を 0 にして聞こえないようにしておき、
        // 同じフレームの Update（これも SoundPlayer より先）で、実際に鳴り始めた物だけを残して止める。
        // 「シーン開始で鳴らさない」BGM（ボス戦の曲など）まで、演出の後に鳴らしてしまわないようにするため
        private void HoldBgm()
        {
            ClearHeldBgm();
            if (_bgmStartTiming == BgmStartTiming.Unchanged)
            {
                return;
            }
            bool isExplicit = _bgmPlayers != null && _bgmPlayers.Length > 0;
            SoundPlayer[] players = isExplicit ? _bgmPlayers : FindObjectsByType<SoundPlayer>(FindObjectsSortMode.None);
            foreach (SoundPlayer player in players)
            {
                if (player == null || !IsBgm(player))
                {
                    continue;
                }
                // 前のシーンから持ち越した BGM（消えない物）は、このシーンの演出とは関係ないので触らない
                if (!isExplicit && player.gameObject.scene != gameObject.scene)
                {
                    continue;
                }
                AudioSource source = player.GetComponent<AudioSource>();
                _heldBgmPlayers.Add(player);
                _heldBgmVolumes.Add(player.Volume);
                _heldBgmSources.Add(source);
                // 自分で選んだ BGM は必ず待たせて鳴らすので、鳴っていたことにしておく
                _wasHeldBgmPlaying.Add(isExplicit || (source != null && source.isPlaying));
                player.Volume = 0f;
            }
            _isCheckingHeldBgm = _heldBgmPlayers.Count > 0;
        }

        // 演出を始めた時点で鳴っていた物と、そのあと Start で鳴り始めた物だけを待たせ、ほかは元に戻して放っておく
        private void SortOutHeldBgm()
        {
            _isCheckingHeldBgm = false;
            for (int i = _heldBgmPlayers.Count - 1; i >= 0; i--)
            {
                SoundPlayer player = _heldBgmPlayers[i];
                AudioSource source = _heldBgmSources[i];
                bool isPlayingNow = source != null && source.isPlaying;
                if (player != null && (_wasHeldBgmPlaying[i] || isPlayingNow))
                {
                    player.Stop();
                    continue;
                }
                if (player != null)
                {
                    player.Volume = _heldBgmVolumes[i];
                }
                _heldBgmPlayers.RemoveAt(i);
                _heldBgmVolumes.RemoveAt(i);
                _heldBgmSources.RemoveAt(i);
                _wasHeldBgmPlaying.RemoveAt(i);
            }
        }

        private void StartBgmIf(BgmStartTiming timing)
        {
            if (_bgmStartTiming == timing)
            {
                ReleaseBgm();
            }
        }

        // 音量の倍率を元に戻し、曲の頭から鳴らす
        private void ReleaseBgm()
        {
            // まだ仕分けていない（始まってすぐ止められた）ときは、鳴らす予定の無い BGM を先に外す
            if (_isCheckingHeldBgm)
            {
                SortOutHeldBgm();
            }
            for (int i = 0; i < _heldBgmPlayers.Count; i++)
            {
                SoundPlayer player = _heldBgmPlayers[i];
                if (player == null)
                {
                    continue;
                }
                player.Volume = _heldBgmVolumes[i];
                AudioSource source = _heldBgmSources[i];
                if (source != null)
                {
                    // 止めておいた間に再生位置が進んでいても、曲の頭から始める
                    source.Stop();
                    source.time = 0f;
                }
                player.Play();
            }
            ClearHeldBgm();
        }

        private void ClearHeldBgm()
        {
            _heldBgmPlayers.Clear();
            _heldBgmVolumes.Clear();
            _heldBgmSources.Clear();
            _wasHeldBgmPlaying.Clear();
            _isCheckingHeldBgm = false;
        }

        private static bool IsBgm(SoundPlayer player)
        {
            OptionAudioChannel channel = player.GetComponent<OptionAudioChannel>();
            return channel != null && channel.Category == OptionAudioCategory.BGM;
        }

        //============================================================
        // 真っ暗な画面と、視界を開く板
        //============================================================

        // HUD より 1 つ奥に、画面いっぱいの真っ黒な板を出す（HUD だけが暗闇の上に見える）
        private void CreateOverlay()
        {
            DestroyOverlay();
            var overlayObject = new GameObject("HudBootOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer), typeof(Image));
            _overlayCanvas = overlayObject.GetComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas hudCanvas = _hudRoot != null ? _hudRoot.GetComponentInParent<Canvas>() : null;
            int hudOrder = hudCanvas != null ? hudCanvas.rootCanvas.sortingOrder : 0;
            _overlayCanvas.sortingOrder = hudOrder + OverlaySortingOffset;

            Image image = overlayObject.GetComponent<Image>();
            image.raycastTarget = false;
            if (_revealShader != null)
            {
                _revealMaterial = new Material(_revealShader) { name = "BootReveal (Runtime)" };
                _revealMaterial.SetFloat(ProgressId, 0f);
                _revealMaterial.SetFloat(CellSizeId, _revealCellSize);
                _revealMaterial.SetColor(EdgeColorId, _revealEdgeColor);
                image.material = _revealMaterial;
                image.color = Color.white;
            }
            else
            {
                // シェーダーが無くても、真っ暗にはできるようにする（開くときはパッと消える）
                image.color = Color.black;
            }
        }

        private void DestroyOverlay()
        {
            if (_overlayCanvas != null)
            {
                Destroy(_overlayCanvas.gameObject);
                _overlayCanvas = null;
            }
            if (_revealMaterial != null)
            {
                Destroy(_revealMaterial);
                _revealMaterial = null;
            }
        }

        //============================================================
        // 音波の輪とアイコンの共鳴
        //============================================================

        // 輪が出てから elapsed 秒たったときの半径（画面のピクセル）
        private float GetMainWaveRadius(float elapsed)
        {
            return elapsed * _mainWaveSpeed * Screen.height;
        }

        // HP から広がる大きな輪。尾まで画面の外に出きったら（または HUD ごと消えたら）消す
        private IEnumerator PlayMainWave(Vector2 center)
        {
            Material wave = CreateWave(_revealCellSize);
            if (wave == null)
            {
                yield break;
            }
            float width = _mainWaveWidth * Screen.height;
            float endRadius = GetFarthestCornerDistance(center) + width;
            float startTime = Time.unscaledTime;
            float radius = 0f;
            while (radius < endRadius && IsWaveAlive(wave))
            {
                radius = GetMainWaveRadius(Time.unscaledTime - startTime);
                SetWave(wave, center, radius, width, 1f);
                yield return null;
            }
            DestroyWave(wave);
        }

        // アイコンの中心から広がる小さな輪。広がりながら薄くなって消える
        private IEnumerator PlayIconWave(Vector2 center, float endRadius)
        {
            Material wave = CreateWave(_revealCellSize);
            if (wave == null)
            {
                yield break;
            }
            float width = endRadius * IconWaveWidthRatio;
            yield return Animate(_iconRippleDuration, t => SetWave(wave, center, endRadius * EaseOut(t), width, 1f - t));
            DestroyWave(wave);
        }

        // 輪が届いたアイコンが、小さな輪を出し、ふくらんで戻りながらチカチカして点き、少ししたらいつもの所へ戻る
        private void ResonateIcon(int index)
        {
            RectTransform icon = _abilityIcons[index];
            _onIconLit?.Invoke();
            // ここで読める大きさは AbilityHudUI が決めたいつもの大きさなので、線の上の大きさに直す
            float iconSize = Mathf.Max(icon.rect.width, icon.rect.height) * icon.lossyScale.x * _iconStageScale;
            StartCoroutine(PlayIconWave(GetIconStageCenter(index), iconSize * _iconRippleScale * RadiusPerDiameter));
            StartCoroutine(ReturnIcon(index));
            CanvasGroup group = _iconGroups[index];
            StartCoroutine(Flicker(alpha => SetAlpha(group, alpha), _iconOnDuration, _iconFlickerCount));
            StartCoroutine(Animate(_iconOnDuration, t =>
            {
                // 0 → 1 → 0 と山なりに動かして、ふくらんでから元の大きさに戻す
                float swell = Mathf.Sin(t * Mathf.PI);
                _iconSwells[index] = Mathf.Lerp(1f, _iconResonanceScale, swell);
            }));
        }

        // HUD の Canvas の、ほかの部品より奥に画面いっぱいの板を置き、輪を描く。輪の目印として、作ったマテリアルを返す
        private Material CreateWave(float cellSize)
        {
            if (_waveShader == null || _hudRoot == null)
            {
                return null;
            }
            Canvas hudCanvas = _hudRoot.GetComponentInParent<Canvas>();
            if (hudCanvas == null)
            {
                return null;
            }
            var waveObject = new GameObject("BootWave", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)waveObject.transform;
            rect.SetParent(hudCanvas.rootCanvas.transform, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = waveObject.GetComponent<Image>();
            image.raycastTarget = false;
            var material = new Material(_waveShader) { name = "HexWave (Runtime)" };
            material.SetFloat(CellSizeId, cellSize);
            material.SetFloat(WaveRadiusId, 0f);
            image.material = material;
            _activeWaveMaterials.Add(material);
            _activeWaveImages.Add(image);
            return material;
        }

        // 輪を貼った板が、まだ残っているか（HUD ごと消えていないか）
        private bool IsWaveAlive(Material wave)
        {
            int index = _activeWaveMaterials.IndexOf(wave);
            return index >= 0 && _activeWaveImages[index] != null;
        }

        private void SetWave(Material wave, Vector2 center, float radius, float width, float alpha)
        {
            if (wave == null)
            {
                return;
            }
            wave.SetVector(WaveCenterId, center);
            wave.SetFloat(WaveRadiusId, radius);
            wave.SetFloat(WaveWidthId, width);
            wave.SetColor(WaveColorId, MultiplyAlpha(_rippleColor, alpha));
        }

        private void DestroyWave(Material wave)
        {
            int index = _activeWaveMaterials.IndexOf(wave);
            if (index < 0)
            {
                return;
            }
            Image image = _activeWaveImages[index];
            _activeWaveMaterials.RemoveAt(index);
            _activeWaveImages.RemoveAt(index);
            if (image != null)
            {
                Destroy(image.gameObject);
            }
            if (wave != null)
            {
                Destroy(wave);
            }
        }

        private void DestroyWaves()
        {
            for (int i = _activeWaveMaterials.Count - 1; i >= 0; i--)
            {
                DestroyWave(_activeWaveMaterials[i]);
            }
        }

        // 共鳴が終わって少ししたら、線の上からいつもの位置・大きさへ戻す
        private IEnumerator ReturnIcon(int index)
        {
            _returningIconCount++;
            yield return WaitUnscaled(_iconOnDuration + _iconHoldDuration);
            yield return Animate(_iconReturnDuration, t => _iconReturnRatios[index] = EaseInOut(t));
            _returningIconCount--;
        }

        // 画面を縦に (アイコンの数 + 1) 等分する線のうち、index 番目のアイコンが出る線の上の点（画面のピクセル）
        private Vector2 GetIconStageCenter(int index)
        {
            float x = Screen.width * (index + 1f) / (_abilityIcons.Length + 1f);
            return new Vector2(x, Screen.height * _iconStageHeight);
        }

        // AbilityHudUI が決めた位置と大きさに、演出の分（線の上へ寄せる・大きくする・ふくらませる）を重ねる
        private void ApplyIconOverride()
        {
            if (_iconSwells == null)
            {
                return;
            }
            for (int i = 0; i < _iconSwells.Length && i < _abilityIcons.Length; i++)
            {
                RectTransform icon = _abilityIcons[i];
                bool isReturned = _iconReturnRatios[i] >= 1f;
                if (icon == null || (isReturned && Mathf.Approximately(_iconSwells[i], 1f)))
                {
                    continue;
                }
                _iconNaturalPositions[i] = icon.position;
                _iconNaturalScales[i] = icon.localScale;
                Vector3 naturalCenter = icon.TransformPoint(icon.rect.center);

                float ratio = _iconReturnRatios[i];
                float scale = Mathf.Lerp(_iconStageScale, 1f, ratio) * _iconSwells[i];
                icon.localScale = _iconNaturalScales[i] * scale;
                // HUD は Screen Space - Overlay なので、画面のピクセルがそのままワールド座標になる
                Vector2 stageCenter = GetIconStageCenter(i);
                Vector3 targetCenter = Vector3.Lerp(new Vector3(stageCenter.x, stageCenter.y, naturalCenter.z), naturalCenter, ratio);
                // 基準点が真ん中でなくても、見た目の中心が targetCenter に来るように動かす
                icon.position += targetCenter - icon.TransformPoint(icon.rect.center);
                _isIconOverrideApplied[i] = true;
            }
        }

        private void RemoveIconOverride()
        {
            if (_isIconOverrideApplied == null)
            {
                return;
            }
            for (int i = 0; i < _isIconOverrideApplied.Length && i < _abilityIcons.Length; i++)
            {
                if (_isIconOverrideApplied[i] && _abilityIcons[i] != null)
                {
                    _abilityIcons[i].position = _iconNaturalPositions[i];
                    _abilityIcons[i].localScale = _iconNaturalScales[i];
                }
                _isIconOverrideApplied[i] = false;
            }
        }

        private void ResetIconOverride()
        {
            if (_iconSwells == null)
            {
                return;
            }
            for (int i = 0; i < _iconSwells.Length; i++)
            {
                _iconSwells[i] = 1f;
                _iconReturnRatios[i] = 1f;
            }
            _returningIconCount = 0;
        }

        // center から画面のいちばん遠い角までの距離。輪がそこを過ぎれば、画面の外に出きっている
        private static float GetFarthestCornerDistance(Vector2 center)
        {
            float farX = Mathf.Max(center.x, Screen.width - center.x);
            float farY = Mathf.Max(center.y, Screen.height - center.y);
            return new Vector2(farX, farY).magnitude;
        }

        // 輪のシェーダーは画面のピクセル（左下が 0）で位置を受け取るので、画面の位置に直して渡す。
        // HUD は Screen Space - Overlay なので、カメラは無し（null）で直す
        private static Vector2 ToScreenPixel(Vector3 worldPosition)
        {
            return RectTransformUtility.WorldToScreenPoint(null, worldPosition);
        }

        //============================================================
        // 時間で動かす共通の処理
        //============================================================

        // ポーズなどで時間が止まっていても進むよう、止まらない時間で待つ
        private static IEnumerator WaitUnscaled(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                yield return null;
            }
        }

        // duration 秒かけて、0 → 1 の割合を毎フレーム渡す（最後は必ず 1 を渡す）
        private static IEnumerator Animate(float duration, Action<float> apply)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                apply(elapsed / duration);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            apply(1f);
        }

        // 蛍光灯が点くように、ついたり消えたりしながら点く。最後は必ず点いた状態（1）にする
        private static IEnumerator Flicker(Action<float> setAlpha, float duration, int flickerCount)
        {
            int stepCount = flickerCount * 2;
            if (stepCount <= 0)
            {
                setAlpha(1f);
                yield break;
            }
            // 点いている時間がだんだん長くなるように、後ろの段ほど長くする
            float weightSum = stepCount * (stepCount + 1) * 0.5f;
            for (int i = 0; i < stepCount; i++)
            {
                bool isOn = i % 2 == 0;
                setAlpha(isOn ? 1f : FlickerOffAlpha);
                yield return WaitUnscaled(duration * (i + 1) / weightSum);
            }
            setAlpha(1f);
        }

        private static float EaseOut(float t)
        {
            float inverse = 1f - t;
            return 1f - inverse * inverse * inverse;
        }

        private static float EaseInOut(float t)
        {
            return t * t * (3f - 2f * t);
        }

        private static Color MultiplyAlpha(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }

        private static void SetAlpha(CanvasGroup group, float alpha)
        {
            if (group != null)
            {
                group.alpha = alpha;
            }
        }

        private static void SetAlpha(CanvasGroup[] groups, float alpha)
        {
            if (groups == null)
            {
                return;
            }
            foreach (CanvasGroup group in groups)
            {
                SetAlpha(group, alpha);
            }
        }

        // リングの見た目の中心（基準点が左上などにあっても、画像の真ん中）
        private Vector3 GetRingCenter()
        {
            return _lifeRing.TransformPoint(_lifeRing.rect.center);
        }

        // リングの見た目の中心が worldCenter に来るように置く
        private void PlaceRing(Vector3 worldCenter, Vector3 scale)
        {
            _lifeRing.localScale = scale;
            _lifeRing.position += worldCenter - GetRingCenter();
        }

        private Material GetLiquidMaterial()
        {
            if (_lifeFill == null)
            {
                return null;
            }
            Material material = _lifeFill.material;
            if (material == _liquidMaterial)
            {
                return _liquidMaterial;
            }
            // 名前を読むと毎回文字列が作られるので、複製だと確かめられたマテリアルは覚えておき、変わったときだけ確かめ直す
            _liquidMaterial = material != null && material.name.EndsWith(RuntimeMaterialSuffix) ? material : null;
            return _liquidMaterial;
        }

        //============================================================
        // 参照
        //============================================================

        private void ResolveReferences()
        {
            if (_hudRoot == null)
            {
                _hudRoot = HudFxUtility.FindInScene("HUD") as RectTransform;
            }
            if (_lifeRing == null)
            {
                _lifeRing = HudFxUtility.FindDeep(_hudRoot, "LifeRing") as RectTransform;
            }
            if (_lifeFill == null && _lifeRing != null)
            {
                Transform fill = HudFxUtility.FindDeep(_lifeRing, "InnerFill");
                _lifeFill = fill != null ? fill.GetComponent<Image>() : null;
            }
            if ((_lifeLayers == null || _lifeLayers.Length == 0) && _lifeRing != null)
            {
                _lifeLayers = FindAll(_lifeRing, "InnerBack", "RingBack", "RingCore");
            }
            if ((_abilityIcons == null || _abilityIcons.Length == 0) && _hudRoot != null)
            {
                _abilityIcons = FindAll(_hudRoot, "Icon_Echolocation", "Icon_Beam", "Icon_Kinesis");
            }
            if (_crosshair == null && _hudRoot != null && _hudRoot.parent != null)
            {
                _crosshair = HudFxUtility.FindDeep(_hudRoot.parent, "Crosshair") as RectTransform;
            }
            if (_revealShader == null)
            {
                _revealShader = Shader.Find("Omata/UI/BootReveal");
            }
            if (_waveShader == null)
            {
                _waveShader = Shader.Find("Omata/UI/HexWave");
            }

            _lifeLayerGroups = GetGroups(_lifeLayers);
            _iconGroups = GetGroups(_abilityIcons);
            _crosshairGroup = HudFxUtility.GetOrAddCanvasGroup(_crosshair);
        }

        private static RectTransform[] FindAll(Transform parent, params string[] names)
        {
            var found = new RectTransform[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                found[i] = HudFxUtility.FindDeep(parent, names[i]) as RectTransform;
            }
            return found;
        }

        private static CanvasGroup[] GetGroups(RectTransform[] targets)
        {
            if (targets == null)
            {
                return new CanvasGroup[0];
            }
            var groups = new CanvasGroup[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                groups[i] = HudFxUtility.GetOrAddCanvasGroup(targets[i]);
            }
            return groups;
        }

#if UNITY_EDITOR
        [ContextMenu("テスト: もう一度再生する")]
        private void DebugReplay()
        {
            Play();
        }
#endif
    }
}
