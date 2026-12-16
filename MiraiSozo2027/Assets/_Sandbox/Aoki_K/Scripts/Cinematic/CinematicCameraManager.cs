using System;
using System.Collections;
using System.Collections.Generic;
using Aura.Cameras;
using Aura.Core;
using Aura.Inspector;
using Aura.Stage;
using Aura.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;

namespace Aura.Cinematic
{
    /// <summary>
    /// ステージ内の演出用シネマカメラ（Cinemachine 6.x）を統括管理するマネージャー。
    /// ・通常プレイ中は CameraBehavior を動かし、CinemachineBrain は無効のまま待機する
    /// ・演出再生中のみ GameplayAnchorCamera 経由で CinemachineBrain へ滑らかに制御を移譲し、終了後は速やかに復帰する
    /// ・再生キュー管理、プレイヤー操作ロック、ポーズ禁止、デフォルトでのHUD一時非表示、Timeline連携を担当する
    /// </summary>
    public class CinematicCameraManager : MonoBehaviour
    {
        private const int AnchorCameraPriority = 50;
        private const int ActiveShotPriority = 1000;
        private const int InactiveShotPriority = 0;
        private const int AnchorLiveMaxWaitFrames = 3;
        private const float SkipGraceDuration = 0.25f;
        private const float DefaultReturnBlendDuration = 0.4f;

        private readonly struct SavedCameraState
        {
            public PrioritySettings Priority { get; }
            public bool IsActiveSelf { get; }

            public SavedCameraState(PrioritySettings priority, bool isActiveSelf)
            {
                Priority = priority;
                IsActiveSelf = isActiveSelf;
            }
        }

        private sealed class PlaybackRequest
        {
            public CinematicSequence Sequence { get; set; }
            public PlayableDirector TimelineDirector { get; set; }
            public bool IsPlayerInputLocked { get; set; }
            public bool IsPauseBlocked { get; set; }
            public bool IsStageClearBlocked { get; set; }
            public bool IsPlayerHudHidden { get; set; }
            public bool CanSkip { get; set; }
            public bool IsKeepingCameraAfterEnd { get; set; }
            public CinemachineBlendDefinition ReturnBlend { get; set; }
            public Action OnCompleted { get; set; }
        }

        public static CinematicCameraManager Current { get; private set; }
        public static bool IsAnyCinematicPlaying => Current != null && Current.IsPlaying;
        public static bool IsHudHiddenByCinematic => Current != null && Current._isHudHidden;

        /// <summary>演出カメラ再生開始時に発火（引数：HUDを非表示にすべきか）</summary>
        public static event Action<bool> OnCinematicStarted;

        /// <summary>演出カメラ再生終了・通常カメラ復帰完了時に発火</summary>
        public static event Action OnCinematicEnded;

        [Header("Target Camera (未指定時は Camera.main から自動取得)")]
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private CameraBehavior _cameraBehavior;
        [SerializeField] private CinemachineBrain _cinemachineBrain;

        private CinemachineCamera _gameplayAnchorCamera;
        private readonly Queue<PlaybackRequest> _requestQueue = new Queue<PlaybackRequest>();
        private readonly List<(Canvas canvas, bool isEnabledBeforeHide)> _autoHiddenHudCanvases =
            new List<(Canvas, bool)>();
        private readonly Dictionary<CinemachineCamera, SavedCameraState> _savedCameraStates =
            new Dictionary<CinemachineCamera, SavedCameraState>();

        private Coroutine _playbackCoroutine;
        private PlaybackRequest _activeRequest;
        private PlayableDirector _activeTimeline;
        private CinemachineCamera _activeShotCamera;
        private CinemachineBlendDefinition _originalBrainBlend;

        private bool _isPlaying;
        private bool _isCameraHeldAfterEnd;
        private bool _isSkipRequested;
        private bool _isAnchorActivated;
        private bool _isListeningAnchorActivation;
        private bool _isPlayerInputLocked;
        private bool _isPlayerActionsEnabledBeforeLock;
        private bool _isPauseBlocked;
        private StageManager _blockedStageManager;
        private bool _isHudHidden;
        private float _activeSequenceStartTime;

        public bool IsPlaying => _isPlaying;
        public bool IsCameraHeldAfterEnd => _isCameraHeldAfterEnd;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = null;
            OnCinematicStarted = null;
            OnCinematicEnded = null;
        }

        /// <summary>
        /// シーン内の CinematicCameraManager を取得する（未配置の場合は自動生成）
        /// </summary>
        public static CinematicCameraManager GetOrCreate()
        {
            if (Current != null) return Current;

            CinematicCameraManager existing = FindFirstObjectByType<CinematicCameraManager>();
            if (existing != null)
            {
                Current = existing;
                return existing;
            }

            GameObject go = new GameObject(nameof(CinematicCameraManager));
            return go.AddComponent<CinematicCameraManager>();
        }

        private void Awake()
        {
            if (Current != null && Current != this)
            {
                Debug.LogWarning($"{nameof(CinematicCameraManager)}: 同一シーン内に複数のインスタンスが存在するため重複側を破棄します。", this);
                Destroy(gameObject);
                return;
            }

            Current = this;
            InitializeCameraComponents();
        }

        private void Update()
        {
            if (!_isPlaying || _activeRequest == null || !_activeRequest.CanSkip || _isSkipRequested)
            {
                return;
            }

            if (Time.unscaledTime - _activeSequenceStartTime < SkipGraceDuration)
            {
                return;
            }

            if (IsSkipInputTriggered())
            {
                SkipCurrent();
            }
        }

        private void OnDisable()
        {
            ForceCleanupImmediate(isDestroyingOrDisabling: true);
        }

        private void OnDestroy()
        {
            ForceCleanupImmediate(isDestroyingOrDisabling: true);
            if (Current == this)
            {
                Current = null;
            }
        }

        /// <summary>
        /// CinemachineShot のシーケンスを再生する（実際に再生またはキュー登録された場合 true）
        /// </summary>
        public bool Play(CinematicSequence sequence, Action onCompleted = null)
        {
            if (sequence == null || sequence.Shots == null || sequence.Shots.Count == 0)
            {
                Debug.LogWarning($"{nameof(CinematicCameraManager)}: 再生するショットが設定されていません。", this);
                onCompleted?.Invoke();
                return false;
            }

            PlaybackRequest request = new PlaybackRequest
            {
                Sequence = sequence,
                IsPlayerInputLocked = sequence.IsPlayerInputLocked,
                IsPauseBlocked = sequence.IsPauseBlocked,
                IsStageClearBlocked = sequence.IsStageClearBlocked,
                IsPlayerHudHidden = sequence.IsPlayerHudHidden,
                CanSkip = sequence.CanSkip,
                IsKeepingCameraAfterEnd = sequence.IsKeepingCameraAfterEnd,
                ReturnBlend = sequence.CreateReturnBlendDefinition(),
                OnCompleted = onCompleted
            };

            return EnqueueRequest(request, sequence.QueueMode);
        }

        /// <summary>
        /// Unity Timeline (PlayableDirector) のカットシーンを演出カメラ管理下で再生する（実際に再生またはキュー登録された場合 true）
        /// </summary>
        public bool PlayTimeline(
            PlayableDirector director,
            bool isPlayerInputLocked = true,
            bool isPauseBlocked = true,
            bool isStageClearBlocked = true,
            bool isPlayerHudHidden = true,
            bool canSkip = false,
            CinematicQueueMode queueMode = CinematicQueueMode.Enqueue,
            CinemachineBlendDefinition.Styles returnBlendStyle = CinemachineBlendDefinition.Styles.EaseInOut,
            float returnBlendDuration = DefaultReturnBlendDuration,
            Action onCompleted = null,
            bool isKeepingCameraAfterEnd = false)
        {
            if (director == null)
            {
                Debug.LogWarning($"{nameof(CinematicCameraManager)}: PlayableDirector が未設定です。", this);
                onCompleted?.Invoke();
                return false;
            }

            CinemachineBlendDefinition returnBlend =
                (returnBlendStyle == CinemachineBlendDefinition.Styles.Cut || returnBlendDuration <= 0f)
                    ? new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f)
                    : new CinemachineBlendDefinition(returnBlendStyle, returnBlendDuration);

            PlaybackRequest request = new PlaybackRequest
            {
                TimelineDirector = director,
                IsPlayerInputLocked = isPlayerInputLocked,
                IsPauseBlocked = isPauseBlocked,
                IsStageClearBlocked = isStageClearBlocked,
                IsPlayerHudHidden = isPlayerHudHidden,
                CanSkip = canSkip,
                IsKeepingCameraAfterEnd = isKeepingCameraAfterEnd,
                ReturnBlend = returnBlend,
                OnCompleted = onCompleted
            };

            return EnqueueRequest(request, queueMode);
        }

        /// <summary>現在再生中の演出をスキップする</summary>
        public void SkipCurrent()
        {
            if (!_isPlaying) return;
            _isSkipRequested = true;
        }

        /// <summary>再生中および待機中のすべての演出を中断して即座に通常カメラへ戻す</summary>
        public void StopAll()
        {
            _requestQueue.Clear();
            ForceCleanupImmediate();
        }

        /// <summary>
        /// IsKeepingCameraAfterEnd で維持している演出カメラ・HUD非表示・入力状態を通常プレイ状態へ戻す
        /// </summary>
        [ShowInEventMenu]
        public void ReleaseHeldCamera()
        {
            if (!_isCameraHeldAfterEnd || _isPlaying) return;

            bool isStageCleared = StageManager.Current != null && StageManager.Current.PlayState == StagePlayState.Cleared;
            EndCinematicControl(
                canExecutePendingClear: false,
                isKeepingCamera: false,
                canRestorePlayerInput: !isStageCleared);
        }

        private bool EnqueueRequest(PlaybackRequest request, CinematicQueueMode queueMode)
        {
            if (_isPlaying)
            {
                switch (queueMode)
                {
                    case CinematicQueueMode.IgnoreIfPlaying:
                        return false;

                    case CinematicQueueMode.Interrupt:
                        _requestQueue.Clear();
                        ForceCleanupImmediate();
                        break;

                    case CinematicQueueMode.Enqueue:
                        _requestQueue.Enqueue(request);
                        return true;
                }
            }

            _requestQueue.Enqueue(request);
            if (_playbackCoroutine == null)
            {
                _playbackCoroutine = StartCoroutine(ProcessQueueRoutine());
            }
            return true;
        }

        private void InitializeCameraComponents()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }

            if (_mainCamera != null)
            {
                if (_cameraBehavior == null)
                {
                    _cameraBehavior = _mainCamera.GetComponent<CameraBehavior>();
                }
                if (_cinemachineBrain == null)
                {
                    _cinemachineBrain = _mainCamera.GetComponent<CinemachineBrain>();
                    if (_cinemachineBrain == null)
                    {
                        _cinemachineBrain = _mainCamera.gameObject.AddComponent<CinemachineBrain>();
                    }
                }

                // 通常プレイ中は CameraBehavior に任せるため CinemachineBrain は無効で待機する
                _originalBrainBlend = _cinemachineBrain.DefaultBlend;
                _cinemachineBrain.enabled = false;
            }

            EnsureAnchorCamera();
        }

        private void EnsureAnchorCamera()
        {
            if (_gameplayAnchorCamera != null) return;

            GameObject anchorObj = new GameObject("CinematicGameplayAnchorCamera");
            anchorObj.transform.SetParent(transform, false);
            _gameplayAnchorCamera = anchorObj.AddComponent<CinemachineCamera>();
            _gameplayAnchorCamera.Priority = new PrioritySettings { Enabled = true, Value = AnchorCameraPriority };
            anchorObj.SetActive(false);
        }

        private IEnumerator ProcessQueueRoutine()
        {
            while (_requestQueue.Count > 0)
            {
                PlaybackRequest request = _requestQueue.Dequeue();
                yield return ExecuteSingleRequest(request);
            }

            _playbackCoroutine = null;
        }

        private IEnumerator ExecuteSingleRequest(PlaybackRequest request)
        {
            // シーン開始直後に Camera.main が後から生成された場合の再取得
            if (_mainCamera == null || _cinemachineBrain == null)
            {
                InitializeCameraComponents();
            }

            if (_mainCamera == null || _cinemachineBrain == null)
            {
                Debug.LogWarning($"{nameof(CinematicCameraManager)}: Main Camera が見つからないため演出をスキップします。", this);
                request.Sequence?.OnSequenceCompleted?.Invoke();
                request.OnCompleted?.Invoke();
                yield break;
            }

            // 前回の演出がカメラ維持状態のまま残っていた場合は、二重管理を防ぐため一度クリーンに解放してから開始する
            if (_isCameraHeldAfterEnd)
            {
                EndCinematicControl(
                    canExecutePendingClear: false,
                    isKeepingCamera: false,
                    canRestorePlayerInput: false);
            }

            _isPlaying = true;
            _isSkipRequested = false;
            _activeRequest = request;
            _activeSequenceStartTime = Time.unscaledTime;

            BeginCinematicControl(request);
            request.Sequence?.OnSequenceStarted?.Invoke();

            // AnchorCamera が実際に Live 状態へ確定するまで待機し、現在のプレイヤー視点から確実にブレンド開始させる
            yield return WaitUntilAnchorCameraLiveRoutine();

            if (request.TimelineDirector != null)
            {
                yield return PlayTimelineRoutine(request.TimelineDirector);
            }
            else if (request.Sequence != null)
            {
                yield return PlayShotsRoutine(request.Sequence);
            }

            if (request.IsKeepingCameraAfterEnd)
            {
                // クリア演出等：プレイヤーカメラへ戻さず最後の演出カメラを維持したままクリア待機等を解放する
                EndCinematicControl(canExecutePendingClear: true, isKeepingCamera: true);
            }
            else
            {
                // プレイヤーの元の視点（AnchorCamera）へ速やかに戻す
                yield return ReturnToGameplayCameraRoutine(request.ReturnBlend);
                EndCinematicControl(canExecutePendingClear: true, isKeepingCamera: false);
            }

            _activeRequest = null;
            _isPlaying = false;
            _isSkipRequested = false;

            request.Sequence?.OnSequenceCompleted?.Invoke();
            request.OnCompleted?.Invoke();
        }

        private IEnumerator PlayShotsRoutine(CinematicSequence sequence)
        {
            IReadOnlyList<CinematicShot> shots = sequence.Shots;
            for (int i = 0; i < shots.Count; i++)
            {
                if (_isSkipRequested) break;

                CinematicShot shot = shots[i];
                if (shot == null || shot.Camera == null) continue;

                CinemachineCamera targetCam = shot.Camera;
                SaveCameraStateOnce(targetCam);

                // 前のショットがあれば優先度を下げて新ショットへ切り替える
                if (_activeShotCamera != null && _activeShotCamera != targetCam)
                {
                    SetCameraPriority(_activeShotCamera, InactiveShotPriority);
                }

                ResetSplineDollyPositionIfNeeded(targetCam);

                if (!targetCam.gameObject.activeSelf)
                {
                    targetCam.gameObject.SetActive(true);
                }

                CinemachineBlendDefinition blendIn = shot.CreateBlendInDefinition();
                _cinemachineBrain.DefaultBlend = blendIn;
                SetCameraPriority(targetCam, ActiveShotPriority);
                targetCam.Prioritize();
                _activeShotCamera = targetCam;

                shot.OnShotStarted?.Invoke();

                // ブレンドイン完了を待機
                if (blendIn.Time > 0f && blendIn.Style != CinemachineBlendDefinition.Styles.Cut)
                {
                    yield return WaitSecondsOrSkip(blendIn.Time);
                }
                else
                {
                    yield return null;
                }

                if (_isSkipRequested) break;

                shot.OnShotArrived?.Invoke();

                // カメラ到達後の滞在時間
                if (shot.HoldDuration > 0f)
                {
                    yield return WaitSecondsOrSkip(shot.HoldDuration);
                }
            }
        }

        private IEnumerator PlayTimelineRoutine(PlayableDirector director)
        {
            _activeTimeline = director;
            director.time = 0d;
            director.Play();

            while (director != null && director.state == PlayState.Playing)
            {
                if (_isSkipRequested)
                {
                    // スキップ時は末尾評価してから停止し、Timeline内のイベント整合性を保つ
                    director.time = director.duration;
                    director.Evaluate();
                    director.Stop();
                    break;
                }
                yield return null;
            }

            _activeTimeline = null;
        }

        private IEnumerator ReturnToGameplayCameraRoutine(CinemachineBlendDefinition returnBlend)
        {
            if (_cinemachineBrain == null) yield break;

            // スキップ時は待機せず即座に戻す
            CinemachineBlendDefinition effectiveBlend = _isSkipRequested
                ? new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f)
                : returnBlend;

            _cinemachineBrain.DefaultBlend = effectiveBlend;

            if (_activeShotCamera != null)
            {
                SetCameraPriority(_activeShotCamera, InactiveShotPriority);
                _activeShotCamera = null;
            }

            if (_gameplayAnchorCamera != null)
            {
                _gameplayAnchorCamera.Prioritize();
            }

            if (effectiveBlend.Time > 0f && effectiveBlend.Style != CinemachineBlendDefinition.Styles.Cut)
            {
                float elapsed = 0f;
                while (elapsed < effectiveBlend.Time && !_isSkipRequested)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }
            }
        }

        private IEnumerator WaitUntilAnchorCameraLiveRoutine()
        {
            // WaveEmitter.LateUpdate() 等から発火された場合、最初の yield return null は
            // CinemachineBrain.LateUpdate() より前の次フレーム Update で再開することがある。
            // また ActiveVirtualCamera は前回再生の値が残留するため、
            // CameraActivatedEvent で今回の Brain 更新による AnchorCamera 確定を検知する。
            for (int i = 0; i < AnchorLiveMaxWaitFrames; i++)
            {
                if (_isAnchorActivated)
                {
                    break;
                }

                yield return null;

                if (_cinemachineBrain == null || _gameplayAnchorCamera == null)
                {
                    break;
                }
            }

            StopListeningAnchorActivation();
        }

        private void BeginListeningAnchorActivation()
        {
            _isAnchorActivated = false;
            if (!_isListeningAnchorActivation)
            {
                CinemachineCore.CameraActivatedEvent.AddListener(HandleCameraActivated);
                _isListeningAnchorActivation = true;
            }
        }

        private void StopListeningAnchorActivation()
        {
            if (_isListeningAnchorActivation)
            {
                CinemachineCore.CameraActivatedEvent.RemoveListener(HandleCameraActivated);
                _isListeningAnchorActivation = false;
            }
        }

        private void HandleCameraActivated(ICinemachineCamera.ActivationEventParams evt)
        {
            if (ReferenceEquals(evt.Origin, _cinemachineBrain)
                && ReferenceEquals(evt.IncomingCamera, _gameplayAnchorCamera))
            {
                _isAnchorActivated = true;
            }
        }

        private IEnumerator WaitSecondsOrSkip(float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration && !_isSkipRequested)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private void BeginCinematicControl(PlaybackRequest request)
        {
            // 1. ポーズ禁止
            if (request.IsPauseBlocked && GameManager.Instance != null)
            {
                GameManager.Instance.AddPauseBlocker(this, forceResumeIfPaused: true);
                _isPauseBlocked = true;
            }

            // 1.5. 演出中のステージクリア割り込み防止（モードA：演出終了までクリア処理を待機させる）
            if (request.IsStageClearBlocked && _blockedStageManager == null && StageManager.Current != null)
            {
                _blockedStageManager = StageManager.Current;
                _blockedStageManager.AddClearBlocker(this);
            }

            // 2. プレイヤー入力ロック（移動や波照射を安全に停止）
            if (request.IsPlayerInputLocked && GameManager.Actions != null)
            {
                _isPlayerActionsEnabledBeforeLock = GameManager.Actions.Player.enabled;
                GameManager.Actions.Player.Disable();
                _isPlayerInputLocked = true;
            }

            // 3. HUD のデフォルト自動非表示 ＆ 外部イベント通知
            _isHudHidden = request.IsPlayerHudHidden;
            if (request.IsPlayerHudHidden)
            {
                HideDefaultPlayerHud();
            }
            OnCinematicStarted?.Invoke(request.IsPlayerHudHidden);

            // 4. 先に CameraBehavior で ADS 等を解除して通常カメラ姿勢を確定してから AnchorCamera へコピーする
            if (_cameraBehavior != null)
            {
                _cameraBehavior.SetExternalControl(true);
            }

            EnsureAnchorCamera();
            _gameplayAnchorCamera.transform.SetPositionAndRotation(_mainCamera.transform.position, _mainCamera.transform.rotation);
            _gameplayAnchorCamera.Lens.FieldOfView = _mainCamera.fieldOfView;
            _gameplayAnchorCamera.Priority = new PrioritySettings { Enabled = true, Value = AnchorCameraPriority };
            _gameplayAnchorCamera.PreviousStateIsValid = false;
            _gameplayAnchorCamera.gameObject.SetActive(true);

            _originalBrainBlend = _cinemachineBrain.DefaultBlend;
            _cinemachineBrain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            BeginListeningAnchorActivation();
            _cinemachineBrain.enabled = true;
            _cinemachineBrain.ResetState();
            _gameplayAnchorCamera.Prioritize();
        }

        private void EndCinematicControl(
            bool canExecutePendingClear = true,
            bool isKeepingCamera = false,
            bool canRestorePlayerInput = true)
        {
            StopListeningAnchorActivation();

            if (isKeepingCamera)
            {
                // 演出カメラ・CinemachineBrain・外部制御・HUD非表示・プレイヤー入力ロックは維持する
                _isCameraHeldAfterEnd = true;
                if (_gameplayAnchorCamera != null)
                {
                    _gameplayAnchorCamera.gameObject.SetActive(false);
                }
            }
            else
            {
                _isCameraHeldAfterEnd = false;

                // 1. CinemachineBrain を即座に無効化し、CameraBehavior へ速やかに復帰
                if (_cinemachineBrain != null)
                {
                    _cinemachineBrain.DefaultBlend = _originalBrainBlend;
                    _cinemachineBrain.enabled = false;
                }

                if (_gameplayAnchorCamera != null)
                {
                    _gameplayAnchorCamera.gameObject.SetActive(false);
                }

                RestoreSavedCameraStates();
                _activeShotCamera = null;

                if (_cameraBehavior != null)
                {
                    _cameraBehavior.SetExternalControl(false);
                }

                // 2. HUD の復元 ＆ 終了イベント通知
                RestoreDefaultPlayerHud();
                _isHudHidden = false;
                OnCinematicEnded?.Invoke();

                // 3. プレイヤー入力の復元
                // ※クリア予約を解放する直前に元の入力状態へ戻しておくことで、
                //   直後に起動する StageResultUI の入力設定（Player.Disable / UI.Enable）が正しく最終状態になる
                if (_isPlayerInputLocked)
                {
                    if (canRestorePlayerInput &&
                        GameManager.Actions != null &&
                        _isPlayerActionsEnabledBeforeLock &&
                        (GameManager.Instance == null || !GameManager.Instance.IsPaused))
                    {
                        GameManager.Actions.Player.Enable();
                    }
                    _isPlayerInputLocked = false;
                }
            }

            // 4. ポーズ禁止の解除
            if (_isPauseBlocked)
            {
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.RemovePauseBlocker(this);
                }
                _isPauseBlocked = false;
            }

            // 5. ステージクリア待機の解除（次の待機キューにもクリアブロックがある場合は全演出終了まで維持）
            bool hasNextClearBlockingRequest = _requestQueue.Count > 0 && _requestQueue.Peek().IsStageClearBlocked;
            if (_blockedStageManager != null && (!hasNextClearBlockingRequest || !canExecutePendingClear))
            {
                StageManager managerToRelease = _blockedStageManager;
                _blockedStageManager = null;
                managerToRelease.RemoveClearBlocker(this, canExecutePendingClear);
            }
        }

        private void ForceCleanupImmediate(bool isDestroyingOrDisabling = false)
        {
            if (_playbackCoroutine != null)
            {
                StopCoroutine(_playbackCoroutine);
                _playbackCoroutine = null;
            }

            if (_activeTimeline != null)
            {
                _activeTimeline.Stop();
                _activeTimeline = null;
            }

            if (_isPlaying || _isCameraHeldAfterEnd || _isPlayerInputLocked || _isPauseBlocked || _isHudHidden || _blockedStageManager != null)
            {
                // カメラ維持後のシーン遷移（破棄）時やクリア済み状態では Player 入力を誤って再有効化しない
                bool isStageCleared = StageManager.Current != null && StageManager.Current.PlayState == StagePlayState.Cleared;
                bool canRestorePlayerInput = !(isDestroyingOrDisabling && _isCameraHeldAfterEnd) && !isStageCleared;
                EndCinematicControl(
                    canExecutePendingClear: !isDestroyingOrDisabling,
                    isKeepingCamera: false,
                    canRestorePlayerInput: canRestorePlayerInput);
            }

            _activeRequest = null;
            _isPlaying = false;
            _isSkipRequested = false;
        }

        private void HideDefaultPlayerHud()
        {
            _autoHiddenHudCanvases.Clear();

            // プレイ中HUD（PF_UICanvas）を自動で検出し、CinematicCanvasHider 未付与なら自動で一時非表示にする
            PlayerLifeUI[] lifeUIs = FindObjectsByType<PlayerLifeUI>(FindObjectsSortMode.None);
            for (int i = 0; i < lifeUIs.Length; i++)
            {
                if (lifeUIs[i] == null) continue;

                Canvas canvas = lifeUIs[i].GetComponentInParent<Canvas>();
                if (canvas == null) continue;
                Canvas rootCanvas = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;

                // CinematicCanvasHider が既に付いている場合は重複管理を避ける
                if (rootCanvas.GetComponent<CinematicCanvasHider>() != null) continue;

                bool isAlreadyTracked = false;
                for (int j = 0; j < _autoHiddenHudCanvases.Count; j++)
                {
                    if (_autoHiddenHudCanvases[j].canvas == rootCanvas)
                    {
                        isAlreadyTracked = true;
                        break;
                    }
                }
                if (isAlreadyTracked) continue;

                _autoHiddenHudCanvases.Add((rootCanvas, rootCanvas.enabled));
                rootCanvas.enabled = false;
            }
        }

        private void RestoreDefaultPlayerHud()
        {
            for (int i = 0; i < _autoHiddenHudCanvases.Count; i++)
            {
                (Canvas canvas, bool isEnabledBeforeHide) = _autoHiddenHudCanvases[i];
                if (canvas != null)
                {
                    canvas.enabled = isEnabledBeforeHide;
                }
            }
            _autoHiddenHudCanvases.Clear();
        }

        private void SaveCameraStateOnce(CinemachineCamera cam)
        {
            if (cam == null || _savedCameraStates.ContainsKey(cam)) return;
            _savedCameraStates.Add(cam, new SavedCameraState(cam.Priority, cam.gameObject.activeSelf));
        }

        private void RestoreSavedCameraStates()
        {
            foreach (KeyValuePair<CinemachineCamera, SavedCameraState> pair in _savedCameraStates)
            {
                if (pair.Key != null)
                {
                    pair.Key.Priority = pair.Value.Priority;
                    pair.Key.gameObject.SetActive(pair.Value.IsActiveSelf);
                }
            }
            _savedCameraStates.Clear();
        }

        private static void ResetSplineDollyPositionIfNeeded(CinemachineCamera targetCam)
        {
            if (targetCam == null) return;
            if (targetCam.TryGetComponent(out CinemachineSplineDolly splineDolly))
            {
                // 待機中や前回再生で進んだ位置が残らないよう、ショット開始時に始点へ戻す
                splineDolly.CameraPosition = 0f;
                targetCam.PreviousStateIsValid = false;
            }
        }

        private static void SetCameraPriority(CinemachineCamera cam, int priority)
        {
            if (cam == null) return;
            cam.Priority = new PrioritySettings { Enabled = true, Value = priority };
        }

        private static bool IsSkipInputTriggered()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
            {
                return true;
            }

            Gamepad pad = Gamepad.current;
            if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame))
            {
                return true;
            }

            return false;
        }
    }
}
