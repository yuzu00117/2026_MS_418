using System;
using System.Collections.Generic;
using Aura.Core;
using Aura.Echolocation;
using Aura.Effect;
using Aura.Gimmick;
using Aura.Wave;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aura.Kinesis
{
    /// <summary>
    /// 長押し式の念力。ボタンを押した瞬間に画面中央へ最も近い物を 1 つ掴み、押している間だけ運ぶ。
    /// 旧版の Phononkinesis の代わりにプレイヤーへ付けて使う。持つボタンの入力は PlayerController から受け取る。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LineRenderer))]
    public class NewPhononkinesis : MonoBehaviour
    {
        private const int IgnoreRaycastLayer = 2;
        private const int HitBufferSize = 32;
        private const string BeamPointNamePrefix = "BeamPoint";

        // 物を選ぶとき
        private const float HalfScreen = 0.5f;
        private const float MinViewDepth = 0.01f;
        private const float OcclusionEndMargin = 0.05f;
        private const int ClosestPointIterationCount = 3;

        // 運ぶとき
        private const float MinGrabDistance = 0.5f;
        private const float DistanceInputDeadzone = 0.01f;
        private const float ObstacleDistanceSyncTolerance = 0.4f;
        private const float DefaultHeldRadius = 0.35f;
        private const float MinHeldRadius = 0.15f;
        private const float MaxHeldRadius = 1.0f;
        private const float MinObstacleCastDistance = 0.01f;
        private const float WallNormalMaxY = 0.5f;
        private const float FloorOnlyNormalMinY = 0.85f;
        private const float CeilingNormalMaxY = -0.5f;
        private const float StuckAssistRampDuration = 0.25f;

        [Header("物の選び方")]
        [Tooltip("掴める最大射程距離（メートル）")]
        [SerializeField, Min(0f)] private float _maxRaycastDistance = 20f;
        [Tooltip("掴む対象とするレイヤー。壁越しに掴めないよう、壁のレイヤーも含める")]
        [SerializeField] private LayerMask _grabbableLayer = ~0;
        [Tooltip("画面中央からどこまで離れた物を選べるか（画面の高さを 1 とした割合）。\n" +
                 "0 にすると、中央で直接狙った物だけを選ぶ")]
        [SerializeField, Range(0f, 0.5f)] private float _selectionRadius = 0.2f;

        [Header("距離の調整")]
        [Tooltip("運ぶときの最小距離（メートル）")]
        [SerializeField] private float _minDistance = 2f;
        [Tooltip("運ぶときの最大距離（メートル）")]
        [SerializeField] private float _maxDistance = 25f;
        [Tooltip("マウスホイール1ノッチあたりの移動量（メートル）")]
        [SerializeField] private float _wheelStep = 0.2f;
        [Tooltip("コントローラーボタン長押し時の移動速度（メートル/秒）")]
        [SerializeField] private float _controllerSpeed = 8f;

        [Header("物理追従")]
        [Tooltip("追従の基準速度")]
        [SerializeField] private float _baseFollowSpeed = 15f;
        [Tooltip("重さによる影響度")]
        [SerializeField] private float _massWeightFactor = 0.5f;
        [Tooltip("追従時の最大速度制限")]
        [SerializeField] private float _maxVelocity = 25f;
        [Tooltip("プレイヤーが物の真上にいるとみなす、横方向の余裕（メートル）")]
        [SerializeField] private float _marginPlayerWidth = 1.2f;
        [Tooltip("プレイヤーが物の真上にいるとみなす、上方向の余裕（メートル。ジャンプ中を含む）")]
        [SerializeField] private float _marginPlayerHeight = 4f;

        [Header("壁抜け防止")]
        [Tooltip("目標位置が壁や床の奥へ入り込まないよう、障害物の手前で止めるか")]
        [SerializeField] private bool _isObstacleClampEnabled = true;
        [Tooltip("障害物とみなすレイヤー（通常は Ignore Raycast 以外）")]
        [SerializeField] private LayerMask _obstacleMask = ~(1 << IgnoreRaycastLayer);
        [Tooltip("障害物の表面から手前に確保する余白（メートル）")]
        [SerializeField, Min(0f)] private float _obstacleMargin = 0.05f;

        [Header("離れすぎたときの自動解除")]
        [Tooltip("引っかかる等で極端に離れた状態が続いたとき、自動で手を離すか")]
        [SerializeField] private bool _isAutoReleaseEnabled = true;
        [Tooltip("目標位置と物のズレがこの距離（メートル）以上なら、離れすぎとみなす")]
        [SerializeField, Min(1f)] private float _autoReleaseDeviationDistance = 7f;
        [Tooltip("最大距離をこの距離（メートル）以上超えてプレイヤーから離れたら、離れすぎとみなす")]
        [SerializeField, Min(0f)] private float _autoReleaseExtraRange = 6f;
        [Tooltip("離れすぎた状態がこの時間（秒）続いたら手を離す")]
        [SerializeField, Min(0.1f)] private float _autoReleaseGraceDuration = 1.5f;

        [Header("引っかかりの補正")]
        [Tooltip("段差や柱の角に引っかかって進めない間、押し出しと浮かせの補正を行うか")]
        [SerializeField] private bool _isStuckAssistEnabled = true;
        [Tooltip("目標位置とのズレがこの距離（メートル）以上あるときだけ補正する")]
        [SerializeField, Min(0.1f)] private float _stuckMinDeviationDistance = 0.6f;
        [Tooltip("目標へ進む速さがこの値（m/s）未満なら、引っかかっているとみなす")]
        [SerializeField, Min(0f)] private float _stuckProgressSpeedThreshold = 1.5f;
        [Tooltip("引っかかりがこの時間（秒）続いたら補正を始める")]
        [SerializeField, Min(0f)] private float _stuckDetectDelay = 0.15f;
        [Tooltip("障害物から離れる向きへ押し出す速さ（m/s）")]
        [SerializeField, Min(0f)] private float _stuckPushOutSpeed = 2.5f;
        [Tooltip("段差を乗り越えるために浮かせる速さ（m/s）。天井に当たっている間は無効")]
        [SerializeField, Min(0f)] private float _stuckLiftSpeed = 2.2f;
        [Tooltip("壁へ押し込み続ける速さを和らげる割合（0～1）")]
        [SerializeField, Range(0f, 1f)] private float _stuckSlideDamping = 0.6f;

        [Header("参照")]
        [Tooltip("狙いの基準となるカメラ（PlayerController が設定する。未設定ならメインカメラ）")]
        [SerializeField] private Transform _cameraTransform;
        [Tooltip("プレイヤーの頭（三人称時の基準点。未設定ならカメラ）")]
        [SerializeField] private Transform _targetHeadTransform;
        [Tooltip("プレイヤーの中心（未設定ならこのオブジェクトの位置）")]
        [SerializeField] private Transform _playerCenter;
        [Tooltip("プレイヤーの足元（未設定ならこのオブジェクトの位置）")]
        [SerializeField] private Transform _playerFeet;

        [Header("見た目")]
        [Tooltip("ビームの太さ")]
        [SerializeField] private float _beamWidth = 0.1f;
        [Tooltip("掴んでいる間のビームの色")]
        [SerializeField] private Color _lockColor = new Color(1f, 0.6f, 0f, 0.6f);
        [Tooltip("自動解除が近づいたときの警告色")]
        [SerializeField] private Color _stretchWarningColor = new Color(1f, 0.25f, 0.15f, 0.85f);
        [Tooltip("掴んでいる間、手に出すエフェクト")]
        [SerializeField] private EffectController _playerEffect;
        [Tooltip("掴んでいる間、掴んだ物の中心に出すエフェクト")]
        [SerializeField] private EffectController _heldObjectEffect;

        private LineRenderer _lineRenderer;
        private Material _lineMaterial;
        private Collider _playerCollider;
        private readonly RaycastHit[] _hitBuffer = new RaycastHit[HitBufferSize];

        // 毎フレーム GetComponent しないよう、対象ごとに一度だけ集めて覚えておく
        private readonly Dictionary<PhononkinesisTarget, TargetParts> _partsByTarget = new Dictionary<PhononkinesisTarget, TargetParts>();
        private readonly List<PhononkinesisTarget> _staleTargets = new List<PhononkinesisTarget>();
        private readonly List<AimCandidate> _aimCandidates = new List<AimCandidate>();
        private Collider _aimedCollider; // 最後に画面中央で当たったコライダー。変わったときだけ持ち主を調べ直す
        private PhononkinesisTarget _aimedTarget;

        // 掴んでいる物
        private PhononkinesisTarget _heldTarget;
        private Collider _heldCollider;
        private IHoldAimReceiver _heldAimReceiver; // 物理では運ばず、狙っている点だけを渡す物（レバーなど）。無ければ null
        private BeamPoint _heldBeamPoint;
        private bool _isFreelyCarried; // 軸で回る物やビームの点は動ける範囲が決まっているので false
        private float _heldRadius;
        private Quaternion _heldRotation;
        private Vector2 _heldOffset; // 掴んだ瞬間の、視線から見た横と縦のズレ
        private float _currentDistance;
        private float _activeMinDistance;
        private float _activeMaxDistance;
        private float _stretchElapsedTime;
        private float _stuckElapsedTime;

        private InputSystem_Actions _actions => GameManager.Actions;

        /// <summary>物を掴んでいるか。</summary>
        public bool IsHolding { get; private set; }
        /// <summary>掴んでいる物（無ければ null）。</summary>
        public PhononkinesisTarget HeldTarget => _heldTarget;
        /// <summary>今ボタンを押せば掴める物（無ければ null）。掴んでいる間は null。</summary>
        public PhononkinesisTarget Candidate { get; private set; }
        /// <summary>掴んでいる物の位置。掴んでいないときは自分の位置。</summary>
        public Vector3 AimPoint => _heldTarget != null && _heldTarget.Rb != null ? _heldTarget.Rb.position : transform.position;
        /// <summary>狙いの基準の姿勢。演出カメラの間も変わらない。</summary>
        public Transform CameraTransform { get => _cameraTransform; set => _cameraTransform = value; }
        /// <summary>画角と縦横比を調べるための描画カメラ（姿勢は CameraTransform を使う）。</summary>
        public Camera ViewCamera { get; set; }

        private Vector3 _feetPosition => _playerFeet != null ? _playerFeet.position : transform.position;
        private Vector3 _centerPosition => _playerCenter != null ? _playerCenter.position : transform.position;

#if UNITY_EDITOR
        // 付け替えるだけで済むよう、コンポーネントを追加したときに旧版の同じ名前の設定を写す（実行中は呼ばれない）
        private void Reset()
        {
            if (TryGetComponent(out Phononkinesis oldKinesis))
            {
                UnityEditor.EditorUtility.CopySerializedManagedFieldsOnly(oldKinesis, this);
            }
        }
#endif

        private void Awake()
        {
            _playerCollider = GetComponent<Collider>();
        }

        private void Start()
        {
            // 旧版も付いていると同じ線を Awake で設定するので、その後に上書きする
            SetUpLineRenderer();

            // 素材が Play On Awake のままでも、掴んでいないときに出ないよう一度止める
            if (!IsHolding) StopEffects();

            Camera mainCamera = Camera.main;
            if (mainCamera == null) return;
            if (_cameraTransform == null) _cameraTransform = mainCamera.transform;
            if (ViewCamera == null) ViewCamera = mainCamera;
        }

        private void OnDisable()
        {
            Cancel();
            StopEffects();
        }

        private void OnDestroy()
        {
            Destroy(_lineMaterial);
        }

        private void Update()
        {
            if (!IsHolding) return;

            if (!CanKeepHolding())
            {
                Release();
                return;
            }

            UpdateDistance();
            UpdateStretchTimer();
            if (_isAutoReleaseEnabled && _stretchElapsedTime >= _autoReleaseGraceDuration)
            {
                Release();
                return;
            }

            if (_actions.Player.Cancel.triggered && _heldBeamPoint != null && _heldBeamPoint.Emitter != null)
            {
                ReleaseAndResetBeam();
                return;
            }

            UpdateLine();
        }

        private void FixedUpdate()
        {
            if (!IsHolding || !CanKeepHolding()) return;

            Vector3 targetPosition = CalculateTargetPosition(out _);
            if (_heldAimReceiver != null) _heldAimReceiver.ReceiveHoldAim(targetPosition);
            else FollowTargetPosition(targetPosition);
        }

        private void LateUpdate()
        {
            // 掴んだ物は物理で動くので、動き終わったあとに中心へ合わせる
            if (IsHolding && _heldObjectEffect != null && _heldCollider != null)
            {
                _heldObjectEffect.transform.position = _heldCollider.bounds.center;
            }
        }

        // ---- 入力 ----

        /// <summary>持つボタンの入力と候補を更新する。PlayerController が毎フレーム呼ぶ。</summary>
        /// <param name="holdAction">持つボタン</param>
        /// <param name="canStart">今、持ち始めてよいか（同時に使えない能力の使用中は false）</param>
        public void UpdateControl(InputAction holdAction, bool canStart)
        {
            if (!isActiveAndEnabled) return;

            bool isPressed = holdAction.IsPressed();
            if (IsHolding)
            {
                // 1 フレームの間に離して押し直した場合も、離した扱いにする
                if (isPressed && !holdAction.WasReleasedThisFrame()) return;
                Release();
            }

            Candidate = canStart && holdAction.enabled ? FindCandidate() : null;

            // 押した瞬間だけ掴む。空振りや強制解除の後は、押し直すまで拾わない
            if (Candidate != null && isPressed && holdAction.triggered) Grab(Candidate);
        }

        /// <summary>掴んでいる物を離し、候補も消す。</summary>
        public void Cancel()
        {
            Candidate = null;
            Release();
        }

        // ---- 物を選ぶ ----

        private PhononkinesisTarget FindCandidate()
        {
            if (_cameraTransform == null || ViewCamera == null) return null;

            PruneParts();

            AimView view = new AimView(_cameraTransform, ViewCamera, GetOrigin());

            // 中央で直接狙っている物は、画面上の距離が 0 なので最優先にする
            PhononkinesisTarget directTarget = FindDirectTarget(view);
            if (directTarget != null && !GetParts(directTarget).IsHiddenByEcho) return directTarget;

            CollectAimCandidates(view);
            return TakeNearestVisibleTarget(view);
        }

        // カメラの真正面で最初に当たった物だけを調べる。基準点から届かない物は選ばない
        private PhononkinesisTarget FindDirectTarget(in AimView view)
        {
            float viewDistance = _maxRaycastDistance + Vector3.Distance(view.Position, view.Origin);
            int hitCount = Physics.RaycastNonAlloc(view.Position, view.Forward, _hitBuffer, viewDistance, _grabbableLayer);
            if (!TryGetNearestHit(hitCount, null, false, out RaycastHit hit)) return null;

            if (hit.collider != _aimedCollider)
            {
                _aimedCollider = hit.collider;
                _aimedTarget = hit.collider.GetComponentInParent<PhononkinesisTarget>();
            }

            bool isGrabbable = _aimedTarget != null && _aimedTarget.isActiveAndEnabled && _aimedTarget.CanBeGrabbed;
            if (!isGrabbable || !IsInRange(view, hit.point)) return null;
            return IsBlocked(_aimedTarget, view.Origin, hit.point) ? null : _aimedTarget;
        }

        private void CollectAimCandidates(in AimView view)
        {
            _aimCandidates.Clear();
            if (_selectionRadius <= 0f) return;

            IReadOnlyList<PhononkinesisTarget> targets = PhononkinesisTarget.ActiveTargets;
            for (int i = 0; i < targets.Count; i++)
            {
                PhononkinesisTarget target = targets[i];
                if (target == null || !target.CanBeGrabbed || target.transform.IsChildOf(transform)) continue;

                TargetParts parts = GetParts(target);
                // 透明な物を選べると、隠れている場所が分かってしまう
                if (parts.IsHiddenByEcho) continue;

                foreach (Collider targetCollider in parts.Colliders)
                {
                    if (TryCreateAimCandidate(view, target, targetCollider, out AimCandidate candidate)) _aimCandidates.Add(candidate);
                }
            }
        }

        private bool TryCreateAimCandidate(in AimView view, PhononkinesisTarget target, Collider targetCollider, out AimCandidate candidate)
        {
            candidate = default;
            if (targetCollider == null || !targetCollider.enabled || !targetCollider.gameObject.activeInHierarchy) return false;
            if ((_grabbableLayer & (1 << targetCollider.gameObject.layer)) == 0) return false;
            // 射程外の物は、重い計算の前に外す
            Bounds bounds = targetCollider.bounds;
            if (bounds.SqrDistance(view.Origin) > _maxRaycastDistance * _maxRaycastDistance) return false;

            Vector3 point = FindPointNearestToAim(view, targetCollider, bounds);
            if (!IsInRange(view, point)) return false;
            if (!TryGetScreenDistance(view, point, out float screenDistance, out float depth)) return false;
            if (screenDistance > _selectionRadius) return false;

            candidate = new AimCandidate(target, targetCollider, point, screenDistance, depth);
            return true;
        }

        // 遮蔽のレイは負担が大きいので、近い順に調べて最初に見えた物で打ち切る
        private PhononkinesisTarget TakeNearestVisibleTarget(in AimView view)
        {
            while (_aimCandidates.Count > 0)
            {
                int nearestIndex = 0;
                for (int i = 1; i < _aimCandidates.Count; i++)
                {
                    if (_aimCandidates[i].IsNearerThan(_aimCandidates[nearestIndex])) nearestIndex = i;
                }

                AimCandidate nearest = _aimCandidates[nearestIndex];
                if (IsVisible(view, nearest)) return nearest.Target;
                _aimCandidates.RemoveAt(nearestIndex);
            }
            return null;
        }

        private bool IsVisible(in AimView view, AimCandidate candidate)
        {
            if (HasClearPath(view, candidate.Target, candidate.Point)) return true;

            // 端だけが隠れている物も選べるよう、中心でも確かめる
            Vector3 center = candidate.Collider.bounds.center;
            return IsInRange(view, center) && TryGetScreenDistance(view, center, out _, out _) && HasClearPath(view, candidate.Target, center);
        }

        // 画面から見えていて、かつビームの始点からも届く物だけを通す
        private bool HasClearPath(in AimView view, PhononkinesisTarget target, Vector3 point)
        {
            if (IsBlocked(target, view.Position, point)) return false;

            // 一人称では始点が同じなので、同じレイを 2 度飛ばさない。わずかな差も区別するため == は使わない
            return view.Origin.Equals(view.Position) || !IsBlocked(target, view.Origin, point);
        }

        private bool IsBlocked(PhononkinesisTarget target, Vector3 from, Vector3 to)
        {
            Vector3 path = to - from;
            float pathLength = path.magnitude;
            // 対象が接している床や壁を遮蔽物と数えないよう、少し手前で止める
            float castDistance = pathLength - OcclusionEndMargin;
            if (castDistance <= 0f) return false;

            // 見えない判定用の領域（トリガー）は遮蔽物にしない
            int hitCount = Physics.RaycastNonAlloc(from, path / pathLength, _hitBuffer, castDistance,
                _grabbableLayer, QueryTriggerInteraction.Ignore);
            Transform targetTransform = target.transform;
            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTransform = _hitBuffer[i].collider.transform;
                if (!hitTransform.IsChildOf(transform) && !hitTransform.IsChildOf(targetTransform)) return true;
            }
            return false;
        }

        // 大きな物でも端が中央に近ければ選べるよう、物の中心ではなく視線に最も近い点を使う
        private Vector3 FindPointNearestToAim(in AimView view, Collider targetCollider, Bounds bounds)
        {
            bool canUseClosestPoint = CanUseClosestPoint(targetCollider);
            Vector3 point = bounds.center;
            // 「視線上の最も近い点」と「物の上の最も近い点」を交互に求めて近づける
            for (int i = 0; i < ClosestPointIterationCount; i++)
            {
                float depth = Mathf.Max(0f, Vector3.Dot(point - view.Position, view.Forward));
                Vector3 aimPoint = view.Position + view.Forward * depth;
                point = canUseClosestPoint ? targetCollider.ClosestPoint(aimPoint) : bounds.ClosestPoint(aimPoint);
            }
            return point;
        }

        private static Vector3 GetClosestPoint(Collider targetCollider, Vector3 position)
        {
            return CanUseClosestPoint(targetCollider) ? targetCollider.ClosestPoint(position) : targetCollider.bounds.ClosestPoint(position);
        }

        // Collider.ClosestPoint は凸でない形に使えないため、その場合は外接する箱で代える
        private static bool CanUseClosestPoint(Collider targetCollider)
        {
            return targetCollider is BoxCollider || targetCollider is SphereCollider
                || targetCollider is CapsuleCollider || (targetCollider is MeshCollider mesh && mesh.convex);
        }

        // 画面中央からの距離を、画面の高さを 1 とした割合で求める。画面の外なら false。
        // 演出カメラの間も狙いがずれないよう、描画カメラの姿勢ではなく操作の基準の姿勢を使う
        private static bool TryGetScreenDistance(in AimView view, Vector3 point, out float distance, out float depth)
        {
            Vector3 toPoint = point - view.Position;
            distance = 0f;
            depth = Vector3.Dot(toPoint, view.Forward);
            if (depth < MinViewDepth) return false;

            float screenHeight = 2f * depth * view.HalfFovTangent;
            float x = Vector3.Dot(toPoint, view.Right) / screenHeight;
            float y = Vector3.Dot(toPoint, view.Up) / screenHeight;
            distance = new Vector2(x, y).magnitude;
            return Mathf.Abs(x) <= HalfScreen * view.Aspect && Mathf.Abs(y) <= HalfScreen;
        }

        private bool IsInRange(in AimView view, Vector3 point)
        {
            return (point - view.Origin).sqrMagnitude <= _maxRaycastDistance * _maxRaycastDistance;
        }

        private TargetParts GetParts(PhononkinesisTarget target)
        {
            if (!_partsByTarget.TryGetValue(target, out TargetParts parts))
            {
                parts = new TargetParts(target);
                _partsByTarget.Add(target, parts);
            }
            return parts;
        }

        // 消えた対象の分を捨てる。覚えた数が有効な数より多いときだけ調べる
        private void PruneParts()
        {
            if (_partsByTarget.Count <= PhononkinesisTarget.ActiveTargets.Count) return;

            _staleTargets.Clear();
            foreach (PhononkinesisTarget target in _partsByTarget.Keys)
            {
                if (target == null || !target.isActiveAndEnabled) _staleTargets.Add(target);
            }
            foreach (PhononkinesisTarget target in _staleTargets)
            {
                _partsByTarget.Remove(target);
            }
        }

        // ---- 掴む・離す ----

        private void Grab(PhononkinesisTarget target)
        {
            Candidate = null;
            IsHolding = true;
            _heldTarget = target;
            _heldCollider = target.GetComponentInChildren<Collider>();
            _heldAimReceiver = target.GetComponentInParent<IHoldAimReceiver>();
            _heldBeamPoint = target.GetComponent<BeamPoint>();
            _isFreelyCarried = !target.CanRotateWhileHeld && _heldBeamPoint == null;
            _heldRadius = CalculateHeldRadius(target);
            _stretchElapsedTime = 0f;
            _stuckElapsedTime = 0f;
            target.OnGrabbed();
            _heldRotation = target.Rb.rotation;

            // 掴んだ瞬間に物が動かないよう、今の位置を視線の横・縦・奥行きに分けて覚える
            Vector3 toTarget = target.Rb.position - GetOrigin();
            _heldOffset = new Vector2(Vector3.Dot(toTarget, _cameraTransform.right), Vector3.Dot(toTarget, _cameraTransform.up));
            _currentDistance = Vector3.Dot(toTarget, _cameraTransform.forward);

            // 調整範囲の外で掴んだときは、その位置まで一時的に範囲を広げる
            _activeMaxDistance = Mathf.Max(_maxDistance, _currentDistance);
            _activeMinDistance = Mathf.Min(_minDistance, Mathf.Max(MinGrabDistance, _currentDistance));

            if (_playerEffect != null) _playerEffect.Play();
            if (_heldObjectEffect != null) _heldObjectEffect.Play();
        }

        // 対象が消えたり、外部（ビーム停止・リセット等）で固定に戻されたりしたら持ち続けられない
        private bool CanKeepHolding()
        {
            return _cameraTransform != null && _heldTarget != null && _heldTarget.isActiveAndEnabled
                && _heldTarget.Rb != null && !_heldTarget.Rb.isKinematic;
        }

        private void Release()
        {
            if (!IsHolding) return;

            // 物理設定や摩擦は対象の側で元に戻す
            if (_heldTarget != null && _heldTarget.Rb != null) _heldTarget.OnReleased();

            IsHolding = false;
            _heldTarget = null;
            _heldCollider = null;
            _heldAimReceiver = null;
            _heldBeamPoint = null;
            if (_lineRenderer != null) _lineRenderer.enabled = false;
            StopEffects();
        }

        private void ReleaseAndResetBeam()
        {
            WaveEmitter emitter = _heldBeamPoint.Emitter;
            Release();
            emitter.ResetBend();
        }

        private static float CalculateHeldRadius(PhononkinesisTarget target)
        {
            bool hasBounds = false;
            Bounds bounds = default;
            foreach (Collider targetCollider in target.GetComponentsInChildren<Collider>(true))
            {
                if (targetCollider.isTrigger || !targetCollider.enabled) continue;

                if (hasBounds) bounds.Encapsulate(targetCollider.bounds);
                else bounds = targetCollider.bounds;
                hasBounds = true;
            }
            if (!hasBounds) return DefaultHeldRadius;

            float minExtent = Mathf.Min(bounds.extents.x, Mathf.Min(bounds.extents.y, bounds.extents.z));
            return Mathf.Clamp(minExtent, MinHeldRadius, MaxHeldRadius);
        }

        // ---- 距離の調整 ----

        private void UpdateDistance()
        {
            float input = _actions.Player.AdjustDistance.ReadValue<float>();
            if (Mathf.Abs(input) > DistanceInputDeadzone && CanAdjustDistance(input))
            {
                InputControl control = _actions.Player.AdjustDistance.activeControl;
                bool isMouse = control != null && control.device is Mouse;
                _currentDistance += isMouse ? Mathf.Sign(input) * _wheelStep : input * _controllerSpeed * Time.deltaTime;
            }

            _currentDistance = Mathf.Clamp(_currentDistance, _activeMinDistance, _activeMaxDistance);
            // 遠くで掴んで広げた上限は、近づけた分だけ本来の値へ戻す
            _activeMaxDistance = Mathf.Max(_maxDistance, _currentDistance);
        }

        // 引っかかりを悪化させる向きの入力は拒否し、戻す向きなら実際の距離に合わせてから許可する
        private bool CanAdjustDistance(float input)
        {
            bool isExtending = input > 0f;
            float actualDistance = Vector3.Dot(_heldTarget.Rb.position - GetOrigin(), _cameraTransform.forward);

            // 狙っている点を渡すだけの物は体にぶつかってこないので、近くても距離を変えられるようにする
            if (_heldAimReceiver == null)
            {
                bool isNearPlayer = IsNearPlayer();
                if (!isExtending && (isNearPlayer || IsPlayerAbove())) return false;
                if (isExtending && isNearPlayer) _currentDistance = Mathf.Max(_currentDistance, actualDistance);
            }

            if (!_isFreelyCarried) return true;

            CalculateTargetPosition(out bool isWallClamped);
            bool hasContact = _heldTarget.TryGetObstacleContactNormal(out _);
            // 正なら目標より手前、負なら目標より奥で止まっている
            float shortage = _currentDistance - actualDistance;
            bool isStoppedBefore = shortage >= ObstacleDistanceSyncTolerance;
            bool isStoppedBeyond = hasContact && -shortage >= ObstacleDistanceSyncTolerance;

            bool isWorsening = isExtending ? isWallClamped || (hasContact && isStoppedBefore) : isStoppedBeyond;
            if (isWorsening) return false;

            bool shouldSync = isExtending ? isStoppedBeyond : (isWallClamped || hasContact) && isStoppedBefore;
            if (shouldSync) _currentDistance = Mathf.Clamp(actualDistance, _activeMinDistance, _activeMaxDistance);
            return true;
        }

        // ---- 運ぶ ----

        // 基準点（一人称ならカメラ、三人称なら頭）
        private Vector3 GetOrigin()
        {
            bool isFirstPerson = GameSettings.Instance != null && GameSettings.Instance.IsFirstPersonMode;
            return isFirstPerson || _targetHeadTransform == null ? _cameraTransform.position : _targetHeadTransform.position;
        }

        private Vector3 CalculateTargetPosition(out bool isWallClamped)
        {
            Vector3 origin = GetOrigin();
            Vector3 position = origin
                + _cameraTransform.right * _heldOffset.x
                + _cameraTransform.up * _heldOffset.y
                + _cameraTransform.forward * _currentDistance;

            isWallClamped = false;
            if (_isObstacleClampEnabled && _isFreelyCarried)
            {
                position = ClampByObstacles(origin, position, out isWallClamped);
            }

            // 上に乗ったプレイヤーを持ち上げないよう、今より高くしない
            if (_heldAimReceiver == null && IsPlayerAbove())
            {
                position.y = Mathf.Min(position.y, _heldTarget.Rb.position.y);
            }
            return position;
        }

        // 壁や床の奥を目標にすると押し付けや引っかかりが起きるので、障害物の手前で止める
        private Vector3 ClampByObstacles(Vector3 origin, Vector3 position, out bool isWallClamped)
        {
            isWallClamped = false;
            Vector3 path = position - origin;
            float distance = path.magnitude;
            if (distance <= MinObstacleCastDistance) return position;

            int hitCount = Physics.RaycastNonAlloc(origin, path / distance, _hitBuffer, distance,
                _obstacleMask, QueryTriggerInteraction.Ignore);
            if (!TryGetNearestHit(hitCount, _heldTarget.transform, true, out RaycastHit hit)) return position;

            // 床や台の上面で止まったときは、壁とはみなさない
            isWallClamped = hit.normal.y <= WallNormalMaxY;
            return hit.point + hit.normal * (_heldRadius + _obstacleMargin);
        }

        private void FollowTargetPosition(Vector3 targetPosition)
        {
            Rigidbody rb = _heldTarget.Rb;
            Vector3 toTarget = targetPosition - rb.position;
            float followSpeed = _baseFollowSpeed / (1f + Mathf.Max(1f, rb.mass) * _massWeightFactor);

            Vector3 velocity = toTarget * followSpeed + CalculateStuckAssist(toTarget, toTarget * followSpeed);
            velocity = Vector3.ClampMagnitude(velocity, _maxVelocity);

            // 上にいるプレイヤーを持ち上げない
            if (velocity.y > 0f && IsPlayerAbove()) velocity.y = 0f;

            // プレイヤーに触れそうな間は、プレイヤーへ向かう分だけを消す
            if (IsNearPlayer())
            {
                Vector3 toPlayer = (_centerPosition - rb.position).normalized;
                velocity -= toPlayer * Mathf.Max(0f, Vector3.Dot(velocity, toPlayer));
            }

            rb.linearVelocity = velocity;
            // 回って動く物（レバーなど）は、向きを戻すと動けなくなるので戻さない
            if (!_heldTarget.CanRotateWhileHeld)
            {
                rb.MoveRotation(_heldRotation);
                rb.angularVelocity = Vector3.zero;
            }
        }

        // 段差や柱の角に引っかかっている間、障害物から離して少し浮かせる速度を返す
        private Vector3 CalculateStuckAssist(Vector3 toTarget, Vector3 velocity)
        {
            if (!IsStuck(toTarget, out Vector3 normal))
            {
                _stuckElapsedTime = 0f;
                return Vector3.zero;
            }

            _stuckElapsedTime += Time.fixedDeltaTime;
            // 一瞬触れただけで動きが変わらないよう、少し待ってから徐々に効かせる
            float weight = Mathf.Clamp01((_stuckElapsedTime - _stuckDetectDelay) / StuckAssistRampDuration);

            float pushingSpeed = Mathf.Max(0f, -Vector3.Dot(velocity, normal));
            Vector3 assist = normal * (pushingSpeed * _stuckSlideDamping + _stuckPushOutSpeed);
            // 天井に当たっているときは、押し付けないよう浮かせない
            if (normal.y >= CeilingNormalMaxY) assist += Vector3.up * _stuckLiftSpeed;
            return assist * weight;
        }

        private bool IsStuck(Vector3 toTarget, out Vector3 obstacleNormal)
        {
            obstacleNormal = Vector3.zero;
            if (!_isStuckAssistEnabled || !_isFreelyCarried || IsPlayerAbove()) return false;
            if (toTarget.magnitude < _stuckMinDeviationDistance) return false;
            if (!_heldTarget.TryGetObstacleContactNormal(out obstacleNormal)) return false;
            // 床や台に置こうとしているだけのときは、跳ね返らないよう補正しない
            if (obstacleNormal.y > FloorOnlyNormalMinY) return false;

            return Vector3.Dot(_heldTarget.Rb.linearVelocity, toTarget.normalized) < _stuckProgressSpeedThreshold;
        }

        private void UpdateStretchTimer()
        {
            bool isStretched = _isAutoReleaseEnabled && IsTooFar();
            _stretchElapsedTime = isStretched ? _stretchElapsedTime + Time.deltaTime : 0f;
        }

        private bool IsTooFar()
        {
            Vector3 heldPosition = _heldTarget.Rb.position;
            if (Vector3.Distance(GetOrigin(), heldPosition) >= _activeMaxDistance + _autoReleaseExtraRange) return true;

            // 動ける範囲が決まっている物は、目標とずれるのが普通なので調べない
            return _isFreelyCarried
                && Vector3.Distance(CalculateTargetPosition(out _), heldPosition) >= _autoReleaseDeviationDistance;
        }

        // プレイヤーが物に乗っているか、真上の空間にいるか
        private bool IsPlayerAbove()
        {
            if (_heldTarget.IsPlayerRiding) return true;

            Vector3 feet = _feetPosition;
            if (_heldCollider == null || feet.y < _heldTarget.Rb.position.y) return false;

            Bounds bounds = _heldCollider.bounds;
            return feet.x >= bounds.min.x - _marginPlayerWidth && feet.x <= bounds.max.x + _marginPlayerWidth
                && feet.z >= bounds.min.z - _marginPlayerWidth && feet.z <= bounds.max.z + _marginPlayerWidth
                && feet.y <= bounds.max.y + _marginPlayerHeight;
        }

        private bool IsNearPlayer()
        {
            if (_heldTarget.IsTouchingPlayer) return true;
            if (_playerCollider == null || _heldCollider == null) return false;

            Vector3 heldPoint = GetClosestPoint(_heldCollider, _centerPosition);
            Vector3 playerPoint = _playerCollider.ClosestPoint(heldPoint);
            return Vector3.Distance(heldPoint, playerPoint) < _minDistance;
        }

        // _hitBuffer の中から、自分と ignoredTarget を除いて最も近いものを選ぶ
        private bool TryGetNearestHit(int hitCount, Transform ignoredTarget, bool isIgnoringBeamPoints, out RaycastHit nearestHit)
        {
            nearestHit = default;
            bool hasHit = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _hitBuffer[i];
                if (hasHit && hit.distance >= nearestHit.distance) continue;

                Transform hitTransform = hit.collider.transform;
                if (hitTransform.IsChildOf(transform)) continue;
                if (ignoredTarget != null && hitTransform.IsChildOf(ignoredTarget)) continue;
                if (isIgnoringBeamPoints && hitTransform.name.StartsWith(BeamPointNamePrefix, StringComparison.Ordinal)) continue;

                nearestHit = hit;
                hasHit = true;
            }
            return hasHit;
        }

        // ---- 見た目 ----

        private void SetUpLineRenderer()
        {
            _lineRenderer = GetComponent<LineRenderer>();
            _lineRenderer.positionCount = 2;
            _lineRenderer.startWidth = _beamWidth;
            _lineRenderer.endWidth = _beamWidth;
            _lineRenderer.useWorldSpace = true;
            _lineRenderer.enabled = false;

            // 頂点の色をそのまま表示できるシェーダーを使う
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) return;
            _lineMaterial = new Material(shader);
            _lineRenderer.sharedMaterial = _lineMaterial;
        }

        private void UpdateLine()
        {
            _lineRenderer.enabled = true;
            _lineRenderer.SetPosition(0, GetOrigin());
            _lineRenderer.SetPosition(1, _heldTarget.Rb.position);

            // 自動解除が近づくほど警告色にする
            Color color = Color.Lerp(_lockColor, _stretchWarningColor, _stretchElapsedTime / _autoReleaseGraceDuration);
            _lineRenderer.startColor = color;
            _lineRenderer.endColor = color;
            if (_lineMaterial != null) _lineMaterial.color = color;
        }

        private void StopEffects()
        {
            if (_playerEffect != null) _playerEffect.Release();
            if (_heldObjectEffect != null) _heldObjectEffect.Release();
        }

        // ---- 選ぶときに使う小さなデータ ----

        // カメラの値は 1 回の探索の間は変わらないので、候補ごとに取り直さず使い回す
        private readonly struct AimView
        {
            public Vector3 Position { get; }
            public Vector3 Forward { get; }
            public Vector3 Right { get; }
            public Vector3 Up { get; }
            /// <summary>射程とビームの始点になる基準点。</summary>
            public Vector3 Origin { get; }
            public float HalfFovTangent { get; }
            public float Aspect { get; }

            public AimView(Transform cameraTransform, Camera viewCamera, Vector3 origin)
            {
                Position = cameraTransform.position;
                Forward = cameraTransform.forward;
                Right = cameraTransform.right;
                Up = cameraTransform.up;
                Origin = origin;
                HalfFovTangent = Mathf.Tan(viewCamera.fieldOfView * HalfScreen * Mathf.Deg2Rad);
                Aspect = viewCamera.aspect;
            }
        }

        private readonly struct TargetParts
        {
            private readonly EchoTarget _echoTarget;

            public Collider[] Colliders { get; }
            /// <summary>エコーで実体化するまで隠れている物か。</summary>
            public bool IsHiddenByEcho => _echoTarget != null && _echoTarget.isActiveAndEnabled
                && _echoTarget.State != EchoMaterializationState.Materialized;

            public TargetParts(PhononkinesisTarget target)
            {
                Colliders = target.GetComponentsInChildren<Collider>(true);
                _echoTarget = target.GetComponentInParent<EchoTarget>(true);
            }
        }

        private readonly struct AimCandidate
        {
            private readonly float _screenDistance;
            private readonly float _depth;

            public PhononkinesisTarget Target { get; }
            public Collider Collider { get; }
            public Vector3 Point { get; }

            public AimCandidate(PhononkinesisTarget target, Collider collider, Vector3 point, float screenDistance, float depth)
            {
                Target = target;
                Collider = collider;
                Point = point;
                _screenDistance = screenDistance;
                _depth = depth;
            }

            // 画面上で重なっているときは、手前の物を優先する
            public bool IsNearerThan(AimCandidate other)
            {
                return Mathf.Approximately(_screenDistance, other._screenDistance)
                    ? _depth < other._depth
                    : _screenDistance < other._screenDistance;
            }
        }
    }
}
