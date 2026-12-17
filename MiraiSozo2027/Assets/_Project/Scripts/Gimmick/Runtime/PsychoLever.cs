using Aura.Inspector;
using UnityEngine;
using UnityEngine.Events;

namespace Aura.Gimmick
{
    /// @brief 念力で掴んで倒すレバー。真ん中を越えるまで倒すと、その側の端までパチンと倒れて切り替わる
    /// 「オンになったときの処理」に GimmickMover の Activate、「オフになったときの処理」に Deactivate などをつなぐ
    /// 念力は棒を物理で運ばず、狙っている点を渡してくる（IHoldAimReceiver）。
    /// その点が動いた分のうち、棒が回る向きの成分だけ棒を回す。引いても押しても、歩いて引いても同じように倒れる
    /// 途中で離すと、今の状態の側の端へ戻る
    /// 置き方:
    /// - このコンポーネントはレバー全体の親に付ける（設定しやすくするため）。
    ///   実際に回る棒は子に置き、棒に HingeJoint・Rigidbody・PhononkinesisTarget を付ける。HingeJoint は回る軸と中心を決めるために使う
    /// - 棒の位置（原点）は持ち手に置き、HingeJoint の Anchor（回る軸）は根元に置く
    /// - 棒の Rigidbody は Is Kinematic を ON にする（掴まれていない間は動かないように）
    /// - 棒の PhononkinesisTarget は「回転を許可」を ON、「手放したときの挙動」を Auto か AlwaysStayFloating にする
    /// - 掴みやすくするときは、見た目より少し大きい Trigger の Collider を棒の子に置く
    /// - 置いたときの角度が 0 度。そこから「オフ側の角度」「オン側の角度」まで倒れる
    [DefaultExecutionOrder(100)]  // 念力が狙っている点を渡した後に、それを読む
    public sealed class PsychoLever : MonoBehaviour, IHoldAimReceiver
    {
        [InspectorLabel("回る棒（HingeJoint）")]
        [Tooltip("倒す棒に付いている HingeJoint。\n" +
                 "空欄のときは、自分と子の中から自動で探す")]
        [SerializeField] private HingeJoint _hinge;  ///< 軸を中心に回る仕組み。回る軸と中心を決めるのに使う

        [InspectorLabel("オフ側の角度（度）")]
        [Tooltip("オフ側の端の角度（度）。置いたときの向きが 0 度。\n" +
                 "置いたときにオフ側へ倒れていることが多いので、0 のままでよいことが多い")]
        [SerializeField, Range(-180.0f, 180.0f)] private float _offAngle = 0.0f;  ///< オフ側の端の角度（度）

        [InspectorLabel("オン側の角度（度）")]
        [Tooltip("オン側の端の角度（度）。置いたときの向きが 0 度。回る向きは HingeJoint の Axis で決まる。\n" +
                 "逆に倒れるときは、マイナスの値にする")]
        [SerializeField, Range(-180.0f, 180.0f)] private float _onAngle = 90.0f;  ///< オン側の端の角度（度）

        [InspectorLabel("オンになったときの処理")]
        [Tooltip("オン側の端まで倒したときに呼ぶ処理。扉を開けるなど。\n" +
                 "置いたときからオン側に倒れていれば、ゲーム開始時にも 1 回呼ぶ（つないだ扉などをレバーの状態にそろえるため）")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onTurnedOn = new UnityEvent();   ///< オンになったときに呼ぶ

        [InspectorLabel("オフになったときの処理")]
        [Tooltip("オフ側の端まで戻したときに呼ぶ処理。扉を閉めるなど")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onTurnedOff = new UnityEvent();  ///< オフになったときに呼ぶ

        [InspectorLabel("状態を示すライト")]
        [Tooltip("オンかオフかを色で知らせる見た目（球などの MeshRenderer）。色と発光色を変える。\n" +
                 "光って見せたいときは、Emission を ON にしたマテリアルを付けておく。\n" +
                 "空欄のときは、色を変えない")]
        [SerializeField] private Renderer _indicatorRenderer;  ///< オン・オフで色を変える見た目

        [InspectorLabel("オンのときの色")]
        [Tooltip("オンのときのライトの色")]
        [SerializeField] private Color _onLightColor = Color.green;  ///< オンのときのライトの色

        [InspectorLabel("オフのときの色")]
        [Tooltip("オフのときのライトの色")]
        [SerializeField] private Color _offLightColor = Color.red;  ///< オフのときのライトの色

        private const float MaxTurnSpeed = 360.0f;  ///< 棒が回る速さの上限（度/秒）。狙いが急に動いても、棒が瞬間移動しないようにする
        private const float SnapSpeed = 360.0f;     ///< 端へパチンと倒れる速さ（度/秒）
        private const float SwitchProgress = 0.5f;  ///< 切り替わる倒れ具合（オフ側 0、オン側 1）。真ん中
        private const float MinArmLength = 0.001f;  ///< 持ち手が軸からこれより近いと、どちらへ回すか決められない

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");          ///< URP のマテリアルの色
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");  ///< URP のマテリアルの発光色

        private MaterialPropertyBlock _lightPropertyBlock;  ///< ライトの色を、このレバーの見た目だけに上書きするための入れ物
        private Rigidbody _stickBody;      ///< 回す棒の Rigidbody。掴まれている間は物理で動ける状態になるので、残った速度を消すのに使う
        private Transform _stick;          ///< 回す棒
        private Vector3 _axis;             ///< 回る軸の向き（棒の親から見た向き）
        private Vector3 _pivot;            ///< 回る中心（棒の親から見た位置）
        private Vector3 _baseArm;          ///< 置いたとき（0 度）の、軸から持ち手までの向きと長さ（棒の親から見た値）
        private float _armLength;          ///< 軸から持ち手までの長さ（棒の親から見た値）
        private Vector3 _baseLocalPosition;      ///< 置いたとき（0 度）の棒の位置
        private Quaternion _baseLocalRotation;   ///< 置いたとき（0 度）の棒の向き
        private float _angle;              ///< 今の角度（度）。置いたときが 0 度
        private Transform _camera;         ///< 画面の上下を奥行きに読み替えるときの基準にするカメラ
        private Vector3 _aimPoint;         ///< 念力が最後に渡してきた狙っている点（ワールド座標）
        private bool _hasNewAim;           ///< 今回の物理更新で狙いを受け取ったか（= 掴まれているか）
        private Vector3 _lastAimPoint;     ///< 前回の物理更新での狙っている点。動いた分を求めるのに使う
        private bool _hasLastAim;          ///< 前回の狙っている点があるか。掴んだ直後は、まだ動いた分を出せない
        private bool _isSnapping;          ///< 今の状態の側の端へ、自動で倒れている途中か

        /// @brief オンになっているか
        public bool IsOn { get; private set; }

        /// @brief 今どこまで倒れているか（オフ側の端 0、オン側の端 1）
        public float GetProgress()
        {
            return Mathf.InverseLerp(_offAngle, _onAngle, _angle);
        }

        private void Awake()
        {
            if (_hinge == null)
            {
                _hinge = GetComponentInChildren<HingeJoint>();
            }
            if (_hinge == null)
            {
                // 棒が見つからないと角度を読めないので、置き方の間違いを知らせて動かさない
                Debug.LogError($"{name}: PsychoLever の「回る棒（HingeJoint）」がありません。子の棒に HingeJoint を付けてください", this);
                enabled = false;
                return;
            }
            // 軸と中心は親から見た値で覚える。レバーごと動く床に載せても、ずれないようにするため
            // （HingeJoint.angle は物理が動き出す前だと NaN を返すので、角度は自分で覚える）
            _stick = _hinge.transform;
            _stickBody = _hinge.GetComponent<Rigidbody>();
            Transform parent = _stick.parent;
            _axis = parent.InverseTransformDirection(_stick.TransformDirection(_hinge.axis)).normalized;
            _pivot = parent.InverseTransformPoint(_stick.TransformPoint(_hinge.anchor));
            _baseLocalPosition = _stick.localPosition;
            _baseLocalRotation = _stick.localRotation;
            _baseArm = Vector3.ProjectOnPlane(_baseLocalPosition - _pivot, _axis);
            _armLength = _baseArm.magnitude;
            if (_armLength < MinArmLength)
            {
                Debug.LogError($"{name}: PsychoLever の持ち手が回る軸の上にあります。棒の位置を持ち手に、HingeJoint の Anchor を根元に置いてください", this);
                enabled = false;
                return;
            }
            _lightPropertyBlock = new MaterialPropertyBlock();
        }

        private void Start()
        {
            if (Camera.main != null)
            {
                _camera = Camera.main.transform;
            }
            // 置いたときからオン側なら、つないだ扉などもオンの状態にそろえる
            // Awake ではなく Start で呼ぶのは、つないだ先の Awake（初期位置の記録など）が終わってから呼ぶため
            if (GetProgress() >= SwitchProgress)
            {
                IsOn = true;
                _onTurnedOn.Invoke();
            }
            // オフのまま始まるときも、ライトの色をオフの色にそろえる
            UpdateLightColor();
        }

        /// @brief 念力が狙っている点を受け取る。念力が掴んでいる間、毎 FixedUpdate でこのスクリプトより先に呼ぶ
        public void ReceiveHoldAim(Vector3 aimPoint)
        {
            _aimPoint = aimPoint;
            _hasNewAim = true;
        }

        private void FixedUpdate()
        {
            if (_hasNewAim)
            {
                // 端へ倒れている途中は、プレイヤーの動きで押し戻さない（パチンと倒れきるようにする）
                if (_hasLastAim && !_isSnapping)
                {
                    float angle = _angle + GetPullAngle(_aimPoint - _lastAimPoint);
                    _angle = Mathf.Clamp(angle, Mathf.Min(_offAngle, _onAngle), Mathf.Max(_offAngle, _onAngle));
                }
                _lastAimPoint = _aimPoint;
                _hasLastAim = true;
                _hasNewAim = false;
                // 掴まれている間は物理で動ける状態なので、残った速度で棒が軸から外れないように消す
                _stickBody.linearVelocity = Vector3.zero;
                _stickBody.angularVelocity = Vector3.zero;
            }
            else
            {
                // 離されたら、今の状態の側の端へ戻す
                _hasLastAim = false;
                _isSnapping = true;
            }
            UpdateState();
            if (_isSnapping)
            {
                float end = IsOn ? _onAngle : _offAngle;
                _angle = Mathf.MoveTowards(_angle, end, SnapSpeed * Time.fixedDeltaTime);
                _isSnapping = !Mathf.Approximately(_angle, end);
            }
            RotateStick();
        }

        /// @brief 狙っている点が動いた分のうち、棒が回る向きの成分を角度（度）にする
        /// 軸に向かう向きや軸に沿った向きの動きは使わない。狙いが軸の真上や裏側を通っても、角度が急に跳ばないようにするため
        private float GetPullAngle(Vector3 aimMove)
        {
            if (_camera != null)
            {
                aimMove = ConvertScreenUpToDepth(aimMove);
            }
            // 親の拡大率も含めて、棒の親から見た長さにそろえる
            Vector3 move = _stick.parent.InverseTransformVector(aimMove);
            Vector3 arm = Quaternion.AngleAxis(_angle, _axis) * _baseArm;
            // 軸と腕に垂直な向きが、角度が増える向き。長さは腕の長さと同じ
            Vector3 turnDirection = Vector3.Cross(_axis, arm) / _armLength;
            float degrees = Vector3.Dot(move, turnDirection) / _armLength * Mathf.Rad2Deg;
            float maxStep = MaxTurnSpeed * Time.fixedDeltaTime;
            return Mathf.Clamp(degrees, -maxStep, maxStep);
        }

        /// @brief 念力の動きのうち画面の上下の分を、カメラから見た奥行きの動きに読み替える
        /// 念力は物をカメラから一定の距離に保つので、視点を上下に動かしても持ち手は真上・真下にしか動かず、
        /// 奥・手前へ倒れるレバーは倒れない。そこで「視点を上げると奥へ、下げると手前へ」倒れるようにする
        /// 倒れる範囲の真ん中で、倒れる向きが奥行きに近いレバーほど強く読み替える。
        /// 置いたときの向きで決めないのは、斜めに傾けて置いた縦振りのレバー（壁から突き出たものなど）を奥行きのレバーと取り違えないため。
        /// 左右に倒れるレバーや、上下に振るレバーは今までどおり動く
        private Vector3 ConvertScreenUpToDepth(Vector3 aimMove)
        {
            Vector3 away = Vector3.ProjectOnPlane(_camera.forward, Vector3.up).normalized;
            Vector3 middleArm = Quaternion.AngleAxis((_offAngle + _onAngle) * 0.5f, _axis) * _baseArm;
            Vector3 tilt = _stick.parent.TransformDirection(Vector3.Cross(_axis, middleArm)).normalized;
            float depthWeight = Mathf.Abs(Vector3.Dot(tilt, away));
            float screenUp = Vector3.Dot(aimMove, _camera.up);
            return aimMove + depthWeight * screenUp * (away - _camera.up);
        }

        /// @brief 棒を今の角度まで、回る中心の周りに回す
        private void RotateStick()
        {
            Quaternion turn = Quaternion.AngleAxis(_angle, _axis);
            _stick.localPosition = _pivot + turn * (_baseLocalPosition - _pivot);
            _stick.localRotation = turn * _baseLocalRotation;
        }

        /// @brief 倒れ具合が真ん中を越えたら、オンとオフを切り替えて、その側の端まで倒す
        /// 切り替わるとすぐ端へ倒れて真ん中から離れるので、境目で何度も切り替わらない
        private void UpdateState()
        {
            float progress = GetProgress();
            if (!IsOn && progress >= SwitchProgress)
            {
                IsOn = true;
                _isSnapping = true;
                _onTurnedOn.Invoke();
                UpdateLightColor();
            }
            else if (IsOn && progress <= SwitchProgress)
            {
                IsOn = false;
                _isSnapping = true;
                _onTurnedOff.Invoke();
                UpdateLightColor();
            }
        }

        /// @brief ライトの色を今のオン・オフに合わせる
        /// マテリアルを直接書き換えず MaterialPropertyBlock で上書きするのは、
        /// 同じマテリアルを使うほかのオブジェクト（棒や台など）の色まで変わるのを防ぐため
        private void UpdateLightColor()
        {
            if (_indicatorRenderer == null)
            {
                return;
            }
            Color color = IsOn ? _onLightColor : _offLightColor;
            _indicatorRenderer.GetPropertyBlock(_lightPropertyBlock);
            _lightPropertyBlock.SetColor(BaseColorId, color);
            _lightPropertyBlock.SetColor(EmissionColorId, color);
            _indicatorRenderer.SetPropertyBlock(_lightPropertyBlock);
        }
    }
}
