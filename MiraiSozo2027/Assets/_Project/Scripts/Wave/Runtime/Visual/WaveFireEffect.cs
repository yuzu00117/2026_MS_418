using System;
using System.Collections.Generic;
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

        [InspectorLabel("扇のエフェクト")]
        [Tooltip("扇を撃っている間に出すエフェクト（「長押しでしぼむ」がオンなら、しぼみ始めるまでの間）")]
        [SerializeField] private StageEffects _fanEffects = new StageEffects();  ///< 扇の段階で出すエフェクト

        [InspectorLabel("しぼむ扇のエフェクト")]
        [Tooltip("「長押しでしぼむ」で、扇がしぼんでいる間に出すエフェクト（「しぼみきったらビームにする」がオフなら、しぼみきった後も）")]
        [SerializeField] private StageEffects _narrowingEffects = new StageEffects();  ///< しぼむ段階で出すエフェクト

        [InspectorLabel("ビームのエフェクト")]
        [Tooltip("ビームを出している間に出すエフェクト（「撃ち方」がビームのときと、「しぼみきったらビームにする」でしぼみきった後）")]
        [SerializeField] private StageEffects _beamEffects = new StageEffects();  ///< ビームの段階で出すエフェクト

        [InspectorLabel("ビームの曲がりに沿わせる")]
        [Tooltip("オンにすると（既定）、ビームのエフェクトを、ビームの線に沿わせる。線を、向きがほとんど変わらない真っすぐな区間に分け、区間ごとにエフェクトを 1 つずつ置く\n" +
                 "その場にとどまる粒（円柱など。出る速さが 0 で、速度の機能を使っていない物）だけを、区間の長さに合わせて前後に伸び縮みさせる。飛ぶ粒は元の大きさのまま\n" +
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
        private readonly List<Vector3> _straightPoints = new List<Vector3>(2);  ///< 線に沿わせないときに渡す、真っすぐな線の 2 点
        private WaveEmitter _emitter;       ///< 波を撃つ部品
        private BeamEffectRuns _playing;    ///< 今出しているエフェクト。出していなければ null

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

        private void OnDisable()
        {
            StopPlaying();
        }

        private void OnDestroy()
        {
            foreach (BeamEffectRuns effect in _effects.Values)
            {
                effect.Destroy();
            }
            _effects.Clear();
        }

        private void LateUpdate()
        {
            BeamSourceInfo source = _emitter.CurrentSource;
            WaveFireStage stage = _emitter.CurrentFireStage;
            ParticleSystem prefab = _emitter.IsFiring && source != null ? GetPrefab(stage, source.WaveKind) : null;
            if (_playing != null && _playing.Prefab != prefab)
            {
                StopPlaying();
            }
            if (prefab == null)
            {
                return;
            }
            if (!_effects.TryGetValue(prefab, out _playing))
            {
                _playing = new BeamEffectRuns(prefab);
                _effects[prefab] = _playing;
            }
            DrawEffect(stage);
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

        /// @brief 今出しているエフェクトのエミッタを止める。出ている粒は消さずに、寿命まで残す
        private void StopPlaying()
        {
            _playing?.Stop();
            _playing = null;
        }
    }
}
