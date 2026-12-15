using Aura.Inspector;
using UnityEngine;
using UnityEngine.Events;

namespace Aura.Gimmick
{
    /// @brief 念力で掴んで倒すレバー。オン側の端まで倒すとオン、オフ側の端まで戻すとオフになる
    /// 「オンになったときの処理」に GimmickMover の Activate、「オフになったときの処理」に Deactivate などをつなぐ
    /// 念力で棒を掴むと、念力が引っぱりたい方向を棒の速度から読み取り、その向きへこのスクリプトが棒を直接回す
    /// （棒を物理で引っ張ると、軸に向かう分の力が打ち消されて、狙った向きへうまく倒れないため）
    /// 念力（Phononkinesis）が FixedUpdate で速度を入れて動かすことが前提。念力の動かし方が変わったら、ここも直す
    /// 置き方:
    /// - このコンポーネントはレバー全体の親に付ける（設定しやすくするため）。
    ///   実際に回る棒は子に置き、棒に HingeJoint・Rigidbody・PhononkinesisTarget を付ける。HingeJoint は回る軸と中心を決めるために使う
    /// - 棒の位置（原点）は持ち手に置き、HingeJoint の Anchor（回る軸）は根元に置く
    /// - 棒の Rigidbody は Is Kinematic を ON にする（掴まれていない間は動かないように）
    /// - 棒の PhononkinesisTarget は「回転を許可」を ON、「手放したときの挙動」を Auto か AlwaysStayFloating にする
    /// - 掴みやすくするときは、見た目より少し大きい Trigger の Collider を棒の子に置く
    /// - 置いたときの角度が 0 度。そこから「オフ側の角度」「オン側の角度」まで倒れる
    [DefaultExecutionOrder(100)]  // 念力が棒に速度を入れた後に、その速度を読む
    public sealed class PsychoLever : MonoBehaviour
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

        [InspectorLabel("切り替わる位置（割合）")]
        [Tooltip("端のどれだけ手前で切り替えるか。0.95 なら、オフ側からオン側までの 95% まで倒すとオン、5% まで戻すとオフ。\n" +
                 "1 にすると、ぴったり端まで倒さないと切り替わらない（物理の揺れで反応しないことがある）")]
        [SerializeField, Range(0.6f, 1.0f)] private float _switchRatio = 0.95f;   ///< 切り替わる位置（オフ側 0、オン側 1 の割合）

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

        private const float AimTime = 0.1f;         ///< 念力の速度で何秒進んだ先を、狙っている場所とみなすか（秒）
        private const float MaxTurnSpeed = 360.0f;  ///< 棒が回る速さの上限（度/秒）。狙いが急に動いても、棒が瞬間移動しないようにする

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");          ///< URP のマテリアルの色
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");  ///< URP のマテリアルの発光色

        private MaterialPropertyBlock _lightPropertyBlock;  ///< ライトの色を、このレバーの見た目だけに上書きするための入れ物
        private Rigidbody _stickBody;      ///< 回す棒の Rigidbody。念力はこれに速度を入れて動かす
        private Transform _stick;          ///< 回す棒
        private Vector3 _axis;             ///< 回る軸の向き（棒の親から見た向き）
        private Vector3 _pivot;            ///< 回る中心（棒の親から見た位置）
        private Vector3 _baseLocalPosition;      ///< 置いたとき（0 度）の棒の位置
        private Quaternion _baseLocalRotation;   ///< 置いたとき（0 度）の棒の向き
        private float _angle;              ///< 今の角度（度）。置いたときが 0 度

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
            _lightPropertyBlock = new MaterialPropertyBlock();
        }

        private void Start()
        {
            // 置いたときからオン側なら、つないだ扉などもオンの状態にそろえる
            // Awake ではなく Start で呼ぶのは、つないだ先の Awake（初期位置の記録など）が終わってから呼ぶため
            if (GetProgress() >= _switchRatio)
            {
                IsOn = true;
                _onTurnedOn.Invoke();
            }
            // オフのまま始まるときも、ライトの色をオフの色にそろえる
            UpdateLightColor();
        }

        private void FixedUpdate()
        {
            // 手放されると念力が Kinematic に戻すので、Kinematic なら掴まれていない
            if (!_stickBody.isKinematic)
            {
                // 今の角度からの差で動かす。-180 度と 180 度の境目をまたいでも、反対側の端へ飛ばないようにするため
                float maxStep = MaxTurnSpeed * Time.fixedDeltaTime;
                float delta = Mathf.Clamp(Mathf.DeltaAngle(_angle, GetAimAngle()), -maxStep, maxStep);
                _angle = Mathf.Clamp(_angle + delta, Mathf.Min(_offAngle, _onAngle), Mathf.Max(_offAngle, _onAngle));
                // 速度を残すと、この後の物理計算で棒が軸から外れて動くので消す
                _stickBody.linearVelocity = Vector3.zero;
                _stickBody.angularVelocity = Vector3.zero;
                RotateStick();
            }
            UpdateState();
        }

        /// @brief 念力が狙っている場所が、置いたときの持ち手から軸の周りに何度回った所にあるか
        private float GetAimAngle()
        {
            Vector3 aim = _stick.parent.InverseTransformPoint(_stick.position + _stickBody.linearVelocity * AimTime);
            Vector3 toBaseHandle = Vector3.ProjectOnPlane(_baseLocalPosition - _pivot, _axis);
            Vector3 toAim = Vector3.ProjectOnPlane(aim - _pivot, _axis);
            return Vector3.SignedAngle(toBaseHandle, toAim, _axis);
        }

        /// @brief 棒を今の角度まで、回る中心の周りに回す
        private void RotateStick()
        {
            Quaternion turn = Quaternion.AngleAxis(_angle, _axis);
            _stick.localPosition = _pivot + turn * (_baseLocalPosition - _pivot);
            _stick.localRotation = turn * _baseLocalRotation;
        }

        /// @brief 倒れ具合を見て、オンとオフを切り替える
        /// 真ん中あたりでは今の状態のまま変えない。境目で揺れたときに、何度も切り替わるのを防ぐため
        private void UpdateState()
        {
            float progress = GetProgress();
            if (!IsOn && progress >= _switchRatio)
            {
                IsOn = true;
                _onTurnedOn.Invoke();
                UpdateLightColor();
            }
            else if (IsOn && progress <= 1.0f - _switchRatio)
            {
                IsOn = false;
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
