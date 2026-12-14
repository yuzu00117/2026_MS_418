using UnityEngine;
using UnityEngine.Serialization;

namespace Aura.Sound
{
    /// <summary>周りの地形から海の見え方を調べ、音量・こもり・音の方向を自動で変える。
    /// SoundPlayer はループをオンにして使う。シーンに複数置いてよい(ざわめき用と波用など)。</summary>
    [RequireComponent(typeof(SoundPlayer), typeof(AudioLowPassFilter))]
    public sealed class SeaAmbience : MonoBehaviour
    {
        private const float TwoPi = 2f * Mathf.PI;

        // 水面の当たり判定に当たらないよう、海の点は水面より少し上に取る
        private const float WaterSurfaceOffset = 0.5f;
        private const float FullSpread = 180f;
        // 岸を探す箱を何段階で広げるか。水面の高さで厚さ±この値(m)の薄い箱を使う
        private const int ShoreSteps = 6;
        private const float ShoreHalfThickness = 0.5f;
        // カメラが床に近いと足元の床で海がさえぎられるため、さえぎりはこの高さ(m)上から調べる
        private const float OcclusionOriginOffset = 1.5f;

        // レイの長さに足す余裕。地形の端ちょうどで判定がぶれないようにする
        private const float RayExtraLength = 1f;

        // 方向を求めるのに十分な大きさかを見るしきい値(2乗のまま比較して平方根を省く)
        private const float MinDirectionSqrMagnitude = 0.0001f;

        // 調べる円1つ分。半径と重みを1行で並べて、対応が分かるようにする
        [System.Serializable]
        private struct Ring
        {
            [SerializeField, Min(0f), Tooltip("円の半径(m)。聞き手からこの距離の地点が海かどうかを調べます")]
            private float _radius;

            [SerializeField, Min(0f), Tooltip("この円の重み。大きいほど音量への影響が強くなります。内側の円ほど大きくするのがおすすめ")]
            private float _weight;

            public Ring(float radius, float weight)
            {
                _radius = radius;
                _weight = weight;
            }

            public float Radius => _radius;
            public float Weight => _weight;
        }

        [Header("Water")]
        [SerializeField, Tooltip("水面のオブジェクト。この高さを水面として使います。海のPrefabでは親の海が入っているので、触らなくて大丈夫です")]
        private Transform _waterSurface;

        [SerializeField, Tooltip("Water Surface が空のときだけ使う水面の高さ(ワールドY座標)")]
        private float _waterHeight;

        [Header("Shore")]
        [SerializeField, Tooltip("オン: 海に接している物(岸・廃墟・岩)の近くだけで鳴らし、周りに何もない海の上では鳴らしません。波が砕ける音向け。オフ: 海が見えていれば鳴らします(ざわめき向け)")]
        private bool _isShoreOnly;

        [SerializeField, Min(0.1f), Tooltip("海に接している物を探す範囲(m)。これより遠いと鳴らず、近いほど大きくなります。Is Shore Only がオンのときだけ使います。目安: 30")]
        private float _shoreRadius = 30f;

        [Header("Stereo")]
        [FormerlySerializedAs("_spread")]
        [SerializeField, Range(0f, 360f), Tooltip("海が片側だけにあるときの音の広がり(度)。0で海側の耳だけ、180で両耳に同じ大きさで聞こえます。海が周りじゅうにあるときは自動で180に近づきます。目安: 120〜160")]
        private float _oneSideSpread = 120f;

        [SerializeField, Min(0f), Tooltip("聞き手から海の方向へ何m先に音を置くか。音が海の方から聞こえるようにするためのものです。目安: 3")]
        private float _sourceDistance = 3f;

        [Header("Behind Walls")]
        [FormerlySerializedAs("_blockedWeight")]
        [SerializeField, Range(0f, 1f), Tooltip("壁の向こうにある海を、どれだけ聞こえるとみなすか。0で「壁の向こうは聞こえない」、1で「壁は関係ない」。目安: 0.3")]
        private float _behindWallRatio = 0.3f;

        [FormerlySerializedAs("_minCutoff")]
        [SerializeField, Range(10f, 22000f), Tooltip("海がほとんど壁に隠れたときの音のこもり具合(Hz)。小さいほど低い音だけの、こもった音になります。目安: 800")]
        private float _muffledCutoff = 800f;

        [FormerlySerializedAs("_maxCutoff")]
        [SerializeField, Range(10f, 22000f), Tooltip("海がよく見えるときの音のこもり具合(Hz)。22000でこもりなし(元の音のまま)です")]
        private float _clearCutoff = 22000f;

        [Header("Detection")]
        [SerializeField, Tooltip("聞き手の周りで海かどうかを調べる円。1行が円1つです。普段は触らなくて大丈夫です")]
        private Ring[] _rings = { new Ring(10f, 3f), new Ring(25f, 2f), new Ring(50f, 1f) };

        [SerializeField, Min(1), Tooltip("1つの円の上で何か所調べるか。増やすほど細かく調べますが、処理が重くなります。目安: 8")]
        private int _pointsPerRing = 8;

        [SerializeField, Min(0f), Tooltip("水面からどれだけ上から下向きに地面を探すか(m)。ステージで一番高い建物より大きくしてください")]
        private float _rayStartHeight = 100f;

        [SerializeField, Tooltip("地面・建物・壁・天井のレイヤー。プレイヤーや小物のレイヤーは外してください")]
        private LayerMask _obstacleMask = Physics.DefaultRaycastLayers;

        [Header("Update")]
        [FormerlySerializedAs("_interval")]
        [SerializeField, Min(0.01f), Tooltip("周りを調べ直す間隔(秒)。小さいほど反応が速くなりますが、処理が重くなります。目安: 0.1")]
        private float _updateInterval = 0.1f;

        [FormerlySerializedAs("_cutoffSmoothSpeed")]
        [SerializeField, Min(0f), Tooltip("こもり具合と広がりが変わる速さ。大きいほどすぐ変わります。目安: 3")]
        private float _smoothSpeed = 3f;

        private SoundPlayer _soundPlayer;
        private AudioLowPassFilter _lowPass;
        private AudioSource _source;
        private Transform _listener;

        private Vector3 _direction;
        private float _currentCutoff;
        private float _targetCutoff;
        private float _targetSpread;
        private float _timer;

        private void Awake()
        {
            _soundPlayer = GetComponent<SoundPlayer>();
            _lowPass = GetComponent<AudioLowPassFilter>();
            _source = GetComponent<AudioSource>();

            // 音源の位置を聞き手に合わせて動かすため、ドップラー効果で音程が揺れないように切る
            _source.dopplerLevel = 0f;
            // 1点から鳴らすと反対の耳に届かず不自然なため、左右に広げる
            _source.spread = _oneSideSpread;
            _targetSpread = _oneSideSpread;

            Camera mainCamera = Camera.main;
            if (mainCamera != null) _listener = mainCamera.transform;
            else
            {
                AudioListener listener = FindAnyObjectByType<AudioListener>();
                if (listener != null) _listener = listener.transform;
            }

            _currentCutoff = _clearCutoff;
            _targetCutoff = _clearCutoff;
            _direction = Vector3.forward;
        }

        private void Update()
        {
            if (_listener == null) return;

            // ポーズ中も海の聞こえ方は変わるので、止まった時間ではなく実際の時間で進める
            _timer += Time.unscaledDeltaTime;
            if (_timer >= _updateInterval)
            {
                _timer -= _updateInterval;
                Evaluate();
            }

            // 耳は周波数を対数で感じるため、対数の上でなめらかに近づける
            float t = 1f - Mathf.Exp(-_smoothSpeed * Time.unscaledDeltaTime);
            _currentCutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(_currentCutoff), Mathf.Log(_targetCutoff), t));
            _lowPass.cutoffFrequency = _currentCutoff;
            _source.spread = Mathf.Lerp(_source.spread, _targetSpread, t);

            // 聞き手が動いても音源が付いてくるように、毎フレーム位置を合わせる
            transform.position = _listener.position + _direction * _sourceDistance;
        }

        // Raycast は 0.1 秒ごとに最大48本(既定の 3円×8点×下向きと遮蔽の2本)をまとめて撃つ。
        // この本数なら1フレームに集中しても十分軽いため、数フレームに分けていない。
        // 円や点を大きく増やして重くなったときは、1フレームに1円ずつ処理する形に分ける。
        private void Evaluate()
        {
            Vector3 listenerPos = _listener.position;
            Vector3 occlusionOrigin = listenerPos + Vector3.up * OcclusionOriginOffset;
            float waterHeight = _waterSurface != null ? _waterSurface.position.y : _waterHeight;
            float totalWeight = 0f;
            float seaWeight = 0f;
            float visibleWeight = 0f;
            float score = 0f;
            Vector3 dirSum = Vector3.zero;

            foreach (Ring ring in _rings)
            {
                float radius = ring.Radius;
                float weight = ring.Weight;
                totalWeight += weight;

                for (int j = 0; j < _pointsPerRing; j++)
                {
                    float angle = j * TwoPi / _pointsPerRing;
                    Vector3 point = listenerPos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;

                    Vector3 rayStart = new Vector3(point.x, waterHeight + _rayStartHeight, point.z);
                    if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, _rayStartHeight + RayExtraLength,
                            _obstacleMask, QueryTriggerInteraction.Ignore)
                        && hit.point.y > waterHeight)
                    {
                        // 水面より上で地面に当たったので陸。海ではないので数えない
                        continue;
                    }

                    Vector3 target = new Vector3(point.x, waterHeight + WaterSurfaceOffset, point.z);
                    seaWeight += weight;

                    if (Physics.Linecast(occlusionOrigin, target, _obstacleMask, QueryTriggerInteraction.Ignore))
                    {
                        score += weight * _behindWallRatio;
                    }
                    else
                    {
                        score += weight;
                        visibleWeight += weight;
                        dirSum += (target - listenerPos).normalized * weight;
                    }
                }
            }

            // 割合をそのまま音量にすると中間が小さく聞こえるため、平方根で持ち上げる。
            // 音量のなめらかな変化は SoundPlayer のフェードに任せる
            float volume = totalWeight > 0f ? Mathf.Sqrt(score / totalWeight) : 0f;
            if (_isShoreOnly) volume *= EvaluateShore(new Vector3(listenerPos.x, waterHeight, listenerPos.z));
            _soundPlayer.Volume = volume;

            // 見えている海が多いほどこもりを弱める
            float openness = seaWeight > 0f ? visibleWeight / seaWeight : 0f;
            _targetCutoff = _muffledCutoff * Mathf.Pow(_clearCutoff / _muffledCutoff, openness);

            // 見えている海が無いときは前の方向のままにする(ゼロ除算を避けるため)
            Vector3 horizontal = new Vector3(dirSum.x, 0f, dirSum.z);
            if (horizontal.sqrMagnitude > MinDirectionSqrMagnitude) _direction = horizontal.normalized;

            // 左右など反対側にも海があると矢印が打ち消し合い、片寄り度が0に近づく。
            // そのときは音源の位置で偏らないよう、両耳に同じ大きさで届く180度まで広げる
            float bias = visibleWeight > 0f ? Mathf.Clamp01(horizontal.magnitude / visibleWeight) : 1f;
            _targetSpread = Mathf.Lerp(FullSpread, _oneSideSpread, bias);
        }

        // 一番近い「水面をまたぐ物」が近いほど1、範囲外なら0を返す。
        // 岸や廃墟の当たり判定は凹んだ形のメッシュが多く最近点を直接求められないため、
        // 水面の高さの薄い箱を段階的に広げ、最初に何かに触れた大きさを距離とみなす
        private float EvaluateShore(Vector3 center)
        {
            for (int i = 1; i <= ShoreSteps; i++)
            {
                float halfSize = _shoreRadius * i / ShoreSteps;
                if (Physics.CheckBox(center, new Vector3(halfSize, ShoreHalfThickness, halfSize), Quaternion.identity,
                        _obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    return 1f - (float)(i - 1) / ShoreSteps;
                }
            }
            return 0f;
        }
    }
}
