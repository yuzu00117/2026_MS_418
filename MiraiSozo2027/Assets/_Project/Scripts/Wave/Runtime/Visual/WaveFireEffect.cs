using System;
using System.Collections.Generic;
using Aura.Effect;
using Aura.Inspector;
using Aura.ObjectInfo;
using UnityEngine;

namespace Aura.Wave
{
    /// @brief 波を撃っている間、撃ち方の段階（扇／しぼむ／ビーム）と波の種類に合わせて、パーティクルのエフェクトを出す
    /// WaveEmitter と同じ GameObject に付ける。段階ごと・波の種類ごとに、エフェクトのプレハブを入れておく（空の枠では何も出さない）
    /// ・段階か波の種類が変わったとき、引き金を離したときは、出していたエフェクトのエミッタを止める
    ///   （出ている粒は消さずに、寿命まで残して自然に消えさせる。途中で切れて見えないように）
    /// ・エフェクトは「ビームが出る位置」に置き、狙いの向きへ、エフェクトの青い矢印（+Z）を向ける
    /// ・「ビームの曲がりに沿わせる」がオンなら、ビームの線を真っすぐな区間に分け、区間ごとにエフェクトを 1 つずつ置く（BeamEffectRuns）。
    ///   その場にとどまる粒（円柱など）を区間の長さまで伸び縮みさせるので、曲げた所や、壁で止まった所でも線に沿う
    /// ・「エフェクトを出す段階では今の見た目を隠す」がオンなら、エフェクトを出している段階では、今の見た目の部品（IBeamWaveView、IFanWaveView）に描かせない
    /// ・見た目だけを変える。当たり判定と、受け手に波を渡すことは変わらない
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WaveEmitter))]
    [DefaultExecutionOrder(EffectExecutionOrder)]
    public sealed class WaveFireEffect : MonoBehaviour
    {
        private const int EffectExecutionOrder = 100;     ///< WaveEmitter がビームの点を並べた後に、エフェクトを置く
        private const float DefaultEffectLength = 2.0f;   ///< 「エフェクトの元の長さ（m）」の初期値（Burst の円柱: 長さ 0.1 の形 × 大きさ 20）
        private const float DefaultRunMergeAngle = 3.0f;  ///< 「同じ区間にまとめる角度（度）」の初期値

        /// @brief 1 つの段階で出すエフェクト（波の種類ごと）
        [Serializable]
        private sealed class StageEffects
        {
            [InspectorLabel("電磁波")]
            [Tooltip("電磁波を撃っているときに出すエフェクトのプレハブ（ParticleSystem が付いた物）。空なら出さない")]
            [SerializeField] private ParticleSystem _electromagnetic;  ///< 電磁波のときのエフェクト

            [InspectorLabel("超音波")]
            [Tooltip("超音波を撃っているときに出すエフェクトのプレハブ（ParticleSystem が付いた物）。空なら出さない")]
            [SerializeField] private ParticleSystem _ultrasound;  ///< 超音波のときのエフェクト

            /// @brief 波の種類に合うエフェクトのプレハブ。無ければ null
            public ParticleSystem Get(WaveKind kind)
            {
                return kind == WaveKind.Ultrasound ? _ultrasound : _electromagnetic;
            }
        }

        /// @brief 波の種類ごとの、当たり・離したときのエフェクト
        [Serializable]
        private sealed class KindEffects
        {
            [InspectorLabel("波の種類")]
            [SerializeField] private WaveKind _kind;  ///< このエフェクトを使う波の種類

            [InspectorLabel("当たったところのエフェクト")]
            [Tooltip("ビームが何かに当たっている間、当たった位置に出し、カメラの方へ向ける。空なら出さない")]
            [SerializeField] private ParticleSystem _hitEffect;  ///< 当たったところに出すエフェクトのプレハブ

            [InspectorLabel("離したときのエフェクト")]
            [Tooltip("ビームを出している途中で離したとき、ビームが出る位置に狙いの向きで 1 回出す。空なら出さない")]
            [SerializeField] private ParticleSystem _endEffect;  ///< 離したときに出すエフェクトのプレハブ

            /// @brief 波の種類
            public WaveKind Kind => _kind;

            /// @brief 当たったところに出すエフェクトのプレハブ。空なら出さない
            public ParticleSystem HitEffect => _hitEffect;

            /// @brief 離したときに出すエフェクトのプレハブ。空なら出さない
            public ParticleSystem EndEffect => _endEffect;
        }

        [InspectorLabel("扇のエフェクト")]
        [Tooltip("扇を撃っている間に出すエフェクト（「長押しでしぼむ」がオンなら、しぼみ始めるまでの間）")]
        [SerializeField] private StageEffects _fanEffects = new StageEffects();  ///< 扇の段階で出すエフェクト

        [InspectorLabel("しぼむ扇のエフェクト")]
        [Tooltip("「長押しでしぼむ」で、扇がしぼんでいる間に出すエフェクト（「しぼみきったらビームにする」がオフなら、しぼみきった後も）")]
        [SerializeField] private StageEffects _narrowingEffects = new StageEffects();  ///< しぼむ段階で出すエフェクト

        [InspectorLabel("ビームのエフェクト")]
        [Tooltip("ビームを出している間に出すエフェクト（「撃ち方」がビームのときと、「しぼみきったらビームにする」でしぼみきった後）")]
        [SerializeField] private StageEffects _beamEffects = new StageEffects();  ///< ビームの段階で出すエフェクト

        [InspectorLabel("波の種類ごとの当たり・離したときのエフェクト")]
        [SerializeField] private List<KindEffects> _kindEffects = new List<KindEffects>();  ///< 波の種類ごとの、当たり・離したときのエフェクト

        [InspectorLabel("ビームの曲がりに沿わせる")]
        [Tooltip("オンにすると（既定）、ビームのエフェクトを、ビームの線に沿わせる。線を、向きがほとんど変わらない真っすぐな区間に分け、区間ごとにエフェクトを 1 つずつ置く\n" +
                 "その場にとどまる粒（円柱など。出る速さが 0 で、速度の機能を使っていない物）だけを、区間の長さに合わせて前後に伸び縮みさせる。飛ぶ粒は元の大きさのまま\n" +
                 "エフェクトに EffectController があれば、伸ばすのは Switch の粒だけで、2 つ目以降の区間（跳ね返った先など）も Switch の粒だけを出す\n" +
                 "曲げていなければ 1 区間で、壁で止まったときは、止まった所までの長さになる\n" +
                 "オフなら、最初の線の向きに、エフェクトを元の長さのまま 1 つだけ置く")]
        [SerializeField] private bool _isFollowingBend = true;  ///< ビームのエフェクトを、ビームの線に沿わせるか

        [InspectorLabel("エフェクトの元の長さ（m）")]
        [Tooltip("エフェクトを伸び縮みさせないときの、前後の長さ（m）。区間の長さをこれで割った倍率で伸び縮みさせる\n" +
                 "届いた Burst のエフェクトに合わせた値が既定。別の長さのエフェクトに替えたときは、ここも合わせる")]
        [SerializeField, Min(0.01f)] private float _effectLength = DefaultEffectLength;  ///< エフェクトの元の前後の長さ（m）

        [InspectorLabel("1 区間の最長（m）")]
        [Tooltip("「ビームの曲がりに沿わせる」がオンのとき、1 区間の長さの上限（m）。真っすぐな所でも、これより長ければ次の区間に分ける\n" +
                 "「エフェクトの元の長さ（m）」と同じにすると、エフェクトを引き伸ばさずに、元の長さのまま線に沿って並べる（既定）\n" +
                 "0 なら上限なし（真っすぐな所は 1 つのエフェクトを引き伸ばす）")]
        [SerializeField, Min(0.0f)] private float _maxRunLength = DefaultEffectLength;  ///< 1 区間の長さの上限（m）。0 なら上限なし

        [InspectorLabel("同じ区間にまとめる角度（度）")]
        [Tooltip("「ビームの曲がりに沿わせる」がオンのとき、隣の線の向きが、区間の始まりの向きからこの角度以内なら、同じ区間にまとめる\n" +
                 "小さいほど曲がりに細かく沿うが、区間（エフェクトの数）が増え、つなぎ目も増える")]
        [SerializeField, Range(0.0f, 45.0f)] private float _runMergeAngle = DefaultRunMergeAngle;  ///< 同じ区間にまとめる角度（度）

        [InspectorLabel("エフェクトを出す段階では今の見た目を隠す")]
        [Tooltip("オンにすると（既定）、エフェクトを出している段階では、今の見た目（ビームの線・水面、扇の泡の輪など）を描かない\n" +
                 "エフェクトの枠が空の段階では、今の見た目のまま。オフなら、今の見た目の上にエフェクトを重ねる\n" +
                 "エフェクトは真っすぐなので、念力でビームを曲げても、エフェクトは曲がらない")]
        [SerializeField] private bool _isHidingViews = true;  ///< エフェクトを出す段階では、今の見た目の部品に描かせないか

        private readonly Dictionary<ParticleSystem, BeamEffectRuns> _effects = new Dictionary<ParticleSystem, BeamEffectRuns>();  ///< プレハブごとに作ったエフェクト（使い回す）
        private readonly Dictionary<ParticleSystem, ParticleSystem> _instances = new Dictionary<ParticleSystem, ParticleSystem>();  ///< プレハブごとに作った、当たり・離したときのエフェクトのインスタンス（使い回す）
        private readonly Dictionary<ParticleSystem, EffectController> _instanceControllers = new Dictionary<ParticleSystem, EffectController>();  ///< インスタンスごとの EffectController（毎フレーム GetComponent しないため）
        private readonly List<Vector3> _straightPoints = new List<Vector3>(2);  ///< 線に沿わせないときに渡す、真っすぐな線の 2 点
        private WaveEmitter _emitter;       ///< 波を撃つ部品
        private BeamEffectRuns _playing;    ///< 今出しているエフェクト。出していなければ null
        private ParticleSystem _playingHit; ///< 今出している当たりのエフェクトのインスタンス。出していなければ null
        private Camera _camera;             ///< 当たりのエフェクトを向けるカメラ
        private WaveKind _lastKind;         ///< 前のフレームの波の種類（離したときのエフェクトに使う）
        private bool _wasBeamFiring;        ///< 前のフレームに「IsFiring かつ stage が Beam」だったか（離したときのエフェクトに使う）

        /// @brief その段階と波の種類で、今の見た目の部品を隠すか（エフェクトの枠が埋まっていて、「今の見た目を隠す」がオンのとき）
        /// WaveEmitter が、見た目の部品に描かせる前に聞く
        public bool HidesView(WaveFireStage stage, WaveKind kind)
        {
            return _isHidingViews && GetPrefab(stage, kind) != null;
        }

        private void Awake()
        {
            _emitter = GetComponent<WaveEmitter>();
        }

        private void Start()
        {
            _camera = Camera.main;
        }

        private void OnDisable()
        {
            StopPlaying();
            ReleaseHit();
            _wasBeamFiring = false;
        }

        private void OnDestroy()
        {
            foreach (BeamEffectRuns effect in _effects.Values)
            {
                effect.Destroy();
            }
            _effects.Clear();
            foreach (ParticleSystem instance in _instances.Values)
            {
                if (instance != null)
                {
                    Destroy(instance.gameObject);
                }
            }
            _instances.Clear();
            _instanceControllers.Clear();
        }

        private void LateUpdate()
        {
            // 隠しタレットなど、ほかの部品がビームの見た目を隠している間は、エフェクトも出さない
            BeamSourceInfo source = _emitter.IsBeamViewHidden ? null : _emitter.CurrentSource;
            WaveFireStage stage = _emitter.CurrentFireStage;
            ParticleSystem prefab = _emitter.IsFiring && source != null ? GetPrefab(stage, source.WaveKind) : null;
            if (_playing != null && _playing.Prefab != prefab)
            {
                StopPlaying();
            }
            if (prefab != null)
            {
                if (!_effects.TryGetValue(prefab, out _playing))
                {
                    _playing = new BeamEffectRuns(prefab);
                    _effects[prefab] = _playing;
                }
                DrawEffect(stage);
            }
            UpdateHit(source, stage);
            UpdateEnd(source, stage);
        }

        /// @brief 段階と波の種類に合うエフェクトのプレハブを返す。無ければ null
        private ParticleSystem GetPrefab(WaveFireStage stage, WaveKind kind)
        {
            StageEffects effects = stage switch
            {
                WaveFireStage.Beam => _beamEffects,
                WaveFireStage.Narrowing => _narrowingEffects,
                _ => _fanEffects,
            };
            return effects != null ? effects.Get(kind) : null;
        }

        /// @brief 今出しているエフェクトを置く
        /// ビームで「ビームの曲がりに沿わせる」がオンなら、ビームの点の列に沿わせる。
        /// それ以外は、「ビームが出る位置」（ビームなら最初の点）から狙いの向き（ビームなら最初の線の向き）へ、元の長さのまま 1 つ置く
        private void DrawEffect(WaveFireStage stage)
        {
            Transform muzzle = _emitter.Muzzle;
            IReadOnlyList<Vector3> corners = stage == WaveFireStage.Beam ? _emitter.BeamCorners : System.Array.Empty<Vector3>();
            if (corners.Count >= 2 && _isFollowingBend)
            {
                _playing.Draw(corners, muzzle.up, _effectLength, _runMergeAngle, _maxRunLength);
                return;
            }
            Vector3 origin = muzzle.position;
            Vector3 direction = Vector3.zero;
            if (corners.Count >= 2)
            {
                origin = corners[0];
                direction = corners[1] - corners[0];
            }
            if (direction.sqrMagnitude < Mathf.Epsilon)
            {
                direction = _emitter.GetFireDirection();
            }
            _straightPoints.Clear();
            _straightPoints.Add(origin);
            _straightPoints.Add(origin + direction.normalized * _effectLength);
            _playing.Draw(_straightPoints, muzzle.up, _effectLength, 0.0f, 0.0f);
        }

        /// @brief ビームが何かに当たっている間、当たった位置に当たりのエフェクトを置いてカメラの方へ向ける
        /// 条件を満たさなくなったときや、波の種類が変わってプレハブが変わったときは、出していた物を止める
        private void UpdateHit(BeamSourceInfo source, WaveFireStage stage)
        {
            bool isBeamFiring = _emitter.IsFiring && source != null && stage == WaveFireStage.Beam;
            ParticleSystem prefab = null;
            if (isBeamFiring && _emitter.LastHits.Count > 0)
            {
                KindEffects effects = FindKindEffects(source.WaveKind);
                if (effects != null)
                {
                    prefab = effects.HitEffect;
                }
            }
            if (_playingHit != null)
            {
                bool isSamePrefab = prefab != null
                    && _instances.TryGetValue(prefab, out ParticleSystem existing)
                    && existing == _playingHit;
                if (!isSamePrefab)
                {
                    ReleaseInstance(_playingHit);
                    _playingHit = null;
                }
            }
            if (prefab == null)
            {
                return;
            }
            ParticleSystem instance = GetInstance(prefab);
            Vector3 position = _emitter.LastHits[_emitter.LastHits.Count - 1].Point;
            Quaternion rotation = instance.transform.rotation;
            if (_camera == null)
            {
                _camera = Camera.main;
            }
            if (_camera != null)
            {
                Vector3 toCamera = _camera.transform.position - position;
                if (toCamera.sqrMagnitude > Mathf.Epsilon)
                {
                    rotation = Quaternion.LookRotation(toCamera);
                }
            }
            instance.transform.SetPositionAndRotation(position, rotation);
            if (_playingHit != instance)
            {
                _playingHit = instance;
                PlayInstance(instance);
            }
        }

        /// @brief 前のフレームはビームを出していて、今のフレームで離したとき、離したときのエフェクトを 1 回出す
        private void UpdateEnd(BeamSourceInfo source, WaveFireStage stage)
        {
            if (_wasBeamFiring && !_emitter.IsFiring)
            {
                KindEffects effects = FindKindEffects(_lastKind);
                ParticleSystem endPrefab = effects != null ? effects.EndEffect : null;
                if (endPrefab != null)
                {
                    ParticleSystem instance = GetInstance(endPrefab);
                    Transform muzzle = _emitter.Muzzle;
                    Vector3 direction = _emitter.GetFireDirection();
                    Quaternion rotation = direction.sqrMagnitude > Mathf.Epsilon
                        ? Quaternion.LookRotation(direction, muzzle.up)
                        : muzzle.rotation;
                    instance.transform.SetPositionAndRotation(muzzle.position, rotation);
                    // 前の End がまだ出ていると Play しても出し直されないので、一度出すのをやめてから出す
                    ReleaseInstance(instance);
                    PlayInstance(instance);
                }
            }
            if (source != null)
            {
                _lastKind = source.WaveKind;
            }
            _wasBeamFiring = _emitter.IsFiring && stage == WaveFireStage.Beam && !_emitter.IsBeamViewHidden;
        }

        /// @brief 出している当たりのエフェクトを止めて、出していない状態にする
        private void ReleaseHit()
        {
            if (_playingHit == null)
            {
                return;
            }
            ReleaseInstance(_playingHit);
            _playingHit = null;
        }

        /// @brief 波の種類に合う、当たり・離したときのエフェクトを返す。無ければ null
        private KindEffects FindKindEffects(WaveKind kind)
        {
            if (_kindEffects == null)
            {
                return null;
            }
            for (int i = 0; i < _kindEffects.Count; i++)
            {
                KindEffects effects = _kindEffects[i];
                if (effects != null && effects.Kind == kind)
                {
                    return effects;
                }
            }
            return null;
        }

        /// @brief プレハブからインスタンスを作って使い回す。作った直後は止めておく
        private ParticleSystem GetInstance(ParticleSystem prefab)
        {
            if (prefab == null)
            {
                return null;
            }
            if (_instances.TryGetValue(prefab, out ParticleSystem instance) && instance != null)
            {
                return instance;
            }
            // 撃ち手の大きさに引っ張られないよう、親を付けずに作り、置くときに位置と向きを合わせる
            instance = Instantiate(prefab);
            instance.name = prefab.name;
            instance.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _instances[prefab] = instance;
            _instanceControllers[instance] = instance.GetComponent<EffectController>();
            return instance;
        }

        /// @brief インスタンスの粒を出し始める。EffectController があれば、そちらに任せる
        private void PlayInstance(ParticleSystem instance)
        {
            if (_instanceControllers.TryGetValue(instance, out EffectController controller) && controller != null)
            {
                controller.Play();
                return;
            }
            instance.Play(true);
        }

        /// @brief インスタンスの粒を止める。EffectController があれば、そちらに任せる
        private void ReleaseInstance(ParticleSystem instance)
        {
            if (instance == null)
            {
                return;
            }
            if (_instanceControllers.TryGetValue(instance, out EffectController controller) && controller != null)
            {
                controller.Release();
                return;
            }
            instance.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// @brief 今出しているエフェクトのエミッタを止める。出ている粒は消さずに、寿命まで残す
        private void StopPlaying()
        {
            _playing?.Stop();
            _playing = null;
        }
    }
}
