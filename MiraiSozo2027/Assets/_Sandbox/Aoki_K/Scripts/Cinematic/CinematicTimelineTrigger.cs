using System.Collections.Generic;
using Aura.Entities;
using Aura.Inspector;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;

namespace Aura.Cinematic
{
    /// <summary>
    /// Unity Timeline (PlayableDirector) のカットシーンを CinematicCameraManager 経由で安全に再生するトリガー。
    /// プレイヤー操作ロック・ポーズ禁止・HUD一時非表示・通常カメラ復帰を自動で統一管理する。
    /// </summary>
    public class CinematicTimelineTrigger : MonoBehaviour
    {
        [Header("Timeline")]
        [Tooltip("再生する PlayableDirector（未指定時は自身から取得）")]
        [SerializeField] private PlayableDirector _director;

        [Header("Trigger Settings")]
        [Tooltip("プレイヤーが Trigger コライダーに進入したら自動で再生するか")]
        [SerializeField] private bool _isPlayedOnPlayerEnter = false;

        [Tooltip("ON にすると1度再生したあとは再発火しない")]
        [SerializeField] private bool _isPlayOnce = true;

        [Header("Playback Options")]
        [SerializeField] private bool _isPlayerInputLocked = true;
        [SerializeField] private bool _isPauseBlocked = true;
        [SerializeField] private bool _isStageClearBlocked = true;
        [SerializeField] private bool _isPlayerHudHidden = true;
        [SerializeField] private bool _canSkip = false;
        [SerializeField] private CinematicQueueMode _queueMode = CinematicQueueMode.Enqueue;

        [Header("Return to Gameplay Camera")]
        [Tooltip("ON にすると演出終了後にプレイヤーカメラへ戻さず、演出カメラ・HUD非表示・入力ロックを維持する（クリア演出＋リザルト表示用）")]
        [SerializeField] private bool _isKeepingCameraAfterEnd = false;
        [SerializeField] private CinemachineBlendDefinition.Styles _returnBlendStyle = CinemachineBlendDefinition.Styles.EaseInOut;
        [SerializeField, Min(0f)] private float _returnBlendDuration = 0.4f;

        [Header("Events")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onTimelineCompleted = new UnityEvent();

        private readonly HashSet<Collider> _insidePlayerColliders = new HashSet<Collider>();
        private bool _hasPlayed;

        private void Awake()
        {
            if (_director == null)
            {
                _director = GetComponent<PlayableDirector>();
            }
        }

        private void OnDisable()
        {
            _insidePlayerColliders.Clear();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!_isPlayedOnPlayerEnter || !enabled || other == null) return;

            if (other.GetComponentInParent<Player>() == null && !other.CompareTag("Player"))
            {
                return;
            }

            // 複数コライダーを持つプレイヤーの1回の進入で重複発火しないよう、最初のコライダー進入時のみ再生する
            _insidePlayerColliders.RemoveWhere(collider => collider == null);
            bool isFirstColliderEntered = _insidePlayerColliders.Count == 0;
            if (_insidePlayerColliders.Add(other) && isFirstColliderEntered)
            {
                Play();
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (other == null) return;
            _insidePlayerColliders.Remove(other);
        }

        /// <summary>
        /// Timeline カットシーンを再生する（ギミックの UnityEvent からも呼び出し可能）
        /// </summary>
        [ShowInEventMenu]
        public void Play()
        {
            if (_isPlayOnce && _hasPlayed) return;
            if (_director == null)
            {
                Debug.LogWarning($"{nameof(CinematicTimelineTrigger)}: PlayableDirector が設定されていません。", this);
                return;
            }

            CinematicCameraManager manager = CinematicCameraManager.GetOrCreate();
            if (manager == null) return;

            bool isStarted = manager.PlayTimeline(
                _director,
                _isPlayerInputLocked,
                _isPauseBlocked,
                _isStageClearBlocked,
                _isPlayerHudHidden,
                _canSkip,
                _queueMode,
                _returnBlendStyle,
                _returnBlendDuration,
                () => _onTimelineCompleted?.Invoke(),
                _isKeepingCameraAfterEnd
            );
            if (isStarted)
            {
                _hasPlayed = true;
            }
        }

        /// <summary>再生済みフラグをリセットする</summary>
        [ShowInEventMenu]
        public void ResetPlayedState()
        {
            _hasPlayed = false;
        }
    }
}
