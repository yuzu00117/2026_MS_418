using System;
using Aura.Wave;
using Aura.Echolocation;
using UnityEngine;
using UnityEngine.InputSystem;
using Aura.Cameras;
using Aura.Core;
using Aura.Kinesis;

namespace Aura.PlayerControl
{
    [RequireComponent(typeof(Rigidbody))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Movement Settings")]
        [Tooltip("通常移動（ダッシュ）の最大速度（デフォルト移動）")]
        [SerializeField] private float _runSpeed = 8.0f;

        [Tooltip("歩行時の最大速度（サブ移動 / スティック浅倒し時）")]
        [SerializeField] private float _walkSpeed = 5.5f;

        [Tooltip("キーボード操作時、歩行修飾キー（Sprintボタン/Shift等）を押している間に歩行（減速）するかどうか\n※ON: Shift長押しで歩き / OFF: Shift長押しでダッシュ")]
        [SerializeField] private bool _walkOnModifierKey = true;

        [SerializeField] private float _rotateSpeed = 720f; // 1秒当たりの最大回転角度（度/秒）

        [Header("Jump Settings")]
        [Tooltip("ジャンプの最高到達点（m）")]
        [SerializeField, Min(MinJumpHeight)] private float _jumpHeight = DefaultJumpHeight;

        [Tooltip("ジャンプ開始から最高到達点に到達するまでの時間（秒）。小さいほど上昇・落下が速くなる")]
        [SerializeField, Min(MinTimeToJumpApex)] private float _timeToJumpApex = DefaultTimeToJumpApex;

        [Tooltip("落下時（下降中）に掛ける重力倍率。1より大きくすると頂点からの落下がさらに速くなる")]
        [SerializeField, Min(MinFallGravityMultiplier)] private float _fallGravityMultiplier = DefaultFallGravityMultiplier;

        [Header("References")]
        [SerializeField] private Transform _cameraTransform;
        [SerializeField] private GroundChecker _groundChecker;
        [Tooltip("ADS中にカメラを寄せる位置と向き（プレイヤーの子）。未設定ならカメラ側の距離・横オフセットで寄せる")]
        [SerializeField] private Transform _adsPosition;
        [Tooltip("ADS中に上下へ傾ける子（見た目・銃口・エコーの発生位置・ADS位置の親）。当たり判定は入れない。未設定ならカメラだけが上下を向く")]
        [SerializeField] private Transform _aimPivot;

        private Rigidbody _rb;

        private WaveEmitter _waveEmitter;
        private EchoController _echoController;
        private Phononkinesis _phononkinesis;
        private NewPhononkinesis _newPhononkinesis;
        private CameraBehavior _cameraBehavior;
        private PlayerAbilityLock _abilityLock;

        private InputSystem_Actions _actions => GameManager.Actions;

        /// <summary>
        /// 0.0（停止）〜 1.0（最大速度）の正規化移動速度（アニメーション同期用）
        /// </summary>
        public float NormalizedMoveSpeed { get; private set; }

        /// <summary>
        /// 現在接地しているか
        /// </summary>
        public bool IsGrounded => _groundChecker != null && _groundChecker.IsGrounded;

        /// <summary>
        /// ジャンプが開始された瞬間に発火するイベント
        /// </summary>
        public event Action OnJumpStarted;

        // 移動制御用キャッシュ変数
        private Vector3 _moveDirection = Vector3.zero;
        // Rigidbodyの補間と食い違わないよう、Updateでは目標の向きだけを決め、回転はFixedUpdateで行う
        private Quaternion _targetRotation = Quaternion.identity;
        private bool _isAiming; // ADS中はカメラの向きへすぐに合わせるため、回転の速さの制限を使わない
        private float _currentMoveSpeed = 0f;
        private bool _isJumpRequested = false;
        private bool _isWaitingFireRelease = false;

        // 入力がほぼ0の時に向きがぶれないよう、これより小さい移動量は止まっている扱いにする
        private const float MinMoveSqrMagnitude = 0.001f;
        private const float DefaultJumpHeight = 2.025f;
        private const float DefaultTimeToJumpApex = 0.32f;
        private const float DefaultFallGravityMultiplier = 1.3f;
        private const float MinJumpHeight = 0.1f;
        private const float MinTimeToJumpApex = 0.05f;
        private const float MinFallGravityMultiplier = 0.1f;

        private void Awake()
        {
            // コンポーネントの取得
            _rb = GetComponent<Rigidbody>();
            _waveEmitter = GetComponent<WaveEmitter>();
            _echoController = GetComponent<EchoController>();
            _phononkinesis = GetComponent<Phononkinesis>();
            _newPhononkinesis = GetComponent<NewPhononkinesis>();
            // 新旧の念力が両方付いているときは新版だけを使う
            if (_newPhononkinesis != null && _phononkinesis != null)
            {
                _phononkinesis.enabled = false;
                _phononkinesis = null;
            }
            _abilityLock = GetComponent<PlayerAbilityLock>();
        }

        // 同時に使えない能力を使っている間は、その能力を始めさせない。PlayerAbilityLock が無ければ制限しない
        private bool CanUseAbility(PlayerAbility ability)
        {
            return _abilityLock == null || _abilityLock.CanUse(ability);
        }

        private void OnEnable()
        {
        }

        private void OnDisable()
        {
            NormalizedMoveSpeed = 0f;
            if(_cameraBehavior != null)
            {
                _cameraBehavior.SetAds(false);   
            }
            // 無効の間はボタンを離したことを検知できないので、ここで手放す
            if (_newPhononkinesis != null)
            {
                _newPhononkinesis.Cancel();
            }
        }

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            Camera gameplayCam = ResolveGameplayCamera(out CameraBehavior cameraBehavior);
            if (gameplayCam != null)
            {
                InjectCameraReference(gameplayCam, cameraBehavior);
            }

            if (_rb != null)
            {
                // Rigidbodyの回転を禁止
                _rb.constraints = RigidbodyConstraints.FreezeRotation;
                // 物理移動を滑らかにするための補間を有効化
                _rb.interpolation = RigidbodyInterpolation.Interpolate;
            }

            // 開始直後に意図しない向きへ回らないよう、今の向きから始める
            _targetRotation = transform.rotation;
        }

        // Update is called once per frame
        void Update()
        {
            // 入力の取得 (W/A/S/D または スティック)
            Vector2 input = _actions.Player.Move.ReadValue<Vector2>();
            float inputMagnitude = Mathf.Clamp01(input.magnitude);

            // カメラ基準の移動方向ベクトルを計算（XZ平面）
            if (_cameraTransform != null)
            {
                Vector3 camForward = _cameraTransform.forward;
                Vector3 camRight = _cameraTransform.right;
                camForward.y = 0f;
                camRight.y = 0f;
                camForward.Normalize();
                camRight.Normalize();

                Vector3 moveVector = camForward * input.y + camRight * input.x;
                if (moveVector.sqrMagnitude > MinMoveSqrMagnitude)
                {
                    _moveDirection = moveVector.normalized;
                }
                else
                {
                    _moveDirection = Vector3.zero;
                }
            }

            // 速度計算（ダッシュデフォルト ＆ スティック倒し量 ＆ キーボード歩行切り替え）
            bool isModifierPressed = _actions.Player.Sprint.IsPressed();
            bool isWalkingMode = _walkOnModifierKey ? isModifierPressed : !isModifierPressed;

            float maxSpeedForCurrentMode = isWalkingMode ? _walkSpeed : _runSpeed;
            _currentMoveSpeed = maxSpeedForCurrentMode * inputMagnitude;

            // 0.0(停止) 〜 1.0(最高速ダッシュ) の正規化速度
            NormalizedMoveSpeed = _runSpeed > 0f ? (_currentMoveSpeed / _runSpeed) : 0f;

            // キャラクターの目標の向き（実際の回転はFixedUpdateで行う）
            // ADS中はカメラの左右の向きに合わせ、それ以外は移動方向へ向ける
            _isAiming = _cameraBehavior != null && _actions.Player.FocusAim.IsPressed();
            if (_isAiming)
            {
                _targetRotation = Quaternion.Euler(0f, _cameraBehavior.Yaw, 0f);
            }
            else if (_moveDirection.sqrMagnitude > MinMoveSqrMagnitude)
            {
                _targetRotation = Quaternion.LookRotation(_moveDirection, Vector3.up);
            }

            // ジャンプの検知
            if (_actions.Player.Jump.triggered && IsGrounded && !_isJumpRequested)
            {
                _isJumpRequested = true;
                OnJumpStarted?.Invoke();
            }

            // ADS
            if(_cameraBehavior != null)
            {
                _cameraBehavior.SetAds(_isAiming);
            }

            // フォノンキネシスが起動中かどうか（Toggle前後どちらでも検知できるよう記録）
            bool wasKinesisActive = _phononkinesis != null && _phononkinesis.IsActive;

            // フォノンキネシス
            if (_phononkinesis != null)
            {
                // 終わらせる操作はいつでも受け付け、始める操作だけ同時に使えない能力の使用中は無視する
                bool canToggleKinesis = _phononkinesis.IsActive || CanUseAbility(PlayerAbility.Phononkinesis);
                if (_actions.Player.LayoutMode.triggered && canToggleKinesis)
                {
                    _phononkinesis.TogglePhononkinesis();
                }
            }

            // 新版は押している間だけ持つので、押した・離したの判断も新版に任せる
            bool wasHoldingObject = _newPhononkinesis != null && _newPhononkinesis.IsHolding;
            if (_newPhononkinesis != null)
            {
                _newPhononkinesis.UpdateControl(_actions.Player.LayoutMode, CanUseAbility(PlayerAbility.Phononkinesis));
            }

            bool isKinesisActive = wasKinesisActive || (_phononkinesis != null && _phononkinesis.IsActive)
                || wasHoldingObject || (_newPhononkinesis != null && _newPhononkinesis.IsHolding);

            // 波照射
            if (_waveEmitter != null)
            {
                // 撃っている最中でなければ、同時に使えない能力（エコーなど）の使用中は撃ち始めさせない
                bool isWaveBlocked = !_waveEmitter.IsFiring && !CanUseAbility(PlayerAbility.Wave);
                if (isKinesisActive || isWaveBlocked)
                {
                    // サーチ中・ホールド中や、同時に使えない能力の使用中は発射・切り替えを無効化し、発射ボタン離し待ちにする
                    _isWaitingFireRelease = true;
                    _waveEmitter.SetTriggerHeld(false);
                }
                else
                {
                    // 配置確定時などに押された発射ボタン（左クリック等）が一度離されるまで待機
                    if (_isWaitingFireRelease && !_actions.Player.Fire.IsPressed())
                    {
                        _isWaitingFireRelease = false;
                    }

                    bool canUseWave = !_isWaitingFireRelease;
                    _waveEmitter.SetTriggerHeld(canUseWave && _actions.Player.Fire.IsPressed());

                    if (canUseWave)
                    {
                        if (_actions.Player.SwitchWave.triggered)
                        {
                            _waveEmitter.SelectNextSource();
                        }
                        if (_actions.Player.ToggleFireMode.triggered)
                        {
                            _waveEmitter.ToggleFireShape();
                        }
                    }
                }
            }

            // EchoLocation
            if (_echoController != null)
            {
                // ADS中かどうかでエコーのエフェクトを切り替えるため、ON/OFFの操作より先に伝える
                _echoController.IsAiming = _isAiming;
                // 終わらせる操作はいつでも受け付け、始める操作だけ同時に使えない能力の使用中は無視する
                bool canToggleEcho = _echoController.IsScanRequested || CanUseAbility(PlayerAbility.Echolocation);
                if (_actions.Player.EchoScan.triggered && canToggleEcho)
                {
                    _echoController.ToggleScan();
                }
            }
        }

        /// <summary>
        /// 物理演算の更新（毎フレーム安定した力・速度を適用）
        /// </summary>
        void FixedUpdate()
        {
            // 1. 水平方向の物理移動（linearVelocity）
            Vector3 targetVelocity = _moveDirection * _currentMoveSpeed;
            _rb.linearVelocity = new Vector3(targetVelocity.x, _rb.linearVelocity.y, targetVelocity.z);

            // 2. 回転（Transformを直接書き換えると補間に上書きされるため、Rigidbody経由で回す）
            _rb.MoveRotation(_isAiming
                ? _targetRotation
                : Quaternion.RotateTowards(_rb.rotation, _targetRotation, _rotateSpeed * Time.fixedDeltaTime));

            // 3. ジャンプの物理適用
            if (_isJumpRequested)
            {
                // 上方向速度を初速へ直接設定し、質量や直前の縦速度に依らず最高到達点を一定に保つ
                float initialJumpVelocity = ComputeInitialJumpVelocity();
                _rb.linearVelocity = new Vector3(_rb.linearVelocity.x, initialJumpVelocity, _rb.linearVelocity.z);
                _isJumpRequested = false;
            }

            // 4. プレイヤー専用の重力適用（全体重力との差分のみを加算し、他の物理オブジェクトへ影響させない）
            ApplyCustomGravity();
        }

        private float ComputeInitialJumpVelocity()
        {
            float height = Mathf.Max(MinJumpHeight, _jumpHeight);
            float timeToApex = Mathf.Max(MinTimeToJumpApex, _timeToJumpApex);
            return (2f * height) / timeToApex;
        }

        private float ComputeUpGravityMagnitude()
        {
            float height = Mathf.Max(MinJumpHeight, _jumpHeight);
            float timeToApex = Mathf.Max(MinTimeToJumpApex, _timeToJumpApex);
            return (2f * height) / (timeToApex * timeToApex);
        }

        private void ApplyCustomGravity()
        {
            if (_rb == null || !_rb.useGravity) return;

            float upGravity = ComputeUpGravityMagnitude();
            float fallMultiplier = Mathf.Max(MinFallGravityMultiplier, _fallGravityMultiplier);
            bool isFalling = _rb.linearVelocity.y < 0f;
            float targetGravityY = isFalling ? -(upGravity * fallMultiplier) : -upGravity;

            float extraGravityY = targetGravityY - Physics.gravity.y;
            _rb.AddForce(Vector3.up * extraGravityY, ForceMode.Acceleration);
        }

        /// <summary>
        /// プレイヤーの基準となるメインカメラ（CameraBehavior 付きのカメラ）を判別して取得する。
        /// </summary>
        private static Camera ResolveGameplayCamera(out CameraBehavior cameraBehavior)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null && mainCam.TryGetComponent(out cameraBehavior))
            {
                return mainCam;
            }

            cameraBehavior = FindFirstObjectByType<CameraBehavior>();
            if (cameraBehavior != null && cameraBehavior.TryGetComponent(out Camera behaviorCam))
            {
                return behaviorCam;
            }

            cameraBehavior = null;
            return mainCam;
        }

        private void InjectCameraReference(Camera cam, CameraBehavior cameraBehavior)
        {
            // CameraBehavior コンポーネントを保持
            _cameraBehavior = cameraBehavior;
            if (_cameraBehavior != null)
            {
                _cameraBehavior.SetAdsTransforms(_adsPosition, _aimPivot);
            }

            // 演出カメラ切替時も行動のターゲットベクトルが変わらないよう、
            // CameraBehavior が管理する独立した通常カメラ姿勢 Transform を基準として渡す
            Transform actionCameraTransform = _cameraBehavior != null
                ? _cameraBehavior.GameplayPoseTransform
                : cam.transform;

            _cameraTransform = actionCameraTransform;

            // WaveEmitter へ照準基準を渡す
            if (_waveEmitter != null)
            {
                _waveEmitter.AimOrigin = actionCameraTransform;
            }
            // EchoController へ描画カメラと正面基準を渡す
            if (_echoController != null)
            {
                _echoController.TargetCamera = cam;
                if (_echoController.DirectionTransform == null)
                {
                    _echoController.DirectionTransform = actionCameraTransform; // 正面基準も通常カメラ姿勢に
                }
            }
            // Phononkinesis へ基準 Transform を渡す
            if (_phononkinesis != null)
            {
                _phononkinesis.CameraTransform = actionCameraTransform;
            }
            if (_newPhononkinesis != null)
            {
                _newPhononkinesis.CameraTransform = actionCameraTransform;
                _newPhononkinesis.ViewCamera = cam;
            }
        }
    }
}
