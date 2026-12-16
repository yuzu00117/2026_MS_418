using System;
using System.Collections.Generic;
using Aura.Inspector;
using Aura.ObjectInfo;
using UnityEngine;

namespace Aura.Wave
{
    /// @brief ObjectInfo の情報だけで動くビーム。プレイヤーの手からも、フィールドのギミックからも出せる
    /// ・ビームの種類・強さ・届く距離は、撃ち手の本体に 1 つ付けた BeamSourceInfo（B1〜B3）から読む
    ///   プレイヤーの波の切り替え（Select Next Source）は、その BeamSourceInfo の「波の種類」を電磁波⇔超音波に入れ替える
    /// ・止まるか、跳ね返るか、通す（波を当てたまま先へ進む）かは、当たった物の素材（Substance の SubstanceType、O6）で決める。素材の無い物では止まる
    /// ・当たった物に WaveReaction（O3、O4）と ReactionTrigger があれば、ビームを渡す。弱点（WeakPoint、O5）なら強さに倍率を掛ける
    /// ・ビームは、一定の間隔の点（BeamPoint）と点どうしをつなぐ直線で作る。
    ///   点を念力で掴んで動かすと、掴んだ点の前後が曲がる（BeamSourceInfo の Is Bendable がオンのときだけ）
    /// ・撃ち方は「ビーム（点と線）」と「扇（近距離）」の 2 つ（Fire Shape）。ビームは引き金を引いている間ずっと出る
    ///   扇はショットガンのような単発で、引き金を引いた瞬間に 1 発撃つ。正面から「扇の半角（度）」以内の物すべてに、
    ///   波面（見た目では輪の先頭）が届いたときに波を渡す。曲げ・跳ね返りはせず、壁の裏には届かない
    ///   扇で「長押しでしぼむ」と「しぼみきったらビームにする」がオンなら、しぼみきった後はビームを出す（離すと扇に戻る）
    /// ・これは波の実体（当たり判定と、波を渡すこと）だけを受け持つ。見た目は、同じ GameObject に付けた見た目の部品
    ///   （ビームは IBeamWaveView、扇は IFanWaveView）に形を渡して描かせる。部品が無ければ、再生を始めるときに今の見た目
    ///   （BeamLineView、泡の輪の ConeRingView）を足す。見た目の部品を替えても、当たり方は変わらない
    public sealed class WaveEmitter : MonoBehaviour
    {
        private const int MaxReflectionLimit = 16;           ///< Max Reflections に決められる最大の回数
        private const float SurfaceOffset = 0.01f;           ///< 跳ね返った後、次の判定を始める位置を面から離す距離（m）
        private const float MinNormalSqrMagnitude = 0.5f;    ///< 面の法線の長さの 2 乗がこれより小さければ、向きが取れなかったとみなす
        private const float MinTargetSqrDistance = 0.0001f;  ///< 手の先から狙う先までの距離の 2 乗（m^2）がこれより小さければ、向きが決まらないとみなす
        private const float MinSegmentLength = 0.0001f;      ///< 点と線のビームで、これより短い線は当たり判定をしない（m）
        private const float MinPointSpacing = 0.05f;         ///< Point Spacing に決められる最小の間隔（m）
        private const float MinBendRange = 0.1f;             ///< Bend Range に決められる最小の範囲（m）
        private const float BodyLineWidth = 0.01f;           ///< ビームの実体の線（点どうしをつなぐ直線）を見せるときの太さ（m）
        private const float BodyLineWhiteBlend = 0.5f;       ///< ビームの実体の線の色を、ビームの色から白へ寄せる割合
        private const float MinFanShotSpeed = 0.1f;          ///< 「扇の波の速さ（m/s）」に決められる最小の速さ
        private const float MinFanRepeatInterval = 0.1f;     ///< 「押し続けると連射」で撃つ間隔の最小（秒）。クールタイムが 0 でも、毎フレームは撃たない
        private const float DefaultFanHalfAngle = 20.0f;         ///< 「扇の半角（度）」の初期値（泡の輪の見た目に合わせた、押している間ずっと輪を出す出し方）
        private const float DefaultFanCooldownSeconds = 0.12f;   ///< 「扇のクールタイム（秒）」の初期値（同じ出し方）
        private const float DefaultFanShotSpeed = 4.0f;          ///< 「扇の波の速さ（m/s）」の初期値（同じ出し方）
        private const float DefaultFanNarrowDelaySeconds = 2.0f;  ///< 「しぼみ始めるまで（秒）」の初期値
        private const float DefaultFanNarrowSeconds = 2.0f;       ///< 「しぼみきるまで（秒）」の初期値
        private const float DefaultFanNarrowedHalfAngle = 5.0f;   ///< 「しぼみきった半角（度）」の初期値
        private const float DefaultFanNarrowedRange = 15.0f;      ///< 「しぼみきった届く距離（m）」の初期値
        private const float DefaultFanHitRingStartRadius = 0.1f;  ///< 「輪の出たときの半径（m）」の初期値（ConeRingView の出たときの輪の半径と同じ）
        private const float DefaultFanHitRingThickness = 0.15f;   ///< 「輪の太さ（半径に対する割合）」の初期値（ConeRingView の「管の太さ」の既定と同じ）
        private const float MaxFanHitRingThickness = 1.0f;        ///< 「輪の太さ（半径に対する割合）」に決められる最大
        private const float MaxFanHalfAngle = 89.0f;              ///< 「扇の半角（度）」に決められる最大
        private const float DefaultMinAimConvergeDistance = 2.0f; ///< 近距離の壁際で急角度にならないよう、視点向きへ寄せ始める手からの距離（m）
        private const float DefaultMaxAimDeviationAngle = 20.0f;  ///< 視点の向きから発射方向がズレるのを許す最大角度（度）
        private const float MaxAllowedAimDeviationAngle = 90.0f;  ///< 「視点向きからの最大角度（度）」に決められる最大

        [Header("ビームの種類")]
        [InspectorLabel("ビームの情報")]
        [Tooltip("出すビームの情報（BeamSourceInfo。波の種類・強さ・届く距離・念力で曲げられるか）。撃ち手の本体に 1 つ付けておく\n" +
                 "空なら、この GameObject か親に付いた BeamSourceInfo を自動で使う（ふつうは空のままでよい）")]
        [SerializeField] private BeamSourceInfo _source;              ///< 出すビームの情報。空なら自分か親から探す

        [InspectorLabel("入力で波の種類を切り替える")]
        [Tooltip("オンにすると、Select Next Source / Select Previous Source（チームの PlayerController では Q キー／ゲームパッドの LT）で、" +
                 "「ビームの情報」の「波の種類」を電磁波⇔超音波に入れ替える（プレイヤー用）\n" +
                 "オフなら、入力では変わらない（決まった種類だけを出すタレットや敵）。UnityEvent やコードからの Switch Wave Kind と、コードからの Select Wave Kind は、オフでも効く")]
        [SerializeField] private bool _canSwitchWaveKindByInput;      ///< 入力で波の種類を切り替えるか

        [InspectorLabel("（古い形）出せるビーム")]
        [Tooltip("古い形。BeamSourceInfo を付けた子の GameObject を並べ、Select Next Source で上から順に選び直す\n" +
                 "1 つでも入っていると古い形で動き、「ビームの情報」と「入力で波の種類を切り替える」は使わない\n" +
                 "新しい形にするには、撃ち手の本体に BeamSourceInfo を 1 つ付けて、この一覧を空にする（空のときは Inspector に出ない）")]
        [SerializeField] private BeamSourceInfo[] _sources;           ///< （古い形）出せるビーム

        [InspectorLabel("（古い形）今のビームの番号")]
        [Tooltip("古い形の「出せるビーム」の何番目か（0 から数える）。実行中に変えると、そのビームに切り替わる")]
        [SerializeField, Min(0)] private int _sourceIndex;            ///< （古い形）今のビームの番号

        [InspectorLabel("ビームを出したもの")]
        [Tooltip("出したもの。出し始めるときに、BeamSourceInfo の SourceKind に入れる（シートの B5）\n" +
                 "受け手の反応には使わない（受け手は波の種類だけで反応する）")]
        [SerializeField] private BeamSourceKind _sourceKind = BeamSourceKind.Player;  ///< 出したもの

        [InspectorLabel("始めから出し続ける")]
        [Tooltip("オンにすると、始めからビームを出し続ける（フィールドのギミック用）。入力の部品が無くても出る\n" +
                 "Set Trigger Held を UnityEvent から呼ぶと、出す・止めるを切り替えられる\n" +
                 "「撃ち方」が「扇（近距離）」なら、始めに 1 発だけ撃つ（撃ち続けるには「押し続けると連射」をオンにする）")]
        [SerializeField] private bool _isFiringOnStart;               ///< 始めからビームを出し続けるか

        [Header("撃ち方")]
        [InspectorLabel("撃ち方")]
        [Tooltip("波の出し方。実行中に変えてもよい（引き金を引いたままなら、次のフレームから新しい撃ち方で出る）\n" +
                 "ビーム（点と線）: 長射程。引き金を引いている間ずっと出る。素材で跳ね返ったり通ったりし、点を念力で掴んで曲げられる\n" +
                 "扇（近距離）: 低射程・広範囲の単発（ショットガンのように、引き金を引いた瞬間に 1 発撃つ）。「扇の届く距離（m）」の中で、正面から「扇の半角（度）」以内の物すべてに、" +
                 "波面（見た目では輪の先頭）が届いたときに波を渡す。曲げ・跳ね返りはせず、壁の裏には届かない\n" +
                 "切り替えの入力は、ゲームの側から Toggle Fire Shape を呼ぶ（チームの PlayerController では B キー／ゲームパッドの十字キーの上）")]
        [SerializeField] private WaveFireShape _fireShape = WaveFireShape.Beam;  ///< 撃ち方

        [InspectorLabel("扇の届く距離（m）")]
        [Tooltip("扇が届く距離（m）。ビームの届く距離（BeamSourceInfo の「届く距離（m）」）とは別で、扇は近距離の設計。0 なら届かない\n" +
                 "波の種類と強さは、ビームと同じく「ビームの情報」（BeamSourceInfo）から読む")]
        [SerializeField, Min(0.0f)] private float _fanRange = 6.0f;  ///< 扇の届く距離（m）

        [InspectorLabel("扇の半角（度）")]
        [Tooltip("扇の広がりの半分の角度（度）。正面からこの角度以内の物に当たる（例: 20 なら全体で 40 度の円すい）。今の見た目（ConeRingView）の泡の輪も、同じ広がりの円すいに沿って大きくなる\n" +
                 "当たるかは、出る位置から見た「候補のいちばん近い点」の向きで決める（大きい物は、端が扇に入っていても、いちばん近い点が外なら当たらない）")]
        [SerializeField, Range(1.0f, 89.0f)] private float _fanHalfAngle = DefaultFanHalfAngle;  ///< 扇の半角（度）

        [InspectorLabel("扇のクールタイム（秒）")]
        [Tooltip("扇を 1 発撃ってから、次を撃てるまでの時間（秒）。この間に引き金を引き直しても撃たない\n" +
                 "「押し続けると連射」がオン（既定）なら、押している間この間隔で撃ち続ける（既定 0.12 秒。速さ 4 m/s なら、泡の輪がおよそ 0.5 m おきに並ぶ）\n" +
                 "0 なら、引き直すたびに撃てる（連射できる）。実行中に変えてもよい")]
        [SerializeField, Min(0.0f)] private float _fanCooldownSeconds = DefaultFanCooldownSeconds;  ///< 扇を 1 発撃ってから、次を撃てるまでの時間（秒）

        [InspectorLabel("扇の 1 発の量（秒分）")]
        [Tooltip("扇の 1 発で受け手に渡す量を、ビームを当て続ける秒数で表したもの。渡る量は「強さ（1 秒あたり）」（BeamSourceInfo）× これ × 弱点の倍率\n" +
                 "例: 1 なら、強さ 1 の 1 発で、受け手の「動くまでの秒数（強さ 1）」が 1 の物が動く。0.5 なら 2 発要る（受け手の「1 秒で減る量」で、撃つ間に少し減る）\n" +
                 "1 発の中で、同じ受け手には 1 回だけ渡す")]
        [SerializeField, Min(0.0f)] private float _fanShotSeconds = 1.0f;  ///< 扇の 1 発で渡す量（ビームを当て続ける秒数で数える）

        [InspectorLabel("扇の波の速さ（m/s）")]
        [Tooltip("撃った 1 発の波面が進む速さ（m/s）。物に波が渡るのは、波面がその物に届いたとき（遠い物ほど少し遅れる）\n" +
                 "1 発の当たる物は撃った瞬間に決める。撃った後に撃ち手が動いても、波は撃った位置から広がる\n" +
                 "波面が「扇の届く距離（m）」に着くと、その 1 発の当たりは終わる。見た目の部品も、この速さに合わせて描く（今の見た目では、先頭の泡の輪の中心が波面。遅いほど、泡が管のまわりを回るのが見えやすい）")]
        [SerializeField, Min(MinFanShotSpeed)] private float _fanShotSpeed = DefaultFanShotSpeed;  ///< 扇の 1 発の波面が進む速さ（m/s）

        [InspectorLabel("押し続けると連射")]
        [Tooltip("オンにすると（既定）、引き金を引いている間、「扇のクールタイム（秒）」ごとに撃ち続ける。" +
                 "クールタイムが 0.1 秒より短いときは、0.1 秒ごとに撃つ\n" +
                 "押している間ずっと泡の輪を出し、輪が連なって円すいを作る（見た目の部品の「1 発の輪の数」が 1（既定）なら、輪がクールタイムごとに一定の間隔で並ぶ）\n" +
                 "1 発ごとに「扇の 1 発の量（秒分）」を渡すので、受け手にはビームを当て続けるより速く溜まる（「1 発の量 ÷ 撃つ間隔」倍）\n" +
                 "オフなら、引き金を引いた瞬間に 1 発だけ撃つ。次を撃つには引き直す")]
        [SerializeField] private bool _isFanAutoRepeat = true;  ///< 引き金を引いている間、扇を撃ち続けるか

        [InspectorLabel("長押しでしぼむ")]
        [Tooltip("オンにすると、引き金を押し続けている間に撃つ扇が、だんだん細く・遠くまで届くようになる\n" +
                 "押し始めから「しぼみ始めるまで（秒）」の間は、これまでと同じ（「扇の半角（度）」「扇の届く距離（m）」）。" +
                 "その後「しぼみきるまで（秒）」をかけて、撃つ 1 発ごとに半角が「しぼみきった半角（度）」へ狭まり、届く距離が「しぼみきった届く距離（m）」へ伸びる\n" +
                 "1 発の形は撃った瞬間に決まる（撃った後の輪は、その形のまま進む）。離すと元に戻り、次に押したときはまた最初から\n" +
                 "押している間に撃ち続けるのは「押し続けると連射」がオンのとき（オフなら、押した瞬間の 1 発だけなので、しぼまない）\n" +
                 "オフなら、これまでと同じ")]
        [SerializeField] private bool _isFanNarrowingOnHold;  ///< 押し続けると、扇をしぼませて届く距離を伸ばすか

        [InspectorLabel("しぼみ始めるまで（秒）")]
        [Tooltip("「長押しでしぼむ」がオンのとき、押し始めてから、しぼみ始めるまでの時間（秒）。この間は、これまでと同じ形で撃つ")]
        [SerializeField, Min(0.0f)] private float _fanNarrowDelaySeconds = DefaultFanNarrowDelaySeconds;  ///< 押し始めてから、しぼみ始めるまでの時間（秒）

        [InspectorLabel("しぼみきるまで（秒）")]
        [Tooltip("「長押しでしぼむ」がオンのとき、しぼみ始めてから、しぼみきる（「しぼみきった半角（度）」「しぼみきった届く距離（m）」になる）までの時間（秒）\n" +
                 "その間は、時間に合わせて一定の割合で変わる。0 なら、しぼみ始める時に一気に変わる。しぼみきった後は、離すまでその形のまま")]
        [SerializeField, Min(0.0f)] private float _fanNarrowSeconds = DefaultFanNarrowSeconds;  ///< しぼみ始めてから、しぼみきるまでの時間（秒）

        [InspectorLabel("しぼみきった半角（度）")]
        [Tooltip("「長押しでしぼむ」がオンのとき、しぼみきった扇の半角（度）。当たる向きも、泡の輪の大きさも、この角度に合わせる")]
        [SerializeField, Range(1.0f, 89.0f)] private float _fanNarrowedHalfAngle = DefaultFanNarrowedHalfAngle;  ///< しぼみきった扇の半角（度）

        [InspectorLabel("しぼみきった届く距離（m）")]
        [Tooltip("「長押しでしぼむ」がオンのとき、しぼみきった扇の届く距離（m）。当たる距離も、泡の輪が消える所も、この距離に合わせる\n" +
                 "遠くまで届く 1 発ほど長く残るので、輪が同時に 64 個を超えるほど長くすると、古い輪から消える（目安: 届く距離 ÷ 扇の波の速さ ÷ 扇のクールタイム が 60 以下）")]
        [SerializeField, Min(0.0f)] private float _fanNarrowedRange = DefaultFanNarrowedRange;  ///< しぼみきった扇の届く距離（m）

        [InspectorLabel("しぼみきったらビームにする")]
        [Tooltip("「長押しでしぼむ」がオンのとき、しぼみきった後は扇をやめて、ビーム（点と線）を出す。押している間ずっと出し、離すと扇の撃ち方に戻る（次に押したときは、また扇から始まる）\n" +
                 "ビームの届く距離・強さは、ビームと同じく「ビームの情報」（BeamSourceInfo）から読む。ビームの欄（判定の半径、点と線など）も、ビームのときと同じ物を使う\n" +
                 "「撃ち方」の設定は扇のまま変えない（今どちらで出しているかは、コードからは ActiveFireShape で分かる）\n" +
                 "オフなら、これまでと同じ（しぼみきった扇を撃ち続ける）")]
        [SerializeField] private bool _isBeamWhenNarrowed;  ///< しぼみきった後は、扇をやめてビームを出すか

        [InspectorLabel("撃った波が撃ち手についていく")]
        [Tooltip("オンにすると、撃った後の扇の 1 発も、撃ち手の今の位置と向き（「ビームが出る位置」と狙いの向き）を軸に進む。" +
                 "前に歩いても輪が置いていかれず、上下左右を向いても、輪がいつも今の向きにまっすぐ並ぶ（向きを変えると、遠くの輪ほど速く横へ動く）\n" +
                 "当たり方も同じ軸で決める（毎フレーム、今の位置と向きで扇の中の物を集め直し、波面が届いた物に、1 発で 1 回だけ渡す）\n" +
                 "オフなら、これまでと同じ（1 発は撃った位置と向きのまま進み、当たる物は撃った瞬間に決める）")]
        [SerializeField] private bool _isFanFollowingShooter;  ///< 撃った後の扇の 1 発も、撃ち手の今の位置と向きを軸に進めるか

        [InspectorLabel("当たる範囲を輪の太さに合わせる")]
        [Tooltip("オンにすると、扇の当たる範囲を、泡の輪の見た目（ConeRingView）の太さに合わせる。扇が細いとき（「長押しでしぼむ」など）に、輪が触れて見える物にも当たる\n" +
                 "当たる範囲は、狙いの向きに測った深さ d の所で、軸から「（輪の出たときの半径 ＋ d × tan(半角)）×（1 ＋ 輪の太さ）」以内。" +
                 "波面も輪と同じく、狙いの向きに測った深さで進む（扇の端の物にも、輪が触れたときに渡る）\n" +
                 "オフなら、これまでと同じ（撃った位置を先とする円すいの中の物に、撃った位置からの距離で波面が届いたときに渡る）")]
        [SerializeField] private bool _isFanHitMatchingRing;  ///< 扇の当たる範囲を、泡の輪の見た目の太さに合わせるか

        [InspectorLabel("輪の出たときの半径（m）")]
        [Tooltip("「当たる範囲を輪の太さに合わせる」がオンのとき、撃った位置での輪の半径（m）。泡の輪の見た目（ConeRingView）の出たときの半径（0.1 m）に合わせる")]
        [SerializeField, Min(0.0f)] private float _fanHitRingStartRadius = DefaultFanHitRingStartRadius;  ///< 当たる範囲の、撃った位置での輪の半径（m）

        [InspectorLabel("輪の太さ（半径に対する割合）")]
        [Tooltip("「当たる範囲を輪の太さに合わせる」がオンのとき、輪の外側が、輪の半径より何割外まであるか。泡の輪の見た目（ConeRingView）の「管の太さ」に合わせる（既定 0.15）\n" +
                 "0 なら、輪の真ん中の線までで当てる")]
        [SerializeField, Range(0.0f, MaxFanHitRingThickness)] private float _fanHitRingThickness = DefaultFanHitRingThickness;  ///< 当たる範囲の、輪の太さ（輪の半径に対する割合）

        [Header("狙い")]
        [InspectorLabel("ビームが出る位置")]
        [Tooltip("ビームが出る位置（手の先に置いた空の GameObject など）。空なら、この GameObject の位置から出る\n" +
                 "一人称と三人称で手が変わるときは、コードから Muzzle を差し替える\n" +
                 "「狙いを決める視点」が空のときは、この正面（青い矢印の向き）に出す")]
        [SerializeField] private Transform _muzzle;                ///< ビームが出る位置

        [InspectorLabel("狙いを決める視点")]
        [Tooltip("狙いを決める視点（ふつうはカメラ）。その正面で最初に当たる位置へ向けて出すので、画面の中心（照準）に飛ぶ\n" +
                 "空なら、「ビームが出る位置」の正面に出す（ギミックのビームはこちら）")]
        [SerializeField] private Transform _aimOrigin;             ///< 狙いを決める視点

        [InspectorLabel("近距離で視点向きへ寄せる距離（m）")]
        [Tooltip("「狙いを決める視点」を使うとき、手からこの距離（m）より手前の壁や物に当たった場合は、\n" +
                 "カメラの向きへ滑らかに寄せて、壁際で波が急角度に跳ね上がるのを防ぐ。0 なら寄せない")]
        [SerializeField, Min(0.0f)] private float _minAimConvergeDistance = DefaultMinAimConvergeDistance;  ///< 近距離で視点向きへ寄せ始める手からの距離（m）

        [InspectorLabel("視点向きからの最大角度（度）")]
        [Tooltip("「狙いを決める視点」を使うとき、カメラの向きから発射方向がズレるのを許す最大角度（度）。\n" +
                 "壁際や近距離の段差で上・横へ大きく外れるのを防ぐ。90 で制限なし相当")]
        [SerializeField, Range(0.0f, MaxAllowedAimDeviationAngle)] private float _maxAimDeviationAngle = DefaultMaxAimDeviationAngle;  ///< 視点向きから発射方向がズレるのを許す最大角度（度）

                                                                    /// @brief 波が出る位置（手の先）。一人称と三人称で手が変わるときに差し替える
        public Transform Muzzle {
            get => _muzzle != null ? _muzzle : transform;
            set => _muzzle = value;
        }

        /// @brief 狙いを決める視点（カメラ）。null なら Muzzle の正面に撃つ
        public Transform AimOrigin {
            get => _aimOrigin;
            set => _aimOrigin = value;
        }

        [InspectorLabel("当たらない自分の体")]
        [Tooltip("この GameObject とその子のコライダーには、ビームが当たらない（自分の体に当たらないようにする）\n" +
                 "跳ね返って戻ってきたビームは、ここの下のコライダーに当たると止まる\n" +
                 "空なら、この GameObject を使う")]
        [SerializeField] private Transform _ignoreRoot;               ///< この下のコライダーに当たらない。空なら自分

        [InspectorLabel("当たるレイヤー")]
        [Tooltip("ビームが当たるレイヤー。チェックを外したレイヤーの物は、ビームが素通りする")]
        [SerializeField] private LayerMask _hitMask = ~0;             ///< ビームが当たるレイヤー

        [InspectorLabel("トリガーに当たるか")]
        [Tooltip("Is Trigger をオンにしたコライダーに、ビームが当たるか")]
        [SerializeField] private QueryTriggerInteraction _triggerInteraction = QueryTriggerInteraction.Ignore;  ///< トリガーに当たるか

        [Header("ビーム")]
        [InspectorLabel("ビームの判定の半径（m）")]
        [Tooltip("当たり判定の太さ（球の半径、m）。大きいほど、狙いが少しずれても当たる。0 なら太さのない線で判定する")]
        [SerializeField, Min(0.0f)] private float _radius = 0.1f;     ///< 当たり判定の半径（m）

        [InspectorLabel("跳ね返る回数の上限")]
        [Tooltip("1 本のビームが跳ね返る回数の上限（回。1〜16）。この回数だけ跳ね返った後は、次に当たった物で止まる")]
        [SerializeField, Range(1, MaxReflectionLimit)] private int _maxReflections = 8;  ///< 跳ね返る回数の上限

        [Header("点と線")]
        [InspectorLabel("点の間隔（m）")]
        [Tooltip("ビームは、この間隔で並べた見えない点（BeamPoint）と、点どうしをつなぐ直線でできている。当たり判定はこの直線で行い、見た目の波はこの線に沿って流れる\n" +
                 "点は念力で掴める（ふつうの Object と同じく、コライダーと Rigidbody を持つ。念力の側の印は「点のプレハブ」に付ける）。掴んで動かすと、「支点での曲げ方」のとおりに曲がる\n" +
                 "曲げられるのは、今のビームの BeamSourceInfo の「念力で曲げられる」がオンのときだけ（オフでも点は並ぶが、掴めない）\n" +
                 "点どうしの間隔（m。0.05 以上）。狭いほど、曲げたときに直線の集まりがなめらかな曲線に見えるが、点の数と当たり判定の回数が増える\n" +
                 "曲げた所では、曲線に沿ってこの間隔で並べる。跳ね返った位置、支点（掴んだ点）、終わりの位置は、間隔に関係なく途中に入る")]
        [SerializeField, Min(MinPointSpacing)] private float _pointSpacing = 0.5f;  ///< 点どうしの間隔（m）

        [InspectorLabel("支点での曲げ方")]
        [Tooltip("掴んだ点（支点）で、ビームをどう曲げるか。実行中に変えてもよい\n" +
                 "向きを変える: 支点の手前「曲がる範囲（m）」から円の一部のように曲がって支点を通り、その先は曲がった向きのまま真っすぐ進む（当たる先が変わる）\n" +
                 "　離した支点の曲がりは「進んできた向きから見て、どちらへ何度曲がるか」として残る。手前の支点を動かしたり、手前の支点が真っすぐに戻ったりしても、" +
                 "後ろの曲がりはその向きから見て同じだけ曲がる（鎖のように一緒に動く）\n" +
                 "　届く距離は、曲げた後の道のりで数える\n" +
                 "山のように曲げる: 支点の前後「曲がる範囲（m）」だけが山のように曲がり、その外は元の線に戻る（途中の物を避ける。支点が終わりの近くなら、当たる先も変わる）\n" +
                 "　届く距離は、曲げる前の元の線の長さで数える")]
        [SerializeField] private BendMode _bendMode = BendMode.Redirect;  ///< 支点での曲げ方

        [InspectorLabel("曲がる範囲（m）")]
        [Tooltip("曲がる範囲（m。0.1 以上）\n" +
                 "向きを変える: 支点の手前この長さから曲がり始める。短いほど急に、長いほどゆるやかに曲がる（支点を横へ動かしたとき、短いと大きく向きが変わる）\n" +
                 "山のように曲げる: 支点の手前この長さから曲がり始め、支点の先この長さで元の線に戻る\n" +
                 "「山のように曲げる」では、支点どうしはこの半分より近づけられない（近すぎるときは片方だけを使う）")]
        [SerializeField, Min(MinBendRange)] private float _bendRange = 3.0f;  ///< 曲がる範囲（m）

        [InspectorLabel("離した後の曲がり")]
        [Tooltip("掴んだ点を離した後の、ビームの曲がりの扱い。実行中に変えてもよい\n" +
                 "曲がったまま: 離した位置に点が残り、ビームを止めるまで曲がったまま\n" +
                 "しばらくして戻る: 離した後「曲がったままの時間（秒）」の間は曲がったままにし、その後「戻るのにかける時間（秒）」をかけて真っすぐに戻る\n" +
                 "　どこかの点を掴んでいる間は、どの支点も時間を数えない（離すと、すべて同時に続きから数える）。なので、支点は離した順に戻る\n" +
                 "すぐ戻る: 離した瞬間に真っすぐに戻る\n" +
                 "どれでも、ビームを止めると曲がりは消える（掴まれている点は残り、次に出したビームはその点を通る）")]
        [SerializeField] private BendReleaseMode _bendReleaseMode = BendReleaseMode.Keep;  ///< 離した後の曲がりの扱い

        [InspectorLabel("曲がったままの時間（秒）")]
        [Tooltip("離した後、曲がったままにする時間（秒）。「離した後の曲がり」が「しばらくして戻る」のときだけ使う")]
        [SerializeField, Min(0.0f)] private float _bendHoldSeconds = 2.0f;  ///< 離した後、曲がったままにする時間（秒）

        [InspectorLabel("戻るのにかける時間（秒）")]
        [Tooltip("曲がったままの時間の後、真っすぐに戻るまでの時間（秒）。0 なら一度に戻る。「離した後の曲がり」が「しばらくして戻る」のときだけ使う")]
        [SerializeField, Min(0.0f)] private float _bendReturnSeconds = 1.0f;  ///< 真っすぐに戻るまでの時間（秒）

        [InspectorLabel("曲げる間は出す向きを固定")]
        [Tooltip("オンにすると、区間 0（出る位置から最初に跳ね返るまで）の点で曲げている間、ビームを出す向きを、掴んだときの向きのまま止める\n" +
                 "曲げている間とは、掴んでいる間と、離した後も曲がりが残っている間（「曲がったまま」ならビームを止めるまで）。真っすぐに戻っている間は、今の狙いへ少しずつ戻す\n" +
                 "カメラについて掴んだ物を動かす念力（Phononkinesis）で自分のビームを掴むと、カメラと一緒に元の線も回るので曲がらない。止めると、カメラを回した分だけ曲がる\n" +
                 "「狙いを決める視点の候補」が空のギミックのビームは、もともと向きが動かないので、どちらでも同じ")]
        [SerializeField] private bool _isAimLockedWhileHeld = true;  ///< 区間 0 の点で曲げている間、ビームを出す向きを止めるか

        [InspectorLabel("点を掴める半径（m）")]
        [Tooltip("点を掴める大きさ（球のコライダーの半径、m）。大きいほど、狙いが少しずれても掴める\n" +
                 "「点のプレハブ」にコライダーがあるときは、そのコライダーの大きさになり、これは使わない（コライダーが無ければ、この半径の球のトリガーを足す）")]
        [SerializeField, Min(0.01f)] private float _pointRadius = 0.3f;  ///< 点を掴める大きさ（球のコライダーの半径、m）

        [InspectorLabel("プレハブなしの点のレイヤー")]
        [Tooltip("「点のプレハブ」が空のときに作る点のレイヤー（プレハブを使うときは、プレハブのレイヤーになる）\n" +
                 "このプロジェクトは、トリガーのコライダーにもレイが当たる設定。念力の側が点を掴まない間は、そのレイを点がさえぎるので、" +
                 "念力の側の当たるレイヤーから、このレイヤーを外しておく（プレハブなしの点は PhononkinesisTarget を持たないので、Phononkinesis では掴めない）")]
        [SerializeField] private int _pointLayer;  ///< プレハブなしで作る点のレイヤー

        [InspectorLabel("点のプレハブ")]
        [Tooltip("点を作るときのプレハブ（任意）。念力の側で必要な部品（Phononkinesis の PhononkinesisTarget など）を付けておく\n" +
                 "足りない部品は作るときに足す: Rigidbody（Is Kinematic オン、Use Gravity オフにする）、コライダー（無ければ「点を掴める半径（m）」の球のトリガー）、BeamPoint\n" +
                 "空なら、球のトリガーのコライダー、Rigidbody、BeamPoint だけを持つ見えない Object を作る（念力の側の印が無いので、Phononkinesis では掴めない）。実行中に変えると、新しく作る点から効く")]
        [SerializeField] private GameObject _pointPrefab;  ///< 点を作るときのプレハブ。空なら見えない球を作る

        [InspectorLabel("点をつなぐ線を見せる")]
        [Tooltip("オンにすると、ビームの実体の線（点どうしをつなぐ直線）を、見た目の部品とは別に細い線で見せる（確かめる用。見た目の部品を替えても出る）\n" +
                 "点そのものは、Scene ビューに印（水色: 掴める点、灰: 掴めない点、橙: 支点、赤: 掴まれている支点）で出る")]
        [SerializeField] private bool _isBodyLineVisible;  ///< ビームの実体の線を見せるか（確かめる用）

        // 有効な WaveEmitter の一覧。毎フレーム FindObjectsByType で探さずに全部を見たい物（WaveHitboxDebugger）のために持つ
        private static readonly List<WaveEmitter> ActiveList = new List<WaveEmitter>();  ///< 有効な（OnEnable 済みの）この部品

        private readonly List<InfoBeamHit> _lastHits = new List<InfoBeamHit>();                ///< このフレームで波を渡した物（渡した順）
        private readonly HashSet<ReactionTrigger> _deliveredTriggers = new HashSet<ReactionTrigger>();  ///< このフレームで、もうビームを渡した受け手
        private readonly List<RaycastHit> _passedHits = new List<RaycastHit>();          ///< 当たり判定で素通りした「通す」の物（近い順）。BeamPhysics.TryCast が入れる
        private readonly HashSet<Collider> _passedColliders = new HashSet<Collider>();  ///< このフレームで、もう波を渡した「通す」の物（隣の線で同じ物に当たっても、1 回だけ渡す）
        private readonly List<FanWaveShot> _fanShots = new List<FanWaveShot>();  ///< 扇の 1 発（波面が進んでいるものと、使い回すために取っておくもの）
        private readonly List<IBeamWaveView> _beamViews = new List<IBeamWaveView>();  ///< ビームの見た目の部品（同じ GameObject に付いている物）
        private readonly List<IFanWaveView> _fanViews = new List<IFanWaveView>();     ///< 扇の見た目の部品（同じ GameObject に付いている物）
        private readonly List<WaveFireEffect> _fireEffects = new List<WaveFireEffect>();  ///< エフェクトの部品（同じ GameObject に付いている物）。エフェクトを出す段階では、見た目の部品を隠す
        private InfoBeamLine _bodyLine;      ///< ビームの実体の線（確かめる用。見た目の部品とは別）
        private bool _isBeamShown;           ///< ビームの見た目の部品に、ビームを描かせているか（止めたときに 1 回だけ消させるため）
        private BeamPointChain _chain;       ///< 点と線のビームの点と曲げ方。Chain から使う
        private Vector3 _lockedAimDirection; ///< 止めているビームを出す向き（Is Aim Locked While Held）
        private bool _hasLockedAim;          ///< ビームを出す向きを止めているか
        private int _appliedSourceIndex;     ///< 最後に反映したビームの番号。Inspector での変更に気付くために持つ
        private WaveFireShape _appliedFireShape;  ///< 最後に反映した撃ち方。Inspector での変更に気付くために持つ
        private BeamSourceInfo _foundSource; ///< 「ビームの情報」が空のときに、自分か親から見つけた BeamSourceInfo
        private bool _isTriggerHeld;         ///< 引き金を引いているか
        private bool _isFanShotRequested;    ///< 引き金を引いた瞬間か。扇では、次の LateUpdate で 1 発撃つ
        private float _lastFanShotTime = float.NegativeInfinity;  ///< 扇を最後に撃った時刻
        private bool _isBeamViewHidden;      ///< ほかの部品が、ビームの見た目を隠しているか（IsBeamViewHidden）
        private bool _isBendBlocked;         ///< ほかの部品が、念力で掴むのを止めているか（IsBendBlocked）
        private float _triggerHeldStartTime; ///< 引き金を引き始めた時刻（「長押しでしぼむ」で、押している時間を数える）
        private readonly FanShotAnchor _fanAnchor = new FanShotAnchor();  ///< 撃ち手の今の出る位置と向き（「撃った波が撃ち手についていく」の 1 発が読む）
        private bool _hasFanAnchor;          ///< _fanAnchor に、撃ち手の位置と向きを 1 回でも書いたか
        private float _fanAnchorForwardMove; ///< このフレームに撃ち手が狙いの向きへ進んだ距離（m。下がったら負）。ついていく 1 発の当たりで使う
        private static readonly Comparison<FanTarget> ByTargetDistance = (a, b) => a.Hit.distance.CompareTo(b.Hit.distance);  ///< 扇の中の物を、出る位置から近い順に並べる
        private readonly List<FanTarget> _fanTargets = new List<FanTarget>();  ///< ついていく 1 発のために、このフレームで集めた扇の中の物（出る位置から近い順）

        /// @brief 扇の中で当たる物 1 つ（遮蔽を確かめた当たりと、撃つ向きからの角度）
        private readonly struct FanTarget
        {
            public FanTarget(in RaycastHit hit, float angle)
            {
                Hit = hit;
                Angle = angle;
            }

            /// @brief 当たり（distance は出る位置からの距離）
            public RaycastHit Hit { get; }

            /// @brief 当たるのに要る半角（度）。1 発の半角がこれ以上なら当たる
            /// ふつうは撃つ向きから見た角度。「当たる範囲を輪の太さに合わせる」なら、輪がその物に届くのに要る半角
            public float Angle { get; }
        }

        /// @brief （古い形）出せるビームを選び直した後に起きる
        public event Action<BeamSourceInfo> SourceChanged;

        /// @brief 波の種類を入れ替えた後に起きる
        public event Action<WaveKind> WaveKindChanged;

        /// @brief 撃ち方を切り替えた後に起きる
        public event Action<WaveFireShape> FireShapeChanged;

        /// @brief 有効な WaveEmitter の一覧（OnEnable で入り、OnDisable で外れる。読み込んでいるすべてのシーンの分）
        /// 毎フレーム FindObjectsByType で探さずに済むように持つ（WaveHitboxDebugger が使う）。一覧を変えないこと
        public static IReadOnlyList<WaveEmitter> ActiveEmitters => ActiveList;

        /// @brief 今のビームの情報（BeamSourceInfo）。無ければ null
        /// 古い形の「出せるビーム」に入っていればその今の番号のもの、空なら「ビームの情報」（それも空なら自分か親から見つけたもの）
        public BeamSourceInfo CurrentSource
        {
            get
            {
                if (HasSources)
                {
                    return _sources[_sourceIndex];
                }
                return _source != null ? _source : _foundSource;
            }
        }

        /// @brief （古い形）今のビームの番号
        public int SourceIndex => _sourceIndex;

        /// @brief （古い形）出せるビームの数
        public int SourceCount => _sources != null ? _sources.Length : 0;

        /// @brief 入力（Select Next Source / Select Previous Source）で波の種類を入れ替えるか
        public bool CanSwitchWaveKindByInput
        {
            get => _canSwitchWaveKindByInput;
            set => _canSwitchWaveKindByInput = value;
        }

        /// @brief 撃ち方（ビーム/扇）。変えると今のビームを片付け、引き金を引いたままなら次のフレームから新しい撃ち方で出る
        /// 扇は引いた瞬間に撃つので、引いたまま扇に変えても撃たない（「押し続けると連射」がオンなら撃つ）。撃った後の扇の輪は、変えても最後まで進む
        public WaveFireShape FireShape
        {
            get => _fireShape;
            set
            {
                _fireShape = value;
                ApplyFireShape();
            }
        }

        /// @brief 今の撃ち方の段階（扇／しぼんでいる扇／ビーム）。エフェクトの部品（WaveFireEffect）などが、段階ごとに見た目を切り替えるのに使う
        /// 引き金を引いていないときは、引いたときの最初の段階（「撃ち方」が扇なら扇、ビームならビーム）を返す
        public WaveFireStage CurrentFireStage
        {
            get
            {
                if (_fireShape == WaveFireShape.Beam)
                {
                    return WaveFireStage.Beam;
                }
                float narrowRate = GetFanNarrowRate(Time.time);
                if (narrowRate <= 0.0f)
                {
                    return WaveFireStage.Fan;
                }
                return narrowRate >= 1.0f && _isBeamWhenNarrowed ? WaveFireStage.Beam : WaveFireStage.Narrowing;
            }
        }

        /// @brief 今実際に出している撃ち方。「撃ち方」が扇でも、「しぼみきったらビームにする」でしぼみきった後はビーム
        public WaveFireShape ActiveFireShape => CurrentFireStage == WaveFireStage.Beam ? WaveFireShape.Beam : WaveFireShape.Fan;

        /// @brief 今の撃ち方で波を出す向き（狙いの向き）を返す。視点があれば、視点の正面で当たる位置へ「ビームが出る位置」から向ける
        /// 届く距離は、今の段階の物（ビームなら「ビームの情報」の届く距離、扇なら、しぼんだ分も含めた扇の届く距離）で狙う
        public Vector3 GetFireDirection()
        {
            return GetAimDirection(Muzzle, GetCurrentRange());
        }

        /// @brief 今の撃ち方で狙っている先（「ビームが出る位置」から狙いの向きに進んで、最初に当たる位置）を返す
        /// HUD のビーム用カーソルが、ビームの当たる先を画面に出すのに使う。跳ね返りや念力での曲がりは見ない
        /// ビームのときは「ビームの判定の半径」の太さで当たりを調べるので、実際のビームと同じ所で当たる
        /// @param point 当たった位置。当たらなければ、届く距離の先
        /// @return 届く距離の中で何かに当たれば true
        public bool TryGetAimPoint(out Vector3 point)
        {
            Transform muzzle = Muzzle;
            float range = GetCurrentRange();
            Vector3 direction = GetAimDirection(muzzle, range);
            float radius = ActiveFireShape == WaveFireShape.Beam ? _radius : 0.0f;
            if (BeamPhysics.TryCast(muzzle.position, direction, radius, range, _hitMask, _triggerInteraction, IgnoreRoot, out RaycastHit hit))
            {
                // 太さのある判定が出だしから物に重なっていると、当たった位置が原点（0, 0, 0）で返るので、出る位置を使う
                point = hit.distance > 0.0f ? hit.point : muzzle.position;
                return true;
            }
            point = muzzle.position + direction * range;
            return false;
        }

        // 今の段階の届く距離。ビームなら「ビームの情報」の届く距離、扇なら、しぼんだ分も含めた扇の届く距離
        private float GetCurrentRange()
        {
            if (ActiveFireShape == WaveFireShape.Beam)
            {
                BeamSourceInfo source = CurrentSource;
                return source != null ? source.Range : 0.0f;
            }
            return Mathf.Lerp(_fanRange, _fanNarrowedRange, GetFanNarrowRate(Time.time));
        }

        /// @brief 引き金を引いていて、撃てる状態か（波の種類が決まっていて、この部品が有効か）
        /// ビームなら、出している最中。扇は 1 発ずつ撃つので、引いているかだけを表す（撃った 1 発の波面は IsFanShotFlying）
        public bool IsFiring => _isTriggerHeld && CurrentType != null && isActiveAndEnabled;

        /// @brief 撃った扇の波面が、まだ進んでいるか（波面が届く距離に着いて、すべての当たりに波を渡すまで）
        /// 見た目の部品の輪などは、これが false になった後も少し残ることがある
        public bool IsFanShotFlying
        {
            get
            {
                foreach (FanWaveShot shot in _fanShots)
                {
                    if (shot.IsActive)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        /// @brief このフレームで波を渡した物（渡した順）。ビームが当たった物と、扇の 1 発の輪の先頭が届いた物。無ければ空
        public IReadOnlyList<InfoBeamHit> LastHits => _lastHits;

        /// @brief ビームの当たり判定の球の半径（m）。「ビームの判定の半径（m）」
        public float BeamHitRadius => _radius;

        /// @brief 今出しているビームの実体の線の点（出る位置から終わりの位置まで）。当たり判定は、この線に沿って
        /// BeamHitRadius の球を動かして行っている。出していないときは空。中身は次のフレームで変わるので、このフレームの間だけ使う
        public IReadOnlyList<Vector3> BeamCorners => _isBeamShown && _chain != null ? _chain.Positions : Array.Empty<Vector3>();

        /// @brief 撃った扇の 1 発のうち、波面が進んでいるものの情報を集める（確かめる用の表示などに使う）
        /// @param results 入れる先。空にしてから入れる
        public void GetFlyingFanShots(List<FanShotInfo> results)
        {
            results.Clear();
            foreach (FanWaveShot shot in _fanShots)
            {
                if (shot.IsActive)
                {
                    results.Add(shot.Info);
                }
            }
        }

        /// @brief この下のコライダーには、ビームが当たらない
        public Transform IgnoreRoot => _ignoreRoot != null ? _ignoreRoot : transform;

        /// @brief 点と線のビームの点。出る位置から順に並び、最後が終わりの位置。跳ね返った位置と支点（掴んだ点）は、順番どおりの位置に入る
        /// ビームを出していないときは空
        public IReadOnlyList<BeamPoint> Points => _chain != null ? _chain.Points : System.Array.Empty<BeamPoint>();

        /// @brief 点と線のビームの、今ある支点（掴まれている点と、離された後も曲げている点）の数
        public int AnchorCount => _chain != null ? _chain.AnchorCount : 0;

        /// @brief 点どうしの間隔（m）。点と線のビームで使う
        public float PointSpacing
        {
            get => _pointSpacing;
            set => _pointSpacing = Mathf.Max(MinPointSpacing, value);
        }

        /// @brief 支点での曲げ方。点と線のビームで使う
        public BendMode BendMode
        {
            get => _bendMode;
            set => _bendMode = value;
        }

        /// @brief 曲がる範囲（m）。点と線のビームで使う
        public float BendRange
        {
            get => _bendRange;
            set => _bendRange = Mathf.Max(MinBendRange, value);
        }

        /// @brief 掴んだ点を離した後の、曲がりの扱い。点と線のビームで使う
        public BendReleaseMode BendReleaseMode
        {
            get => _bendReleaseMode;
            set => _bendReleaseMode = value;
        }

        /// @brief ほかの部品が、ビームの見た目を隠すか。実行中にコードから切り替える（Inspector には出さない。既定はオフ＝今までどおり）
        /// オンの間は、見た目の部品（IBeamWaveView）にビームを描かせず消させる。見た目の「見せ方」に関係なく隠すので、見せる範囲（エコーなど）がビームに触れても見えない
        /// 見た目だけを変える。当たり判定と、受け手に波を渡すことは変わらない（エコーで実体化するまで見えないタレットなど。EchoMaterializedBeam が切り替える）
        public bool IsBeamViewHidden
        {
            get => _isBeamViewHidden;
            set => _isBeamViewHidden = value;
        }

        /// @brief ほかの部品が、念力で掴むのを止めるか。実行中にコードから切り替える（Inspector には出さない。既定はオフ＝今までどおり）
        /// オンの間は、BeamSourceInfo の「念力で曲げられる」がオンでも、曲げられないときと同じに扱う（点は並ぶが、新しくは掴めない）
        /// オンにしたときに念力で掴まれている点は離さない。その点は、念力で離されるまで掴まれたままで、ビームも曲がったまま動かせる
        public bool IsBendBlocked
        {
            get => _isBendBlocked;
            set => _isBendBlocked = value;
        }

        /// @brief 古い形の「出せるビーム」に入っているか（入っていれば、古い形で動く）
        private bool HasSources => _sources != null && _sources.Length > 0;

        private BeamPointChain Chain => _chain ??= new BeamPointChain(this);

        private WaveType CurrentType
        {
            get
            {
                BeamSourceInfo source = CurrentSource;
                return source != null ? source.WaveType : null;
            }
        }

        //============================================================
        // 公開の操作
        //============================================================

        /// @brief 引き金の状態を伝える。入力の部品から毎フレーム呼んでよい。ビームは押している間出す
        /// 扇は、押した瞬間に 1 発撃つ（「押し続けると連射」がオンなら、押している間「扇の次を撃てるまで（秒）」ごとに撃つ）
        /// ギミックのビームなら、UnityEvent（スイッチの On Activated など）から呼んで、出す・止めるを切り替える
        /// @param isHeld 引き金を引いているか
        [ShowInEventMenu]
        public void SetTriggerHeld(bool isHeld)
        {
            if (_isTriggerHeld == isHeld)
            {
                return;
            }
            _isTriggerHeld = isHeld;
            if (isHeld)
            {
                MarkSourceKind();
                _triggerHeldStartTime = Time.time;
                // 扇は、次の LateUpdate で（カメラと手が動いた後の狙いで）撃つ。それまでに離しても撃つ
                // 無効な間に引いた分は、有効になったときに撃たない
                _isFanShotRequested = isActiveAndEnabled;
            }
            else
            {
                StopBeam();
            }
        }

        /// @brief 入力からの波の切り替え（チームの PlayerController では Q キー）
        /// 「入力で波の種類を切り替える」がオンなら、「ビームの情報」の波の種類を電磁波⇔超音波に入れ替える
        /// 古い形の「出せるビーム」に入っていれば、次のビームに選び直す（最後の次は最初に戻る）
        public void SelectNextSource()
        {
            if (HasSources)
            {
                SelectSource((_sourceIndex + 1) % _sources.Length);
            }
            else if (_canSwitchWaveKindByInput)
            {
                SwitchWaveKind();
            }
        }

        /// @brief 入力からの波の切り替え（逆回り）。波の種類は 2 つなので、新しい形では Select Next Source と同じ
        /// 古い形の「出せるビーム」に入っていれば、前のビームに選び直す（最初の前は最後に戻る）
        public void SelectPreviousSource()
        {
            if (HasSources)
            {
                SelectSource((_sourceIndex - 1 + _sources.Length) % _sources.Length);
            }
            else if (_canSwitchWaveKindByInput)
            {
                SwitchWaveKind();
            }
        }

        /// @brief 「ビームの情報」の波の種類を、電磁波⇔超音波で入れ替える。UnityEvent からも呼べる（戻り値が無いので、メニューに出る）
        /// 「入力で波の種類を切り替える」がオフでも効く。古い形の「出せるビーム」で動いているときは何もしない
        [ShowInEventMenu]
        public void SwitchWaveKind()
        {
            BeamSourceInfo source = CurrentSource;
            if (HasSources || source == null)
            {
                return;
            }
            SelectWaveKind(source.WaveKind == WaveKind.Electromagnetic ? WaveKind.Ultrasound : WaveKind.Electromagnetic);
        }

        /// @brief 「ビームの情報」の波の種類を、指定した種類にする。コードから呼ぶ（引数が選択肢なので、UnityEvent のメニューには出ない）
        /// 「入力で波の種類を切り替える」がオフでも効く。古い形の「出せるビーム」で動いているときは何もしない
        /// @param kind 波の種類
        /// @return 種類が変わったら true（もともとその種類なら false）
        public bool SelectWaveKind(WaveKind kind)
        {
            BeamSourceInfo source = CurrentSource;
            if (HasSources || source == null || source.WaveKind == kind)
            {
                return false;
            }
            source.WaveKind = kind;
            WaveKindChanged?.Invoke(kind);
            return true;
        }

        /// @brief （古い形）番号を指定して、「出せるビーム」を選び直す
        /// @param index ビームの番号
        /// @return 切り替えたら true。範囲の外か、新しい形で動いているときは false
        public bool SelectSource(int index)
        {
            if (!HasSources || index < 0 || index >= _sources.Length)
            {
                return false;
            }
            _sourceIndex = index;
            ApplySourceIndex();
            return true;
        }

        /// @brief 撃ち方をビーム⇔扇で入れ替える。入力の部品や UnityEvent から呼ぶ
        [ShowInEventMenu]
        public void ToggleFireShape()
        {
            FireShape = _fireShape == WaveFireShape.Beam ? WaveFireShape.Fan : WaveFireShape.Beam;
        }

        /// @brief 見た目の部品（IBeamWaveView、IFanWaveView）を、この GameObject から集め直す
        /// 再生を始めるときに集めるので、ふつうは呼ばなくてよい。再生中に見た目の部品を足したり外したりしたときに呼ぶ
        /// （有効・無効の切り替えだけなら、呼ばなくても効く）
        public void RefreshViews()
        {
            GetComponents(_beamViews);
            GetComponents(_fanViews);
            GetComponents(_fireEffects);
        }

        /// @brief ビームの曲がり（すべての支点）を即座にリセットして真っすぐに戻す
        public void ResetBend()
        {
            _chain?.ClearAnchors();
            _hasLockedAim = false;
        }

        //============================================================
        // Unity のメッセージ
        //============================================================

        private void Awake()
        {
            _bodyLine = InfoBeamLine.Create("InfoBeamBody", transform, null);
            _bodyLine.Hide();
            AddDefaultViews();
            RefreshViews();
            _sourceIndex = HasSources ? Mathf.Clamp(_sourceIndex, 0, _sources.Length - 1) : 0;
            _appliedSourceIndex = _sourceIndex;
            _appliedFireShape = _fireShape;
            // 「ビームの情報」が空なら、自分か親に付いた BeamSourceInfo を使う（子は探さない）
            _foundSource = GetComponentInParent<BeamSourceInfo>();
        }

        private void OnDestroy()
        {
            _chain?.Dispose();
        }

        private void Start()
        {
            if (_isFiringOnStart)
            {
                SetTriggerHeld(true);
            }
        }

        private void OnEnable()
        {
            ActiveList.Add(this);
        }

        private void OnDisable()
        {
            ActiveList.Remove(this);
            StopBeam();
            // 撃った扇の波も止め（まだ届いていない物には渡さない）、見た目の部品に消させる
            foreach (FanWaveShot shot in _fanShots)
            {
                shot.End();
            }
            foreach (IFanWaveView view in _fanViews)
            {
                if (IsAlive(view))
                {
                    view.ClearFanShots();
                }
            }
            _isFanShotRequested = false;
        }

        // domain reload を切っていると、前の再生の一覧が残るので、再生を始めるたびに空にする
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveList.Clear();
        }

        private void Update()
        {
            // Inspector で実行中に変えた値を反映する
            if (_sourceIndex != _appliedSourceIndex)
            {
                _sourceIndex = HasSources ? Mathf.Clamp(_sourceIndex, 0, _sources.Length - 1) : 0;
                ApplySourceIndex();
            }
            if (_fireShape != _appliedFireShape)
            {
                ApplyFireShape();
            }
        }

        private void LateUpdate()
        {
            // カメラと手が動いた後に、波の判定と見た目を合わせる
            _lastHits.Clear();
            // 「しぼみきったらビームにする」なら、扇でもしぼみきった後はビームを出す
            WaveFireShape activeShape = ActiveFireShape;
            if (activeShape == WaveFireShape.Beam && IsFiring)
            {
                UpdateBeam(Time.deltaTime);
            }
            else
            {
                StopBeam();
            }

            // 扇は、引いた瞬間に、クールタイムが過ぎていれば 1 発撃つ
            // 連射なら、引いている間もクールタイムごとに撃つ（0.1 秒より短い間隔にはしない）
            float sinceLastFanShot = Time.time - _lastFanShotTime;
            bool isPressShot = _isFanShotRequested && sinceLastFanShot >= _fanCooldownSeconds;
            bool isRepeatShot = _isFanAutoRepeat && _isTriggerHeld
                && sinceLastFanShot >= Mathf.Max(_fanCooldownSeconds, MinFanRepeatInterval);
            bool isShotRequested = _isFanShotRequested;
            _isFanShotRequested = false;
            _fanAnchorForwardMove = 0.0f;
            if (_isFanFollowingShooter)
            {
                // ついていく 1 発は、撃つ前と進める前に、撃ち手の今の位置と向きを書き直しておく
                UpdateFanAnchor();
            }
            if (activeShape == WaveFireShape.Fan && (isPressShot || isRepeatShot) && CurrentType != null)
            {
                FireFanShot(GetFanShotStartTime(isShotRequested));
            }
            UpdateFanShots();
        }

        //============================================================
        // 内部の処理
        //============================================================

        private void UpdateBeam(float deltaTime)
        {
            BeamSourceInfo source = CurrentSource;
            Transform muzzle = Muzzle;
            float range = source.Range;
            Vector3 direction = GetAimDirection(muzzle, range);
            float energy = source.EnergyPerSecond * deltaTime;
            TraceChainBeam(source, muzzle.position, direction, range, energy);

            // 受け手の処理でビームが止められた（この部品が無効にされたなど）ときは、見た目を出し直さない
            // 止められた後に並べ直した点も、片付け直す
            if (!IsFiring)
            {
                _chain?.Stop();
                return;
            }

            // 見た目は、見た目の部品に実体の線の形を渡して描かせる
            WaveType type = source.WaveType;
            BeamPointChain chain = Chain;
            var frame = new BeamWaveFrame(chain.Positions, chain.FadingCorners, muzzle.up, type);
            bool isHiddenByEffect = IsViewHiddenByEffect(WaveFireStage.Beam, source.WaveKind);
            foreach (IBeamWaveView view in _beamViews)
            {
                if (!IsEnabled(view))
                {
                    continue;
                }
                // ほかの部品が隠している間と、エフェクトの部品がビームのエフェクトを出している間は、描かせずに消させる
                // （当たり判定と波を渡すことは、上で済ませている）
                if (_isBeamViewHidden || isHiddenByEffect)
                {
                    view.HideBeam();
                }
                else
                {
                    view.DrawBeam(frame);
                }
            }
            _isBeamShown = true;
            if (_isBodyLineVisible)
            {
                _bodyLine.DrawStraight(chain.Positions, Color.Lerp(type.Color, Color.white, BodyLineWhiteBlend), BodyLineWidth);
            }
            else
            {
                _bodyLine.Hide();
            }
        }

        /// @brief 扇の 1 発の、撃った時刻を決める
        /// 連射の 2 発目からは「前の 1 発の時刻 ＋ 撃つ間隔」にする（フレームの区切りまで待って遅れた分を含めない）。
        /// 泡の輪の位置はこの時刻から決まるので、フレームの速さによらず、輪が同じ間隔で並ぶ
        /// 引いた瞬間の 1 発と、間隔の 1 つ分より大きく遅れたとき（重いフレームの後など）は、今の時刻にする
        /// @param isShotRequested 引き金を引いた瞬間か
        /// @return 撃った時刻（Time.time と同じ物差し。今の時刻か、それより少し前）
        private float GetFanShotStartTime(bool isShotRequested)
        {
            float now = Time.time;
            float interval = Mathf.Max(_fanCooldownSeconds, MinFanRepeatInterval);
            float scheduled = _lastFanShotTime + interval;
            if (isShotRequested || now - scheduled >= interval)
            {
                return now;
            }
            return Mathf.Min(scheduled, now);
        }

        /// @brief 「長押しでしぼむ」で、撃つ 1 発がどれだけしぼんでいるかを返す
        /// オフのとき、引き金を引いていないとき、押し始めから「しぼみ始めるまで（秒）」の間は 0（これまでと同じ形）。
        /// その後「しぼみきるまで（秒）」をかけて 1 まで一定の割合で増え、1 になったらそのまま
        /// @param shotTime 撃った時刻（GetFanShotStartTime で決めた物）
        /// @return 0（これまでの形）〜 1（しぼみきった形）
        private float GetFanNarrowRate(float shotTime)
        {
            if (!_isFanNarrowingOnHold || !_isTriggerHeld)
            {
                return 0.0f;
            }
            float narrowingTime = shotTime - _triggerHeldStartTime - _fanNarrowDelaySeconds;
            if (narrowingTime <= 0.0f)
            {
                return 0.0f;
            }
            return _fanNarrowSeconds > 0.0f ? Mathf.Clamp01(narrowingTime / _fanNarrowSeconds) : 1.0f;
        }

        /// @brief 扇を 1 発撃つ。撃った瞬間の狙いで、扇の中で当たる物を集めておく。波を渡すのは、波面が届いたとき（UpdateFanShots）
        /// 見た目の部品には、撃った 1 発の情報を渡す（その後の見た目は、部品が自分で進める）
        /// @param startTime 撃った時刻（GetFanShotStartTime で決めた物）
        private void FireFanShot(float startTime)
        {
            BeamSourceInfo source = CurrentSource;
            Transform muzzle = Muzzle;
            float narrowRate = GetFanNarrowRate(startTime);
            float range = Mathf.Lerp(_fanRange, _fanNarrowedRange, narrowRate);
            float halfAngle = Mathf.Lerp(_fanHalfAngle, _fanNarrowedHalfAngle, narrowRate);
            float speed = Mathf.Max(MinFanShotSpeed, _fanShotSpeed);
            FanShotInfo info;
            if (_isFanFollowingShooter)
            {
                // ついていく 1 発は、位置と向きを撃ち手の今の値（_fanAnchor）から読む。当たる物は、進めながら毎フレーム集める（UpdateFanShots）
                info = new FanShotInfo(_fanAnchor.Origin, _fanAnchor.Direction, _fanAnchor.Up, range, halfAngle,
                    speed, startTime, source.WaveType, _fanAnchor);
            }
            else
            {
                Vector3 direction = GetAimDirection(muzzle, range);
                info = new FanShotInfo(muzzle.position, direction, muzzle.up, range, halfAngle, speed, startTime, source.WaveType);
            }
            FanWaveShot shot = GetIdleFanShot();
            shot.Begin(info, source.EnergyPerSecond * _fanShotSeconds);
            if (!info.IsFollowing)
            {
                CollectFanHits(shot);
            }
            _lastFanShotTime = startTime;
            // エフェクトの部品が、今の段階（扇／しぼんでいる扇）のエフェクトを出しているなら、見た目の部品に 1 発を渡さない
            if (IsViewHiddenByEffect(narrowRate > 0.0f ? WaveFireStage.Narrowing : WaveFireStage.Fan, source.WaveKind))
            {
                return;
            }
            foreach (IFanWaveView view in _fanViews)
            {
                if (IsEnabled(view))
                {
                    view.ShowFanShot(info);
                }
            }
        }

        /// @brief 撃った扇の 1 発を進める。波面が届いた物に、近い順に波を渡す
        /// 撃ち手についていく 1 発は、このフレームの撃ち手の位置と向きで扇の中の物を集め直し（すべてのついていく 1 発で 1 回）、
        /// 波面より手前にあって、まだ渡していない物に渡す
        /// 波面が届く距離に着き、渡す物も残っていなければ、その 1 発を終える（見た目の部品の輪などは、部品が自分で消す）
        private void UpdateFanShots()
        {
            bool hasGatheredTargets = false;
            foreach (FanWaveShot shot in _fanShots)
            {
                if (!shot.IsActive)
                {
                    continue;
                }
                FanShotInfo info = shot.Info;
                float frontDistance = info.GetFrontDistance(Time.time);
                if (info.IsFollowing)
                {
                    if (!hasGatheredTargets)
                    {
                        GatherFollowingFanTargets();
                        hasGatheredTargets = true;
                    }
                    DeliverFollowingFanHits(shot, Mathf.Min(frontDistance, info.Range));
                }
                else
                {
                    while (shot.TryTakeArrivedHit(frontDistance, out RaycastHit hit))
                    {
                        // 届く前に消えた物には渡さない
                        if (hit.collider != null)
                        {
                            Deliver(info.Type, shot.Energy, hit, 0, false, shot.DeliveredTriggers);
                        }
                    }
                }
                // 受け手の処理でこの部品が無効にされたときは、1 発はもう終わっている
                if (shot.IsActive && frontDistance >= info.Range && !shot.HasPendingHits)
                {
                    shot.End();
                }
            }
        }

        /// @brief 撃ち手の今の出る位置と向きを、ついていく 1 発が読む _fanAnchor に書き直す
        /// 向きは、今撃つ 1 発の届く距離（「長押しでしぼむ」なら、しぼんだ分も含む）で狙いを決める（撃つ 1 発と同じ）
        private void UpdateFanAnchor()
        {
            Transform muzzle = Muzzle;
            float range = Mathf.Lerp(_fanRange, _fanNarrowedRange, GetFanNarrowRate(Time.time));
            Vector3 origin = muzzle.position;
            Vector3 direction = GetAimDirection(muzzle, range);
            // 前のフレームから狙いの向きへ進んだ距離。ついていく 1 発は、前のフレームの波面の距離をこの分だけ手前にして比べる
            _fanAnchorForwardMove = _hasFanAnchor ? Vector3.Dot(origin - _fanAnchor.Origin, direction) : 0.0f;
            _fanAnchor.Set(origin, direction, muzzle.up);
            _hasFanAnchor = true;
        }

        /// @brief ついていく 1 発のために、撃ち手の今の位置と向きで、扇の中の物を集める（_fanTargets。近い順）
        /// 進んでいるついていく 1 発のうち、いちばん遠くまで届く距離・いちばん広い半角で集め、1 発ごとの絞り込みは DeliverFollowingFanHits がする
        private void GatherFollowingFanTargets()
        {
            float maxRange = 0.0f;
            float maxHalfAngle = 0.0f;
            foreach (FanWaveShot shot in _fanShots)
            {
                if (shot.IsActive && shot.Info.IsFollowing)
                {
                    maxRange = Mathf.Max(maxRange, shot.Info.Range);
                    maxHalfAngle = Mathf.Max(maxHalfAngle, shot.Info.HalfAngle);
                }
            }
            GatherFanTargets(_fanAnchor.Origin, _fanAnchor.Direction, maxRange, maxHalfAngle, _fanTargets);
            _fanTargets.Sort(ByTargetDistance);
        }

        /// @brief ついていく 1 発で、このフレームに波面が通った所（前のフレームの波面より先で、今の波面まで）にあり、
        /// その 1 発の半角の中にあって、まだ渡していない物に、近い順に波を渡す
        /// 波面がもう通り過ぎた所の物には渡さない（撃ち続けたまま近くの物へ向きを変えても、先に進んだ輪はまとめて当たらない）
        /// @param shot ついていく 1 発
        /// @param reach 波面の、出る位置からの距離（届く距離より先にはしない）
        private void DeliverFollowingFanHits(FanWaveShot shot, float reach)
        {
            FanShotInfo info = shot.Info;
            // 前のフレームの波面の距離は、前のフレームの出る位置から測っている
            // 撃ち手が前に進むと物までの距離も縮むので、進んだ分だけ手前にして比べる（歩いて近づいて、輪と物が 1 フレームですれ違っても渡す）
            float passedDistance = shot.PassedDistance - _fanAnchorForwardMove;
            shot.PassedDistance = reach;
            for (int i = 0; i < _fanTargets.Count; ++i)
            {
                FanTarget target = _fanTargets[i];
                if (target.Hit.distance <= passedDistance)
                {
                    continue;
                }
                if (target.Hit.distance > reach)
                {
                    break;
                }
                Collider collider = target.Hit.collider;
                if (collider == null || target.Angle > info.HalfAngle || !shot.DeliveredColliders.Add(collider))
                {
                    continue;
                }
                Deliver(info.Type, shot.Energy, target.Hit, 0, false, shot.DeliveredTriggers);
                // 受け手の処理でこの部品が無効にされたときは、1 発はもう終わっている
                if (!shot.IsActive)
                {
                    return;
                }
            }
        }

        /// @brief 波面が進んでいない扇の 1 発を返す。すべて進んでいれば、新しく作る
        private FanWaveShot GetIdleFanShot()
        {
            foreach (FanWaveShot shot in _fanShots)
            {
                if (!shot.IsActive)
                {
                    return shot;
                }
            }
            var created = new FanWaveShot();
            _fanShots.Add(created);
            return created;
        }

        /// @brief 撃った位置と向きのまま進む 1 発で、扇の中で当たる物を、撃った瞬間に集めておく。曲げ・跳ね返りはしない
        private void CollectFanHits(FanWaveShot shot)
        {
            FanShotInfo info = shot.Info;
            GatherFanTargets(info.Origin, info.Direction, info.Range, info.HalfAngle, _fanTargets);
            for (int i = 0; i < _fanTargets.Count; ++i)
            {
                shot.AddHit(_fanTargets[i].Hit);
            }
            shot.SortHits();
        }

        /// @brief 扇の中で当たる物を集める。曲げ・跳ね返りはしない
        /// 近くの候補を球で集め、正面から半角以内に絞り、最後に出る位置から遮蔽のレイを 1 本飛ばして、壁の裏の物を除く
        /// @param origin 出る位置
        /// @param direction 撃つ向き（正規化したもの）
        /// @param range 届く距離（m）
        /// @param halfAngle 半角（度）
        /// @param results 集めた物を入れる一覧（初めに空にする。並びは決まっていない）
        private void GatherFanTargets(Vector3 origin, Vector3 direction, float range, float halfAngle, List<FanTarget> results)
        {
            results.Clear();
            int count = BeamPhysics.OverlapSphere(origin, GetFanGatherRadius(range, halfAngle), _hitMask, _triggerInteraction, IgnoreRoot,
                out Collider[] candidates);
            for (int i = 0; i < count; ++i)
            {
                Collider candidate = candidates[i];
                // 出る位置から見た「候補のいちばん近い点」の向きで、扇の中かを見る
                Vector3 target = GetClosestPoint(candidate, origin);
                Vector3 toTarget = target - origin;
                if (toTarget.sqrMagnitude < MinTargetSqrDistance)
                {
                    // 出る位置が候補の中にある物には渡さない（内側からのレイは本人に当たらず、遮蔽を確かめられない）
                    continue;
                }
                float angle = GetFanRequiredHalfAngle(direction, toTarget);
                // いちばん近い点は、斜めから見ると狙った所からずれるので、扇が細いと真ん中を狙っても外れる
                // そこで「狙いの線上の点（候補の中心の深さ）から、いちばん近い候補の点」でも見て、半角に近いほうを使う
                // 狙いの線が候補を通っていれば、その点は線の上にあり、角度は 0 になる
                if (angle > halfAngle)
                {
                    float axisDepth = Mathf.Clamp(Vector3.Dot(candidate.bounds.center - origin, direction), 0.0f, range);
                    Vector3 axisTarget = GetClosestPoint(candidate, origin + direction * axisDepth);
                    Vector3 toAxisTarget = axisTarget - origin;
                    if (toAxisTarget.sqrMagnitude >= MinTargetSqrDistance)
                    {
                        float axisAngle = GetFanRequiredHalfAngle(direction, toAxisTarget);
                        if (axisAngle < angle)
                        {
                            toTarget = toAxisTarget;
                            angle = axisAngle;
                        }
                    }
                }
                if (angle > halfAngle)
                {
                    continue;
                }

                // 遮蔽のレイ。最初に当たったのが本人でなければ、間に物がある（壁の裏）ので渡さない（素材が「通す」の物は、間にあってもさえぎらない）
                // 当たりの distance（出る位置からの距離）で、輪の先頭が届く時が決まる
                float targetDistance = toTarget.magnitude;
                bool hasHit = BeamPhysics.TryCast(origin, toTarget / targetDistance, 0.0f, targetDistance + SurfaceOffset,
                    _hitMask, _triggerInteraction, IgnoreRoot, out RaycastHit hit, _passedHits);
                if (hasHit && hit.collider == candidate)
                {
                    AddFanTarget(results, hit, origin, direction, range, angle);
                    continue;
                }
                // 素材が「通す」の候補は、遮蔽のレイに当たらずに素通りした物に入る（本人より手前に壁があれば、入っていない）
                // 「通す」の物は、向こうの候補もさえぎらない
                for (int passedIndex = 0; passedIndex < _passedHits.Count; ++passedIndex)
                {
                    if (_passedHits[passedIndex].collider == candidate)
                    {
                        AddFanTarget(results, _passedHits[passedIndex], origin, direction, range, angle);
                        break;
                    }
                }
            }
        }

        /// @brief 出る位置からその点までの向きで、扇が当たるのに要る半角（度）を返す
        /// ふつうは、撃つ向きとの角度。「当たる範囲を輪の太さに合わせる」なら、狙いの向きに測った深さ d の所で、
        /// 軸からの距離が「（輪の出たときの半径 ＋ d × tan(半角)）×（1 ＋ 輪の太さ）」以内になる、いちばん小さい半角
        /// @param direction 撃つ向き（正規化したもの）
        /// @param toTarget 出る位置からその点まで
        /// @return 要る半角（度）。後ろの点は 180
        private float GetFanRequiredHalfAngle(Vector3 direction, Vector3 toTarget)
        {
            if (!_isFanHitMatchingRing)
            {
                return Vector3.Angle(direction, toTarget);
            }
            float depth = Vector3.Dot(toTarget, direction);
            if (depth <= 0.0f)
            {
                return 180.0f;
            }
            float lateral = (toTarget - direction * depth).magnitude;
            float beyondStart = lateral / (1.0f + _fanHitRingThickness) - _fanHitRingStartRadius;
            return beyondStart <= 0.0f ? 0.0f : Mathf.Atan2(beyondStart, depth) * Mathf.Rad2Deg;
        }

        /// @brief 扇の当たる物の候補を集める球の半径（m）
        /// ふつうは届く距離。「当たる範囲を輪の太さに合わせる」なら、届く距離の深さでの輪の外側まで入るよう、
        /// 届く距離と、その深さでの輪の外側の半径から求めた斜めの長さにする（輪の外側は、出る位置から届く距離より遠い）
        /// @param range 届く距離（m）
        /// @param halfAngle 半角（度）
        private float GetFanGatherRadius(float range, float halfAngle)
        {
            if (!_isFanHitMatchingRing)
            {
                return range;
            }
            float ringOuterRadius = (_fanHitRingStartRadius + range * Mathf.Tan(Mathf.Clamp(halfAngle, 0.0f, MaxFanHalfAngle) * Mathf.Deg2Rad))
                * (1.0f + _fanHitRingThickness);
            return Mathf.Sqrt(range * range + ringOuterRadius * ringOuterRadius);
        }

        /// @brief 扇の当たりを一覧に足す。当たりの distance は、波面が届く時を決める距離にする
        /// 「当たる範囲を輪の太さに合わせる」なら、輪と同じく狙いの向きに測った深さにし、届く距離より奥の物は足さない
        /// （候補を集める球を広げたので、届く距離より奥の物も入ってくる。足すと、波面がいつまでも届かない）
        /// オフなら、distance はそのまま（出る位置からの距離）
        private void AddFanTarget(List<FanTarget> results, RaycastHit hit, Vector3 origin, Vector3 direction, float range, float angle)
        {
            if (_isFanHitMatchingRing)
            {
                hit.distance = Mathf.Max(0.0f, Vector3.Dot(hit.point - origin, direction));
                if (hit.distance > range)
                {
                    return;
                }
            }
            results.Add(new FanTarget(hit, angle));
        }

        /// @brief 出る位置から見た、候補のいちばん近い点を返す
        /// Collider.ClosestPoint は Box・Sphere・Capsule・凸の Mesh 専用（それ以外はエラーを出して使えない）なので、
        /// それ以外（凹のメッシュ、Terrain など）は囲いの箱（bounds）のいちばん近い点で近似する
        private static Vector3 GetClosestPoint(Collider candidate, Vector3 origin)
        {
            bool isSupported = candidate is BoxCollider || candidate is SphereCollider || candidate is CapsuleCollider
                || (candidate is MeshCollider meshCollider && meshCollider.convex);
            return isSupported ? candidate.ClosestPoint(origin) : candidate.ClosestPointOnBounds(origin);
        }

        /// @brief 点と線のビームの通り道をたどり、当たった物にビームを渡す。跳ね返るかは素材で決める
        /// 1 つの区間（出る位置から最初に跳ね返るまで、跳ね返ってから次に跳ね返るまで）ごとに、支点で曲げた点の候補を作り、
        /// 前の点から次の点まで直線で当たり判定をする。跳ね返ったら、跳ね返った位置から新しい区間を始める
        /// 届く距離は、Bump なら曲げる前の元の線の長さで、Redirect なら曲げた後の道のりで数える
        private void TraceChainBeam(BeamSourceInfo source, Vector3 origin, Vector3 direction, float range, float energy)
        {
            _deliveredTriggers.Clear();
            _passedColliders.Clear();
            // ほかの部品が掴むのを止めている間（IsBendBlocked）は、曲げられないビームと同じに扱う
            bool isBendable = source.IsBendable && !_isBendBlocked;
            BeamPointChain chain = Chain;
            chain.UpdateAnchors(Time.time, isBendable, _bendReleaseMode, _bendHoldSeconds, _bendReturnSeconds, _bendMode);
            // 区間 0 を支点が曲げている間は、ビームを出す向きを、掴んだときの向きのまま止める（カメラと一緒に元の線が回らないようにする）
            // 離した後も曲げている間（Keep、戻り始めるまでの Hold Then Return）は止めたまま。戻っている間は、山の高さに合わせて今の狙いへ少しずつ戻す
            float lockWeight = _isAimLockedWhileHeld && isBendable ? chain.GetFirstLegAnchorWeight() : 0.0f;
            if (lockWeight > 0.0f)
            {
                if (!_hasLockedAim)
                {
                    _lockedAimDirection = direction;
                    _hasLockedAim = true;
                }
                direction = Vector3.Slerp(direction, _lockedAimDirection, lockWeight).normalized;
            }
            else
            {
                _hasLockedAim = false;
            }

            // 受け手の処理が例外を出しても、組み立てを必ず終える（終えないと、その後にビームを止めても点が片付かない）
            chain.BeginPath();
            try
            {
                chain.AddVertex(origin, BeamPointKind.Start, 0, -1, 0.0f);
                TraceChainLegs(chain, source.WaveType, origin, direction, range, energy, isBendable);
            }
            finally
            {
                chain.EndPath(isBendable, _pointPrefab, _pointRadius, _pointLayer);
            }
        }

        private void TraceChainLegs(BeamPointChain chain, WaveType type, Vector3 origin, Vector3 direction, float range,
            float energy, bool isBendable)
        {
            Vector3 legOrigin = origin;
            Vector3 legDirection = direction;
            float legLength = range;
            int reflectionCount = 0;
            // 1 回まわるごとに、止まるか、跳ね返る（Max Reflections 回まで）か、区間の終わりまで進みきって抜けるので、必ず終わる
            while (true)
            {
                chain.BuildLeg(reflectionCount, legOrigin, legDirection, legLength, _pointSpacing, _bendRange, _bendMode, isBendable);
                IReadOnlyList<PathSample> samples = chain.Samples;
                Vector3 from = legOrigin;
                float fromU = 0.0f;
                bool hasReflected = false;
                for (int i = 0; i < samples.Count; ++i)
                {
                    PathSample sample = samples[i];
                    BeamPointKind kind = sample.IsEnd ? BeamPointKind.End : BeamPointKind.Middle;
                    Vector3 delta = sample.Position - from;
                    float length = delta.magnitude;
                    // NaN の長さも飛ばすよう、比べた結果を否定して判定する
                    if (!(length >= MinSegmentLength))
                    {
                        // 短すぎて向きが決まらない線は調べない。支点と終わりの位置は、点として残す
                        if (sample.AnchorIndex >= 0 || sample.IsEnd)
                        {
                            chain.AddVertex(sample.Position, kind, reflectionCount, sample.AnchorIndex, sample.U);
                        }
                        continue;
                    }

                    Vector3 segmentDirection = delta / length;
                    // 跳ね返った後は、出した本人（Ignore Root の下）にも当たるようにして、当たったらそこで止める
                    Transform ignoreRoot = reflectionCount == 0 ? IgnoreRoot : null;
                    bool hasHit = BeamPhysics.TryCast(from, segmentDirection, _radius, length, _hitMask, _triggerInteraction,
                        ignoreRoot, out RaycastHit hit, _passedHits);
                    // 素材が「通す」の物には、波を当てたまま素通りする（止まらず、跳ね返らず、点も増やさない）。同じ物には 1 フレームに 1 回だけ渡す
                    for (int passedIndex = 0; passedIndex < _passedHits.Count; ++passedIndex)
                    {
                        RaycastHit passedHit = _passedHits[passedIndex];
                        if (_passedColliders.Add(passedHit.collider))
                        {
                            Deliver(type, energy, passedHit, reflectionCount, false, _deliveredTriggers);
                        }
                    }
                    if (!hasHit)
                    {
                        chain.AddVertex(sample.Position, kind, reflectionCount, sample.AnchorIndex, sample.U);
                        from = sample.Position;
                        fromU = sample.U;
                        continue;
                    }

                    // 当たった位置の、区間の始めからの長さ（PathSample.U と同じ数え方）。届く距離の残りは、ここから数える
                    float hitU = fromU + (sample.U - fromU) * (hit.distance / length);
                    if (reflectionCount > 0 && hit.collider.transform.IsChildOf(IgnoreRoot))
                    {
                        chain.AddVertex(hit.point, BeamPointKind.End, reflectionCount, -1, hitU);
                        return;
                    }

                    bool isReflected = CanReflect(hit, segmentDirection, reflectionCount, out Vector3 normal);
                    Deliver(type, energy, hit, reflectionCount, isReflected, _deliveredTriggers);
                    float remaining = legLength - hitU;
                    if (!isReflected || remaining <= 0.0f)
                    {
                        chain.AddVertex(hit.point, BeamPointKind.End, reflectionCount, -1, hitU);
                        return;
                    }

                    chain.AddVertex(hit.point, BeamPointKind.Reflection, reflectionCount, -1, hitU);
                    // 当たったときの当たり判定の球の中心から、面の外へ少し離して続ける
                    legOrigin = from + segmentDirection * hit.distance + normal * SurfaceOffset;
                    legDirection = Vector3.Reflect(segmentDirection, normal).normalized;
                    legLength = remaining;
                    ++reflectionCount;
                    hasReflected = true;
                    break;
                }
                if (!hasReflected)
                {
                    // 区間の終わり（届く距離の端）まで、何にも止められずに進んだ
                    return;
                }
            }
        }

        /// @brief 当たった物で跳ね返るかを決める。素材（SubstanceType）が跳ね返すものなら跳ね返り、素材が無い物では止まる
        /// @param outNormal 跳ね返る向きを決める面の法線。進む向きの手前側を向くようにそろえる
        private bool CanReflect(in RaycastHit hit, Vector3 direction, int reflectionCount, out Vector3 outNormal)
        {
            outNormal = hit.normal;
            if (reflectionCount >= _maxReflections)
            {
                return false;
            }
            // 始めから重なっていた物（距離 0）と、面の向きが取れない物では跳ね返らない
            // NaN の法線でも止まるよう、比べた結果を否定して判定する
            if (hit.distance <= 0.0f || !(outNormal.sqrMagnitude >= MinNormalSqrMagnitude))
            {
                return false;
            }
            // 面の裏から当たったときも、来た側へ跳ね返す
            if (Vector3.Dot(outNormal, direction) > 0.0f)
            {
                outNormal = -outNormal;
            }
            return ObjectInfoLookup.IsWaveReflective(hit.collider, false);
        }

        /// @brief 当たった物にビームを渡す。弱点なら倍率を掛け、WaveReaction の受け手があれば渡す
        /// @param deliveredTriggers もう渡した受け手。ここに入っている受け手には渡さない（ビームは 1 フレームごと、扇は 1 発ごとに空にする）
        private void Deliver(WaveType type, float energy, in RaycastHit hit, int reflectionCount, bool isReflected,
            HashSet<ReactionTrigger> deliveredTriggers)
        {
            float multiplier = ObjectInfoLookup.TryGet(hit.collider, out WeakPoint weakPoint)
                ? weakPoint.GetMultiplier(type)
                : WeaknessType.NormalMultiplier;
            var beamHit = new InfoBeamHit(type, energy * multiplier, multiplier, hit.point, hit.collider,
                reflectionCount, isReflected);
            _lastHits.Add(beamHit);

            // 同じ受け手には、1 本のビーム（1 フレーム）・扇の 1 発で 1 回だけ渡す（跳ね返って、また同じ受け手に当たっても渡さない）
            if (ObjectInfoLookup.TryGet(hit.collider, out WaveReaction reaction)
                && ReactionTrigger.TryGetTrigger(reaction, out ReactionTrigger trigger)
                && deliveredTriggers.Add(trigger))
            {
                trigger.ReceiveBeam(beamHit);
            }
        }

        /// @brief ビームを出す向きを決める。視点があれば、視点の正面で当たる位置へ Muzzle から向ける
        /// 手のすぐ前の壁などで急角度に跳ね上がらないよう、最大角度で制限しつつ近距離は視点向きへ滑らかに寄せる
        private Vector3 GetAimDirection(Transform muzzle, float range)
        {
            if (_aimOrigin == null) {
                return muzzle.forward;
            }

            Vector3 aimPosition = _aimOrigin.position;
            Vector3 aimForward = _aimOrigin.forward;
            float aimRange = range + Vector3.Distance(aimPosition, muzzle.position);
            Vector3 target = BeamPhysics.TryCast(aimPosition, aimForward, 0.0f, aimRange, _hitMask,
                _triggerInteraction, IgnoreRoot, out RaycastHit hit)
                ? hit.point
                : aimPosition + aimForward * aimRange;

            Vector3 toTarget = target - muzzle.position;
            float forwardDepth = Vector3.Dot(toTarget, aimForward);
            // 狙う先が手より後ろ（壁に張り付いているときなど）なら、視点の向きにそのまま撃つ
            if (toTarget.sqrMagnitude < MinTargetSqrDistance || forwardDepth <= 0.0f) {
                return aimForward;
            }

            Vector3 targetDirection = toTarget.normalized;

            // 視点の向きから極端に外れないよう最大角度で制限する
            if (_maxAimDeviationAngle < MaxAllowedAimDeviationAngle)
            {
                targetDirection = Vector3.RotateTowards(aimForward, targetDirection, _maxAimDeviationAngle * Mathf.Deg2Rad, 0.0f).normalized;
            }

            // 手から一定距離より手前の壁・障害物に当たった場合は、距離に応じて視点向きへ滑らかに寄せる
            if (_minAimConvergeDistance > 0.0f && forwardDepth < _minAimConvergeDistance)
            {
                float convergeWeight = Mathf.SmoothStep(0.0f, 1.0f, forwardDepth / _minAimConvergeDistance);
                return Vector3.Slerp(aimForward, targetDirection, convergeWeight).normalized;
            }

            return targetDirection;
        }

        private void ApplySourceIndex()
        {
            if (_sourceIndex == _appliedSourceIndex)
            {
                return;
            }
            _appliedSourceIndex = _sourceIndex;
            if (_isTriggerHeld)
            {
                MarkSourceKind();
            }
            SourceChanged?.Invoke(CurrentSource);
        }

        private void ApplyFireShape()
        {
            if (_fireShape == _appliedFireShape)
            {
                return;
            }
            _appliedFireShape = _fireShape;
            // 今のビームを止める。引き金を引いたままなら、次のフレームの LateUpdate から新しい撃ち方で出る（撃った扇の波は最後まで進む）
            StopBeam();
            FireShapeChanged?.Invoke(_fireShape);
        }

        /// @brief 今のビームの BeamSourceInfo に、出したもの（B5）を入れる
        private void MarkSourceKind()
        {
            BeamSourceInfo source = CurrentSource;
            if (source != null)
            {
                source.SourceKind = _sourceKind;
            }
        }

        /// @brief ビーム（点と線）を止める。点を片付け、見た目の部品にビームを消させる（描かせていたときだけ 1 回）
        /// 撃った扇の波はそのまま進む
        private void StopBeam()
        {
            if (_isBeamShown)
            {
                _isBeamShown = false;
                // 無効にされた部品にも伝える（描いたまま無効にされた物が、残らないように）
                foreach (IBeamWaveView view in _beamViews)
                {
                    if (IsAlive(view))
                    {
                        view.HideBeam();
                    }
                }
            }
            if (_bodyLine != null)
            {
                _bodyLine.Hide();
            }
            _hasLockedAim = false;
            _chain?.Stop();
        }

        /// @brief 見た目の部品が 1 つも付いていなければ、今の見た目（BeamLineView、泡の輪の ConeRingView）を足す
        /// 扇をこれまでの線の輪（FanRingView）にしたいときは、その部品を付けておく
        /// 無効にした部品も「付いている」に数える（見た目を出したくないときは、部品を付けて無効にしておく）
        private void AddDefaultViews()
        {
            if (!TryGetComponent(out IBeamWaveView _))
            {
                gameObject.AddComponent<BeamLineView>();
            }
            if (!TryGetComponent(out IFanWaveView _))
            {
                gameObject.AddComponent<ConeRingView>();
            }
        }

        /// @brief エフェクトの部品のどれかが、その段階と波の種類で、見た目の部品を隠すか
        private bool IsViewHiddenByEffect(WaveFireStage stage, WaveKind kind)
        {
            foreach (WaveFireEffect effect in _fireEffects)
            {
                if (IsEnabled(effect) && effect.HidesView(stage, kind))
                {
                    return true;
                }
            }
            return false;
        }

        /// @brief 見た目の部品が、まだ消されていないか
        private static bool IsAlive(object view)
        {
            return view is UnityEngine.Object unityObject ? unityObject != null : view != null;
        }

        /// @brief 見た目の部品が、呼べる状態か（消されておらず、有効か）
        private static bool IsEnabled(object view)
        {
            return view is Behaviour behaviour ? behaviour != null && behaviour.isActiveAndEnabled : IsAlive(view);
        }
    }
}
