using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Aura.Core;
using Aura.Effect;
using Aura.Gimmick;
using Aura.Wave;

namespace Aura.Kinesis
{
    [RequireComponent(typeof(LineRenderer))]
    public class Phononkinesis : MonoBehaviour
    {
        public enum State
        {
            Inactive,   // 通常時（能力OFF）
            Searching,  // オブジェクト探索中（能力ON・未選択）
            Holding     // オブジェクト掴み・運搬中
        }

        [Header("State")]
        [SerializeField] private State _currentState = State.Inactive;
        public State CurrentState => _currentState;
        public bool IsActive => _currentState != State.Inactive;

        [Header("Control Mode (操作方法)")]
        [Tooltip("HoldToCarry：押している間だけ持つ（新版）\nLegacyToggle：狙うモードに入り、決定ボタンで掴む・離す（旧版）")]
        [SerializeField] private PhononkinesisControlMode _controlMode = PhononkinesisControlMode.HoldToCarry;
        [Tooltip("新版（HoldToCarry）の設定。旧版では使わない")]
        [SerializeField] private PhononkinesisHoldControl _holdControl = new PhononkinesisHoldControl();
        public bool IsHoldMode => _controlMode == PhononkinesisControlMode.HoldToCarry;
        /// <summary>新版で、今ボタンを押せば持てる物（無ければ null）。</summary>
        public PhononkinesisTarget HoldCandidate => IsHoldMode ? _holdControl.CurrentCandidate : null;

        [Header("Raycast & Detection")]
        [Tooltip("掴める最大射程距離（メートル）")]
        [SerializeField] private float _maxRaycastDistance = 20.0f;
        [Tooltip("掴む対象とするレイヤー")]
        [SerializeField] private LayerMask _grabbableLayer = ~0;

        [Header("Distance & Movement Settings")]
        [Tooltip("現在の距離（メートル）")]
        [SerializeField] private float _currentDistance = 6.0f;
        [SerializeField] private float _minDistance = 2.0f;
        [SerializeField] private float _maxDistance = 25.0f;
        private float _activeMinDistance;
        private float _activeMaxDistance;
        [SerializeField] private float _marginPlayerWidth = 1.2f; // プレイヤーの横幅分の余裕
        [SerializeField] private float _marginPlayerHeight = 4.0f; // プレイヤーの上方向の余裕（ジャンプ中含む）

        [Header("Distance Adjustment Sensitivity")]
        [Tooltip("マウスホイール1ノッチあたりの移動量（メートル）")]
        [SerializeField] private float _wheelStep = 0.2f;
        [Tooltip("コントローラーボタン長押し時の移動速度（メートル/秒）")]
        [SerializeField] private float _controllerSpeed = 8.0f;

        [Header("Physics Settings (重さと追従挙動)")]
        [Tooltip("追従の基準速度")]
        [SerializeField] private float _baseFollowSpeed = 15.0f;
        [Tooltip("重さによる影響度")]
        [SerializeField] private float _massWeightFactor = 0.5f;
        [Tooltip("追従時の最大速度制限")]
        [SerializeField] private float _maxVelocity = 25.0f;

        private const int ObstacleCastBufferSize = 16;
        private const int IgnoreRaycastLayer = 2;
        private const string BeamPointNamePrefix = "BeamPoint";
        private const float DefaultObstacleMargin = 0.05f;
        private const float DefaultObstacleCastRadius = 0.35f;
        private const float MinObstacleCastRadius = 0.15f;
        private const float MaxObstacleCastRadius = 1.0f;
        private const float MinObstacleCastDistance = 0.01f;
        private const float DefaultAutoReleaseDeviationDistance = 7.0f;
        private const float DefaultAutoReleaseExtraRange = 6.0f;
        private const float DefaultAutoReleaseGraceDuration = 1.5f;
        private const float DefaultStuckMinDeviationDistance = 0.6f;
        private const float DefaultStuckProgressSpeedThreshold = 1.5f;
        private const float DefaultStuckDetectDelay = 0.15f;
        private const float StuckAssistRampDuration = 0.25f;
        private const float DefaultStuckPushOutSpeed = 2.5f;
        private const float DefaultStuckLiftSpeed = 2.2f;
        private const float DefaultStuckSlideDamping = 0.6f;
        private const float CeilingNormalYThreshold = 0.5f;
        private const float FloorNormalYThreshold = 0.5f;
        private const float FloorOnlyNormalYThreshold = 0.85f;
        private const float DistanceInputDeadzone = 0.01f;
        private const float ObstacleDistanceSyncTolerance = 0.4f;
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private static readonly Color DefaultStretchWarningColor = new Color(1.0f, 0.25f, 0.15f, 0.85f);

        [Header("Visual Effects（レイの可視化）")]
        [Tooltip("ビームの太さ")]
        [SerializeField] private float _beamWidth = 0.1f;
        [Tooltip("探索中のビーム色")]
        [SerializeField] private Color _searchColor = new Color(0.2f, 0.8f, 1.0f, 0.5f);
        [Tooltip("掴み中のビーム色")]
        [SerializeField] private Color _lockColor = new Color(1.0f, 0.6f, 0.0f, 0.6f);
        [Tooltip("限界乖離により自動リリースが近づいたときの警告色")]
        [SerializeField] private Color _stretchWarningColor = DefaultStretchWarningColor;

        [Header("Obstacle Clamp (壁・床手前クランプ)")]
        [Tooltip("目標位置が壁や床の奥へ入り込まないよう、障害物の手前にクランプするか")]
        [SerializeField] private bool _isObstacleClampEnabled = true;
        [Tooltip("目標位置クランプで障害物とみなすレイヤー（通常は Ignore Raycast 以外）")]
        [SerializeField] private LayerMask _obstacleMask = ~(1 << IgnoreRaycastLayer);
        [Tooltip("障害物表面から手前に確保する余白（メートル）")]
        [SerializeField, Min(0f)] private float _obstacleMargin = DefaultObstacleMargin;

        [Header("Auto Release (限界乖離時の自動リリース)")]
        [Tooltip("壁に引っかかる等で極端に離れた状態が続いたとき自動で手を離すか")]
        [SerializeField] private bool _isAutoReleaseEnabled = true;
        [Tooltip("目標位置とオブジェクト実位置のズレがこの距離（メートル）以上続くと自動リリース計測を開始する")]
        [SerializeField, Min(1f)] private float _autoReleaseDeviationDistance = DefaultAutoReleaseDeviationDistance;
        [Tooltip("最大運搬距離を超えてこの距離（メートル）以上プレイヤーから離れると自動リリース計測を開始する")]
        [SerializeField, Min(0f)] private float _autoReleaseExtraRange = DefaultAutoReleaseExtraRange;
        [Tooltip("限界乖離が続いたあと自動リリースされるまでの猶予時間（秒）")]
        [SerializeField, Min(0.1f)] private float _autoReleaseGraceDuration = DefaultAutoReleaseGraceDuration;

        [Header("Stuck Assist (引っかかり時の迂回・浮かせ補正)")]
        [Tooltip("段差や柱の角に引っかかって進めない間、壁法線方向への押し出しと軽い浮かせ補正を行うか")]
        [SerializeField] private bool _isStuckAssistEnabled = true;
        [Tooltip("目標位置とのズレがこの距離（メートル）以上あるときのみスタック判定を行う")]
        [SerializeField, Min(0.1f)] private float _stuckMinDeviationDistance = DefaultStuckMinDeviationDistance;
        [Tooltip("目標方向への前進速度がこの値（m/s）未満ならスタック中とみなす")]
        [SerializeField, Min(0f)] private float _stuckProgressSpeedThreshold = DefaultStuckProgressSpeedThreshold;
        [Tooltip("スタック状態がこの時間（秒）続いたら補正を開始する（瞬間接触での誤作動防止）")]
        [SerializeField, Min(0f)] private float _stuckDetectDelay = DefaultStuckDetectDelay;
        [Tooltip("スタック時に障害物の法線方向へ押し出す補正速度（m/s）")]
        [SerializeField, Min(0f)] private float _stuckPushOutSpeed = DefaultStuckPushOutSpeed;
        [Tooltip("スタック時に段差・縁を乗り越えるための上方向浮かせ速度（m/s）。天井接触時は無効")]
        [SerializeField, Min(0f)] private float _stuckLiftSpeed = DefaultStuckLiftSpeed;
        [Tooltip("スタック時に壁へ垂直に押し込み続ける成分を和らげる割合（0～1）")]
        [SerializeField, Range(0f, 1f)] private float _stuckSlideDamping = DefaultStuckSlideDamping;

        [Header("References")]
        [Tooltip("追従の基準となるカメラ（未アサイン時はメインカメラ）")]
        [SerializeField] private Transform _cameraTransform;
        public Transform CameraTransform { get => _cameraTransform; set => _cameraTransform = value; }
        /// <summary>画角と縦横比を調べるための描画カメラ（姿勢は CameraTransform を使う）。</summary>
        public Camera ViewCamera { get; set; }
        [Tooltip("プレイヤーの頭（三人称時の基準点）")]
        [SerializeField] private Transform _targetHeadTransform;
        [SerializeField] private Transform _playerCenter;
        [SerializeField] private Transform _playerFeet;

        [Header("Effects")]
        [Tooltip("能力 ON の間（選んでいる間と掴んでいる間）、手に出すエフェクト")]
        [SerializeField] private EffectController _playerEffect;
        [Tooltip("掴んでいる間、掴んだ物の中心に出すエフェクト")]
        [SerializeField] private EffectController _heldObjectEffect;
        private State _effectState;

        // 内部変数
        private InputSystem_Actions _actions => GameManager.Actions;
        private PhononkinesisTarget _heldTarget;
        private PhononkinesisTarget _currentTarget;
        private RaycastHit _currentHit;
        private bool _hasTarget;
        private bool _hasRaycastHit;
        private Vector3 _currentAimEndPoint;
        private readonly RaycastHit[] _raycastBuffer = new RaycastHit[16];
        private readonly RaycastHit[] _obstacleCastBuffer = new RaycastHit[ObstacleCastBufferSize];
        private readonly List<Collider> _targetColliderBuffer = new List<Collider>();
        private bool _isHeldTargetBeamPoint;
        private bool _isWallClamped;
        private float _heldTargetRadius = DefaultObstacleCastRadius;
        private float _stretchElapsedTime;
        private float _stuckElapsedTime;

        // 掴んだ瞬間のローカルオフセット（横・縦）
        private float _localOffsetX;
        private float _localOffsetY;

        // 掴んだ際の回転状態
        private Quaternion _targetRotation;

        private Collider _playerCollider;
        private Collider _heldTargetCollider;
        // 狙っている点を渡すだけで、物理では運ばない物（レバーなど）。無ければ null
        private IHoldAimReceiver _heldAimReceiver;

        private LineRenderer _lineRenderer;

        public PhononkinesisTarget HeldTarget => _heldTarget;
        public bool HasTarget => _hasTarget;
        /// <summary>探索中にビームが当たっていて、今掴める対象（無ければ null）。</summary>
        public PhononkinesisTarget CurrentTarget => _hasTarget ? _currentTarget : null;
        /// <summary>
        /// 狙っている位置（HUD のカーソル用）。探している間はレイの当たった所（何にも当たらなければ射程の端）、
        /// 掴んでいる間は掴んでいる物の位置
        /// </summary>
        public Vector3 AimPoint => _currentState == State.Holding && _heldTarget != null && _heldTarget.Rb != null
            ? _heldTarget.Rb.position
            : _currentAimEndPoint;

        private void Awake()
        {
            SetupLineRenderer();
            _playerCollider = GetComponent<Collider>();
        }

        private void OnEnable()
        {

        }

        private void OnDisable()
        {
            CancelHoldControl();

            if (_currentState == State.Holding)
            {
                ReleaseObject();
            }

            // 無効の間は Update が動かず切り替えを検知できないので、ここで止める
            if (_playerEffect != null) _playerEffect.Release();
            if (_heldObjectEffect != null) _heldObjectEffect.Release();
            _effectState = State.Inactive;
        }

        private void Start()
        {
            // 素材が Play On Awake のままでも、能力 OFF のときに出ないよう一度止めて状態に合わせる
            if (_playerEffect != null) _playerEffect.Release();
            if (_heldObjectEffect != null) _heldObjectEffect.Release();
            _effectState = State.Inactive;
            UpdateEffects();

            if (_cameraTransform == null && Camera.main != null)
            {
                _cameraTransform = Camera.main.transform;
            }
            if (ViewCamera == null)
            {
                ViewCamera = Camera.main;
            }
        }

        private void Update()
        {
            // 状態の切り替えは多くの場所で起きるので、ここでまとめて検知する
            UpdateEffects();

            if (_currentState == State.Inactive)
            {
                if(_lineRenderer != null)
                    _lineRenderer.enabled = false;
                return;
            }
            if (_cameraTransform == null) return;

            switch (_currentState)
            {
                case State.Searching:
                    UpdateSearching();
                    break;

                case State.Holding:
                    UpdateHolding();
                    break;
            }
            // ビーム見た目更新
            UpdateLaserVisual();
        }

        private void FixedUpdate()
        {
            if (_currentState == State.Holding && _heldTarget != null && _heldTarget.Rb != null && !_heldTarget.Rb.isKinematic)
            {
                if (_heldAimReceiver != null)
                {// 自分で動き方を決める物は、運ぶための補正をかけずに狙っている点だけ渡す
                    _heldAimReceiver.ReceiveHoldAim(CalculateTargetPosition());
                }
                else
                {
                    ApplyPhysicsFollow();
                }
            }
        }

        private void LateUpdate()
        {
            // 掴んだ物は物理で動くので、動き終わったあとに中心へ合わせる
            if (_currentState == State.Holding && _heldObjectEffect != null && _heldTargetCollider != null)
            {
                _heldObjectEffect.transform.position = _heldTargetCollider.bounds.center;
            }
        }

        /// <summary>状態が変わったときだけ、手のエフェクト（能力 ON の間）と掴んだ物のエフェクト（掴んでいる間）を切り替える。</summary>
        private void UpdateEffects()
        {
            if (_currentState == _effectState) return;

            SetEffectPlaying(_playerEffect, _effectState != State.Inactive, _currentState != State.Inactive);
            SetEffectPlaying(_heldObjectEffect, _effectState == State.Holding, _currentState == State.Holding);
            _effectState = _currentState;
        }

        private static void SetEffectPlaying(EffectController effect, bool wasPlaying, bool isPlaying)
        {
            if (effect == null || wasPlaying == isPlaying) return;

            if (isPlaying) effect.Play();
            else effect.Release();
        }

        public void TogglePhononkinesis()
        {
            if (_currentState == State.Inactive)
            {
                _currentState = State.Searching;
            }
            else
            {
                if (_currentState == State.Holding)
                {
                    ReleaseObject();
                }
                _currentState = State.Inactive;
                if(_lineRenderer != null)
                    _lineRenderer.enabled = false;
            }
        }

        // ---- 新版（PhononkinesisHoldControl）とのつなぎ ----

        internal float MaxRaycastDistance => _maxRaycastDistance;
        internal LayerMask GrabbableLayer => _grabbableLayer;
        internal Vector3 OriginPosition => GetOriginPosition();

        /// <summary>新版の入力と候補を更新する。PlayerController が毎フレーム呼ぶ。</summary>
        public void UpdateHoldControl(InputAction holdAction, bool canStart)
        {
            _holdControl.UpdateControl(this, holdAction, canStart);
        }

        /// <summary>新版で持っている物を離し、候補も消す。旧版では何もしない。</summary>
        public void CancelHoldControl()
        {
            if (IsHoldMode) _holdControl.Cancel(this);
        }

        internal PhononkinesisTarget FindDirectTarget()
        {
            CastAimRay();
            if (!_hasRaycastHit) return null;

            PhononkinesisTarget target = _currentHit.collider.GetComponentInParent<PhononkinesisTarget>();
            return target != null && target.CanBeGrabbed ? target : null;
        }

        internal void BeginHold(PhononkinesisTarget target)
        {
            _currentTarget = null;
            _hasTarget = false;
            GrabObject(target);
        }

        internal void EndHold()
        {
            if (IsActive) TogglePhononkinesis();
        }

        // 新版は押し直すまで拾わないので、探索には戻さず終える
        private State GetStateAfterHoldLost()
        {
            return IsHoldMode ? State.Inactive : State.Searching;
        }

        /// <summary>
        /// ① 探索状態（カメラの照準先へ向かって基準点からレイを飛ばし、LineRendererと判定を完全一致させる）
        /// </summary>
        private void UpdateSearching()
        {
            CastAimRay();

            // 3. 当たった対象が PhononkinesisTarget を持っていればロックオン可能にする
            if (_hasRaycastHit)
            {
                PhononkinesisTarget target = _currentHit.collider.GetComponentInParent<PhononkinesisTarget>();

                if (target != null && target.CanBeGrabbed)
                {
                    _currentTarget = target;
                    _hasTarget = true;

                    // 掴むボタン (Confirmed)
                    if (_actions.Player.Confirmed.triggered)
                    {
                        GrabObject(_currentTarget);
                    }
                    return;
                }
            }

            _currentTarget = null;
            _hasTarget = false;
        }

        // 画面中央の狙いの先へレイを飛ばし、当たった物と到達点を記録する（新版・旧版で共用）
        private void CastAimRay()
        {
            Vector3 origin = GetOriginPosition();
            Vector3 camPos = _cameraTransform.position;
            Vector3 camForward = _cameraTransform.forward;

            // 1. カメラから画面中央（クロスヘア方向）へレイを飛ばし、狙っている目標点 aimPoint を求める
            float camRayDistance = _maxRaycastDistance + Vector3.Distance(camPos, origin);
            Vector3 aimPoint = TryRaycastIgnoreSelf(camPos, camForward, camRayDistance, out RaycastHit camHit)
                ? camHit.point
                : camPos + (camForward * camRayDistance);

            // 2. LineRendererの始点（頭 or カメラ）から aimPoint に向かう向きを計算して判定レイを飛ばす
            Vector3 toAim = aimPoint - origin;
            Vector3 rayDir = (toAim.sqrMagnitude > 0.0001f && Vector3.Dot(toAim, camForward) > 0f)
                ? toAim.normalized
                : camForward;

            _hasRaycastHit = TryRaycastIgnoreSelf(origin, rayDir, _maxRaycastDistance, out _currentHit);
            _currentAimEndPoint = _hasRaycastHit
                ? _currentHit.point
                : origin + (rayDir * _maxRaycastDistance);
        }

        /// <summary>
        /// プレイヤー自身（および子階層）のコライダーを除外して最も近いヒットを取得する
        /// </summary>
        private bool TryRaycastIgnoreSelf(Vector3 origin, Vector3 direction, float maxDistance, out RaycastHit nearestHit)
        {
            int hitCount = Physics.RaycastNonAlloc(origin, direction, _raycastBuffer, maxDistance, _grabbableLayer);
            float closestDist = float.MaxValue;
            nearestHit = default;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _raycastBuffer[i];
                if (hit.collider == null) continue;
                if (hit.collider.transform.IsChildOf(transform)) continue;

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    nearestHit = hit;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// オブジェクトを掴む（現在の位置を完全に維持して初期化）
        /// </summary>
        private void GrabObject(PhononkinesisTarget target)
        {
            _heldTarget = target;
            _heldTargetCollider = _heldTarget.GetComponentInChildren<Collider>();
            _heldAimReceiver = _heldTarget.GetComponentInParent<IHoldAimReceiver>();
            _isHeldTargetBeamPoint = _heldTarget.TryGetComponent<BeamPoint>(out _);
            _isWallClamped = false;
            _heldTargetRadius = ComputeTargetCastRadius(_heldTarget);
            _stretchElapsedTime = 0f;
            _stuckElapsedTime = 0f;
            _heldTarget.OnGrabbed();

            _targetRotation = _heldTarget.Rb.rotation;

            // 基準点（一人称ならカメラ、三人称なら頭）
            Vector3 origin = GetOriginPosition();
            Vector3 toObj = _heldTarget.Rb.position - origin;

            // カメラのローカル軸（X:横, Y:縦, Z:前方）に分解して初期オフセットを記録
            _localOffsetX = Vector3.Dot(toObj, _cameraTransform.right);
            _localOffsetY = Vector3.Dot(toObj, _cameraTransform.up);
            _currentDistance = Vector3.Dot(toObj, _cameraTransform.forward);

            // クランプ範囲を現在距離に応じて安全に調整
            //遠くでつかんだ場合はその位置を一旦の上限とする
            _activeMaxDistance = Mathf.Max(_maxDistance, _currentDistance);
            //近距離でつかんだ場合は0.5fを最低距離とする
            _activeMinDistance = Mathf.Min(_minDistance, Mathf.Max(0.5f, _currentDistance));

            _currentState = State.Holding;
        }

        /// <summary>
        /// 運搬状態
        /// </summary>
        private void UpdateHolding()
        {
            // 対象が破棄された、または外部（ビーム停止・リセット等）でKinematicに戻された場合は手を離してサーチへ戻る
            if (_heldTarget == null || _heldTarget.Rb == null || _heldTarget.Rb.isKinematic)
            {
                ReleaseObject();
                _currentState = GetStateAfterHoldLost();
                _currentTarget = null;
                _hasTarget = false;
                return;
            }

            // ホイールやコントローラーでの距離調整
            HandleDistanceAdjustment();

            // 引っかかり等で限界距離以上に離れ続けた場合は自動リリースして Inactive へ戻す
            if (CheckAndHandleAutoRelease())
            {
                return;
            }

            // キャンセルボタン (Cancel): 波（BeamPoint）を掴んでいる場合は全支点の曲がりをリセットしてサーチ状態に戻る
            if (_actions.Player.Cancel.triggered)
            {
                if (_heldTarget.TryGetComponent(out BeamPoint beamPoint) && beamPoint.Emitter != null)
                {
                    WaveEmitter emitter = beamPoint.Emitter;
                    ReleaseObject();
                    emitter.ResetBend();
                    _currentState = GetStateAfterHoldLost();
                    _currentTarget = null;
                    _hasTarget = false;
                    return;
                }
            }

            // 配置確定ボタン (Confirmed)。新版は持つボタンを離したときだけ手放すので使わない
            if (!IsHoldMode && _actions.Player.Confirmed.triggered)
            {
                ReleaseObject();
                _currentState = State.Inactive;
                if(_lineRenderer != null)
                    _lineRenderer.enabled = false;
            }
        }

        /// <summary>
        /// 物理追従の計算
        /// </summary>
        private void ApplyPhysicsFollow()
        {
            Rigidbody rb = _heldTarget.Rb;
            Vector3 targetPos = CalculateTargetPosition();
            Vector3 diff = targetPos - rb.position;

            float mass = Mathf.Max(1.0f, rb.mass);
            float followSpeed = _baseFollowSpeed / (1.0f + mass * _massWeightFactor);

            Vector3 desiredVelocity = diff * followSpeed;
            ApplyStuckAssist(rb, diff, ref desiredVelocity);

            if (desiredVelocity.sqrMagnitude > _maxVelocity * _maxVelocity)
            {
                desiredVelocity = desiredVelocity.normalized * _maxVelocity;
            }
            if(IsPlayerAboveOrRiding() && desiredVelocity.y > 0f)
            {//プレイヤーが上部にいる場合は上昇推力を０
                desiredVelocity.y = 0f;
            }
            if (IsNearOrTouchingPlayer())
            {//プレイヤーに接触している場合はプレイヤーに向かう推力をゼロにする
                //プレイヤーの中心座標
                Vector3 playerCenter = _playerCenter != null ?
                                        _playerCenter.position : transform.position;
                Vector3 toPlayer = (playerCenter - rb.position).normalized;

                //速度ベクトルとプレイや間でのベクトルの内積(プレイヤーに向かう度合い)
                //(正：プレイヤーに近づく　負：プレイヤーから離れる)
                float approachSpeed = Vector3.Dot(desiredVelocity, toPlayer);

                if(approachSpeed > 0f)
                {//プレイヤーに向かう成分のみ引く
                    desiredVelocity -= toPlayer * approachSpeed;
                }
            }

            rb.linearVelocity = desiredVelocity;
            // 回って動く物（レバーなど）は、向きを戻すと動けなくなるので戻さない
            if (!_heldTarget.CanRotateWhileHeld)
            {
                rb.MoveRotation(_targetRotation);
                rb.angularVelocity = Vector3.zero;
            }
        }

        /// <summary>
        /// プレイヤーがオブジェクトに乗っている、または真上の空間にいるかを判定
        /// </summary>
        /// <returns></returns>
        private bool IsPlayerAboveOrRiding()
        {
            if (_heldTarget == null || _heldTarget.Rb == null) return false;
            if (_heldTarget.IsPlayerRiding) return true;
            // プレイヤーの足元座標と中心座標
            Vector3 feetPos = _playerFeet != null ? _playerFeet.position : transform.position;
            Vector3 objPos = _heldTarget.Rb.position;
            // 足元がオブジェクトの中心より下にあるなら「上にはいない」
            if (feetPos.y < objPos.y) return false;
            // オブジェクトのコライダー範囲（＋プレイヤーの半径マージン）の真上にいるかチェック
            Collider col = _heldTargetCollider;
            if (col != null)
            {
                Bounds b = col.bounds;

                bool inX = feetPos.x >= b.min.x - _marginPlayerWidth && feetPos.x <= b.max.x + _marginPlayerWidth;
                bool inZ = feetPos.z >= b.min.z - _marginPlayerWidth && feetPos.z <= b.max.z + _marginPlayerWidth;
                // オブジェクトの上面から上方向 4m 以内に足がある（ジャンプ中含む）なら真上とみなす
                bool inY = feetPos.y <= b.max.y + _marginPlayerHeight;
                return inX && inZ && inY;
            }
            return false;
        }

        private bool IsNearOrTouchingPlayer()
        {
            if(_heldTarget == null || _heldTarget.Rb == null) return false;
            if(_heldTarget.IsTouchingPlayer) return true;

            if(_playerCollider != null && _heldTargetCollider != null)
            {
                Vector3 playerCenter = _playerCenter != null ? _playerCenter.position : transform.position;
                // ターゲットの表面からプレイヤー表面までで最も近い点
                Vector3 closestOnTarget = _heldTargetCollider.ClosestPoint(playerCenter);
                // プレイヤーの表面からターゲット表面までで最も近い点
                Vector3 closestOnPlayer = _playerCollider.ClosestPoint(closestOnTarget);
                float surfaceDistance = Vector3.Distance(closestOnTarget, closestOnPlayer);
                return surfaceDistance < _minDistance;
            }
            return false;
        }

        /// <summary>
        /// 目標座標の計算（掴んだ時の相対位置 + 距離調整）
        /// </summary>
        private Vector3 CalculateTargetPosition()
        {
            Vector3 origin = GetOriginPosition();

            // 基準点 + (横オフセット) + (縦オフセット) + (前方距離)
            Vector3 targetPos = origin 
                 + (_cameraTransform.right * _localOffsetX) 
                 + (_cameraTransform.up * _localOffsetY) 
                 + (_cameraTransform.forward * _currentDistance);

            // 壁や床の奥を目標にし続けて押し付け・引っかかりが起きるのを防ぐため、障害物の手前にクランプする
            if (_isObstacleClampEnabled && _heldTarget != null && !_heldTarget.CanRotateWhileHeld && !_isHeldTargetBeamPoint)
            {
                targetPos = ClampTargetPositionByObstacles(origin, targetPos, out _isWallClamped);
            }
            else
            {
                _isWallClamped = false;
            }

            // 狙っている点を渡すだけの物は体にぶつかってこないので、高さを抑えない
            if(_heldAimReceiver == null && IsPlayerAboveOrRiding())
            {
                // プレイヤーの足元の座標
                float maxAllowedY = _heldTarget.Rb.position.y;
                if(targetPos.y > maxAllowedY)
                {
                    targetPos.y = maxAllowedY;
                }
            }

            return targetPos;
        }

        /// <summary>
        /// 視点に応じた基準点の取得
        /// </summary>
        private Vector3 GetOriginPosition()
        {
            if (GameSettings.Instance != null && GameSettings.Instance.IsFirstPersonMode)
            {
                return _cameraTransform.position;
            }
            else if (_targetHeadTransform != null)
            {
                return _targetHeadTransform.position;
            }
            else
            {
                return _cameraTransform.position;
            }
        }

        private void HandleDistanceAdjustment()
        {
            float distanceInput = _actions.Player.AdjustDistance.ReadValue<float>();
            if (Mathf.Abs(distanceInput) > DistanceInputDeadzone) //微細な入力検知
            {
                // 入力デバイス検知
                var activeControl = _actions.Player.AdjustDistance.activeControl;
                bool isMouse = activeControl != null && activeControl.device is Mouse;

                // 狙っている点を渡すだけの物は体にぶつかってこないので、近くても距離を変えられるようにする
                bool isGuardingPlayer = _heldAimReceiver == null;
                if (isGuardingPlayer && (IsPlayerAboveOrRiding() || IsNearOrTouchingPlayer())
                    && distanceInput < -DistanceInputDeadzone)
                {//プレイヤーに接触した状態で、距離を縮める入力があった場合は、距離調整を無効化する
                    return;
                }

                float actualDistance = Vector3.Dot(
                    _heldTarget.Rb.position - GetOriginPosition(),
                    _cameraTransform.forward);

                if (isGuardingPlayer && IsNearOrTouchingPlayer() && distanceInput > DistanceInputDeadzone)
                {//プレイヤーに接触した状態で、距離を伸ばす入力があって
                //目標距離が実際のオブジェクトの位置より手前にめり込んでいる場合同期
                    if (actualDistance > _currentDistance)
                    {
                        _currentDistance = actualDistance;
                    }
                }

                // 障害物に引っかかっている間は、乖離を広げる方向の距離変更を抑止して解消時の急発進を防ぐ
                if (!CanAdjustDistanceWithObstacles(distanceInput, actualDistance))
                {
                    return;
                }

                //マウスホイール用の大きな入力検知
                if (isMouse)
                {
                    float scrollDir = Mathf.Sign(distanceInput);
                    _currentDistance += scrollDir * _wheelStep;
                }
                //コントローラー用の小さな入力検知
                else
                {
                    _currentDistance += distanceInput * _controllerSpeed * Time.deltaTime;
                }
            }

            //距離制限
            _currentDistance = Mathf.Clamp(_currentDistance, _activeMinDistance, _activeMaxDistance);

            //一旦の上限より近づいたら、本来の上限値まで戻す
            if (_activeMaxDistance > _maxDistance)
            {
                _activeMaxDistance = Mathf.Max(_maxDistance, _currentDistance);
            }
        }

        /// <summary>
        /// 障害物接触・壁クランプ中の距離入力を検証する。
        /// 引っかかりを悪化させる方向は拒否し、戻す方向は実距離へ同期してから入力を許可する。
        /// </summary>
        private bool CanAdjustDistanceWithObstacles(float distanceInput, float actualDistance)
        {
            if (_heldTarget == null || _heldTarget.CanRotateWhileHeld || _isHeldTargetBeamPoint)
            {
                return true;
            }

            // 最新の壁クランプ状態を取得（入力があったフレームのみ評価）
            CalculateTargetPosition();
            bool hasObstacleContact = _heldTarget.TryGetObstacleContactNormal(out _);

            if (distanceInput > DistanceInputDeadzone)
            {
                // 壁クランプ中、または障害物に当たって手前で止まっている場合はそれ以上伸ばさない
                if (_isWallClamped || (hasObstacleContact && _currentDistance - actualDistance >= ObstacleDistanceSyncTolerance))
                {
                    return false;
                }

                // 引っかかって奥に取り残されている状態から「伸ばす（緩める）」方向へ戻すときは実距離へ同期
                if (hasObstacleContact && actualDistance - _currentDistance >= ObstacleDistanceSyncTolerance)
                {
                    _currentDistance = Mathf.Clamp(actualDistance, _activeMinDistance, _activeMaxDistance);
                }
            }
            else if (distanceInput < -DistanceInputDeadzone)
            {
                // 障害物に引っかかって奥に取り残されている場合はそれ以上縮めない
                if (hasObstacleContact && actualDistance - _currentDistance >= ObstacleDistanceSyncTolerance)
                {
                    return false;
                }

                // 壁の手前で止まっている状態から「縮める（引き戻す）」方向へ戻すときは実距離へ同期
                if ((_isWallClamped || hasObstacleContact) && _currentDistance - actualDistance >= ObstacleDistanceSyncTolerance)
                {
                    _currentDistance = Mathf.Clamp(actualDistance, _activeMinDistance, _activeMaxDistance);
                }
            }

            return true;
        }

        private void ReleaseObject()
        {
            _stretchElapsedTime = 0f;
            _stuckElapsedTime = 0f;
            _isHeldTargetBeamPoint = false;
            _isWallClamped = false;
            _heldTargetCollider = null;
            _heldAimReceiver = null;

            if (_heldTarget != null)
            {
                _heldTarget.OnReleased();
                _heldTarget = null;
            }
        }

        /// <summary>
        /// 段差や柱の角に引っかかって目標へ進めない間、壁法線方向への軽い押し出しと
        /// 上方向の浮かせ補正を加えてスムーズに回避・乗り越えできるようにする。
        /// </summary>
        private void ApplyStuckAssist(Rigidbody rb, Vector3 diff, ref Vector3 desiredVelocity)
        {
            if (!_isStuckAssistEnabled || _heldTarget == null || _heldTarget.CanRotateWhileHeld || _isHeldTargetBeamPoint)
            {
                _stuckElapsedTime = 0f;
                return;
            }

            // プレイヤーが上に乗っている間は浮かせによる空中リフトを防ぐため補正しない
            if (IsPlayerAboveOrRiding())
            {
                _stuckElapsedTime = 0f;
                return;
            }

            float sqrDistance = diff.sqrMagnitude;
            float minDeviationSqr = _stuckMinDeviationDistance * _stuckMinDeviationDistance;
            if (sqrDistance < minDeviationSqr || sqrDistance <= MinDirectionSqrMagnitude)
            {
                _stuckElapsedTime = 0f;
                return;
            }

            if (!_heldTarget.TryGetObstacleContactNormal(out Vector3 obstacleNormal))
            {
                _stuckElapsedTime = 0f;
                return;
            }

            // 床や台の上面のみに押し当てているときは設置動作とみなし、跳ね返りを防ぐため補正しない
            bool isFloorOnlyContact = obstacleNormal.y > FloorOnlyNormalYThreshold;
            if (isFloorOnlyContact)
            {
                _stuckElapsedTime = 0f;
                return;
            }

            Vector3 targetDir = diff / Mathf.Sqrt(sqrDistance);
            float progressSpeed = Vector3.Dot(rb.linearVelocity, targetDir);
            bool isStuck = progressSpeed < _stuckProgressSpeedThreshold;
            if (!isStuck)
            {
                _stuckElapsedTime = 0f;
                return;
            }

            _stuckElapsedTime += Time.fixedDeltaTime;
            if (_stuckElapsedTime < _stuckDetectDelay)
            {
                return;
            }

            float assistWeight = Mathf.Clamp01((_stuckElapsedTime - _stuckDetectDelay) / StuckAssistRampDuration);

            // 壁へ垂直に押し込み続ける成分を和らげ、壁沿いスライドと回避を促す
            float intoObstacleSpeed = Vector3.Dot(desiredVelocity, obstacleNormal);
            if (intoObstacleSpeed < 0f)
            {
                desiredVelocity -= obstacleNormal * (intoObstacleSpeed * _stuckSlideDamping * assistWeight);
            }

            Vector3 assistVelocity = obstacleNormal * (_stuckPushOutSpeed * assistWeight);

            // 天井接触時（法線が下向き）は上方向へ押し付けないよう浮かせを無効化する
            bool isTouchingCeiling = obstacleNormal.y < -CeilingNormalYThreshold;
            if (!isTouchingCeiling)
            {
                assistVelocity += Vector3.up * (_stuckLiftSpeed * assistWeight);
            }

            desiredVelocity += assistVelocity;
        }

        private float ComputeTargetCastRadius(PhononkinesisTarget target)
        {
            if (target == null) return DefaultObstacleCastRadius;

            _targetColliderBuffer.Clear();
            target.GetComponentsInChildren(true, _targetColliderBuffer);

            bool hasBounds = false;
            Bounds combinedBounds = default;
            for (int i = 0; i < _targetColliderBuffer.Count; i++)
            {
                Collider col = _targetColliderBuffer[i];
                if (col == null || col.isTrigger || !col.enabled) continue;

                if (!hasBounds)
                {
                    combinedBounds = col.bounds;
                    hasBounds = true;
                }
                else
                {
                    combinedBounds.Encapsulate(col.bounds);
                }
            }

            if (!hasBounds) return DefaultObstacleCastRadius;

            Vector3 extents = combinedBounds.extents;
            float minExtent = Mathf.Min(extents.x, Mathf.Min(extents.y, extents.z));
            return Mathf.Clamp(minExtent, MinObstacleCastRadius, MaxObstacleCastRadius);
        }

        private Vector3 ClampTargetPositionByObstacles(Vector3 origin, Vector3 desiredPos, out bool isWallClamped)
        {
            isWallClamped = false;

            Vector3 toTarget = desiredPos - origin;
            float castDistance = toTarget.magnitude;
            if (castDistance <= MinObstacleCastDistance)
            {
                return desiredPos;
            }

            Vector3 direction = toTarget / castDistance;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                _obstacleCastBuffer,
                castDistance,
                _obstacleMask,
                QueryTriggerInteraction.Ignore);

            float closestDistance = castDistance;
            RaycastHit closestHit = default;
            bool hasObstacleHit = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _obstacleCastBuffer[i];
                if (hit.collider == null) continue;

                Transform hitTransform = hit.collider.transform;
                if (hitTransform.IsChildOf(transform)) continue;
                if (_heldTarget != null && hitTransform.IsChildOf(_heldTarget.transform)) continue;
                if (hit.collider.name.StartsWith(BeamPointNamePrefix)) continue;

                if (hit.distance < closestDistance)
                {
                    closestDistance = hit.distance;
                    closestHit = hit;
                    hasObstacleHit = true;
                }
            }

            if (!hasObstacleHit)
            {
                return desiredPos;
            }

            // 床・台の上面ではなく、壁や側面へのヒット時のみ「壁クランプ中」とみなす
            isWallClamped = closestHit.normal.y <= FloorNormalYThreshold;

            // ヒット面の法線方向へオブジェクト半径＋余白ぶんオフセットする
            // （台の上面なら真上に着地、壁なら壁面手前へ押し出す）
            float surfaceOffset = _heldTargetRadius + _obstacleMargin;
            return closestHit.point + closestHit.normal * surfaceOffset;
        }

        private bool CheckAndHandleAutoRelease()
        {
            if (!_isAutoReleaseEnabled || _heldTarget == null || _heldTarget.Rb == null)
            {
                _stretchElapsedTime = 0f;
                return false;
            }

            Vector3 origin = GetOriginPosition();
            Vector3 heldPos = _heldTarget.Rb.position;
            float playerDistance = Vector3.Distance(origin, heldPos);
            float maxAllowedPlayerDistance = _activeMaxDistance + _autoReleaseExtraRange;

            bool isExceedingPlayerRange = playerDistance >= maxAllowedPlayerDistance;
            bool isExceedingDeviation = false;

            // 回転軸固定ギミック（レバー等）や BeamPoint は目標ズレでの誤解除を防ぐため距離上限のみ判定する
            if (!_heldTarget.CanRotateWhileHeld && !_isHeldTargetBeamPoint)
            {
                Vector3 targetPos = CalculateTargetPosition();
                float deviationDistance = Vector3.Distance(heldPos, targetPos);
                isExceedingDeviation = deviationDistance >= _autoReleaseDeviationDistance;
            }

            if (isExceedingPlayerRange || isExceedingDeviation)
            {
                _stretchElapsedTime += Time.deltaTime;
                if (_stretchElapsedTime >= _autoReleaseGraceDuration)
                {
                    ReleaseObject();
                    _currentState = State.Inactive;
                    _currentTarget = null;
                    _hasTarget = false;
                    if (_lineRenderer != null)
                    {
                        _lineRenderer.enabled = false;
                    }
                    return true;
                }
            }
            else
            {
                _stretchElapsedTime = 0f;
            }

            return false;
        }

        /// <summary>
        /// LineRenderer の初期セットアップ
        /// </summary>
        private void SetupLineRenderer()
        {
            _lineRenderer = GetComponent<LineRenderer>();
            _lineRenderer.positionCount = 2;
            _lineRenderer.startWidth = _beamWidth;
            _lineRenderer.endWidth = _beamWidth;
            _lineRenderer.useWorldSpace = true;
            _lineRenderer.enabled = false;
            // ★頂点カラーを素直に反映する Sprites/Default シェーダーを優先して適用
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
            {
                _lineRenderer.material = new Material(spriteShader);
            }
        }

        /// <summary>
        /// Gameビュー用のレイ描画ロジック
        /// </summary>
        private void UpdateLaserVisual()
        {
            if (_lineRenderer == null) return;
            // 始点: GetOriginPosition() で判定レイの始点と完全一致させる
            Vector3 startPos = GetOriginPosition();
            if (_currentState == State.Searching)
            {
                _lineRenderer.enabled = true;
                _lineRenderer.startWidth = _beamWidth;
                _lineRenderer.endWidth = _beamWidth;
                // 終点: 判定レイの実際の到達点（壁・床・対象物のヒット位置、または射程限界）
                _lineRenderer.SetPosition(0, startPos);
                _lineRenderer.SetPosition(1, _currentAimEndPoint);
                // ★色の適用（掴める対象に当たっているときだけロック色）
                Color color = _hasTarget ? _lockColor : _searchColor;
                ApplyLineColor(color);
            }
            else if (_currentState == State.Holding && _heldTarget != null)
            {
                // 運搬中: プレイヤーとオブジェクトの中心をビームで繋ぎ続ける
                _lineRenderer.enabled = true;
                _lineRenderer.SetPosition(0, startPos);
                _lineRenderer.SetPosition(1, _heldTarget.Rb.position);
                // ★色の適用（掴み中の色。自動リリース接近時は警告色へ補間）
                float warningRatio = (_isAutoReleaseEnabled && _autoReleaseGraceDuration > 0f)
                    ? Mathf.Clamp01(_stretchElapsedTime / _autoReleaseGraceDuration)
                    : 0f;
                ApplyLineColor(Color.Lerp(_lockColor, _stretchWarningColor, warningRatio));
            }
            else
            {
                _lineRenderer.enabled = false;
            }
        }

        /// <summary>
        /// 頂点カラーとマテリアルプロパティの両方に色を流し込む安全な色変更
        /// </summary>
        private void ApplyLineColor(Color color)
        {
            // 1. 頂点カラーの更新
            _lineRenderer.startColor = color;
            _lineRenderer.endColor = color;
            // 2. マテリアルカラーの直接更新（どのシェーダーでも確実に発色させるための対策）
            if (_lineRenderer.material != null)
            {
                _lineRenderer.material.color = color;
                if (_lineRenderer.material.HasProperty("_BaseColor"))
                {
                    _lineRenderer.material.SetColor("_BaseColor", color);
                }
            }
        }

        private void OnDrawGizmos()
        {
            if (_currentState == State.Searching && _cameraTransform != null)
            {
                Gizmos.color = _hasTarget ? Color.green : Color.red;
                Gizmos.DrawLine(GetOriginPosition(), _currentAimEndPoint);
            }
        }
    }
}
