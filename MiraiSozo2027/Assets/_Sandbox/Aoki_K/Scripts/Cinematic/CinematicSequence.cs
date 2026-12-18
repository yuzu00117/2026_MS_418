using System;
using System.Collections.Generic;
using Aura.Inspector;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;

namespace Aura.Cinematic
{
    /// <summary>
    /// 1つ以上の CinematicShot をまとめて再生するための演出シーケンス定義
    /// </summary>
    [Serializable]
    public class CinematicSequence
    {
        [Header("Shots")]
        [Tooltip("順番に再生する演出カット一覧")]
        [SerializeField] private List<CinematicShot> _shots = new List<CinematicShot>();

        [Header("Return to Gameplay Camera")]
        [Tooltip("ON にすると演出終了後にプレイヤーカメラへ戻さず、最後の演出カメラ・HUD非表示・入力ロックを維持する（クリア演出＋リザルト表示用）")]
        [SerializeField] private bool _isKeepingCameraAfterEnd = false;

        [Tooltip("演出終了時にプレイヤーカメラへ戻る際のブレンド方式")]
        [SerializeField] private CinemachineBlendDefinition.Styles _returnBlendStyle = CinemachineBlendDefinition.Styles.EaseInOut;

        [Tooltip("演出終了時にプレイヤーカメラへ戻る秒数（0 または Cut で瞬時に戻す）")]
        [SerializeField, Min(0f)] private float _returnBlendDuration = 0.4f;

        [Header("Playback Options")]
        [Tooltip("演出中にプレイヤーの操作（移動・能力など）をロックするか")]
        [SerializeField] private bool _isPlayerInputLocked = true;

        [Tooltip("演出中にポーズ／オプションメニューの起動を禁止するか")]
        [SerializeField] private bool _isPauseBlocked = true;

        [Tooltip("演出中に StageManager.ClearStage() が呼ばれた場合、演出終了までクリア処理を待機するか")]
        [SerializeField] private bool _isStageClearBlocked = true;

        [Tooltip("演出中にプレイ中HUD（PF_UICanvas や CinematicCanvasHider 対象）を非表示にするか")]
        [SerializeField] private bool _isPlayerHudHidden = true;

        [Tooltip("ボタン入力で演出をスキップできるようにするか")]
        [SerializeField] private bool _canSkip = false;

        [Tooltip("別の演出が再生中に呼ばれたときの処理方針")]
        [SerializeField] private CinematicQueueMode _queueMode = CinematicQueueMode.Enqueue;

        [Header("Events")]
        [Tooltip("この演出シーケンス開始時に呼ばれるイベント")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onSequenceStarted = new UnityEvent();

        [Tooltip("この演出シーケンス終了後（カメラ復帰完了時）に呼ばれるイベント")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onSequenceCompleted = new UnityEvent();

        public IReadOnlyList<CinematicShot> Shots => _shots;
        public bool IsKeepingCameraAfterEnd => _isKeepingCameraAfterEnd;
        public CinemachineBlendDefinition.Styles ReturnBlendStyle => _returnBlendStyle;
        public float ReturnBlendDuration => _returnBlendDuration;
        public bool IsPlayerInputLocked => _isPlayerInputLocked;
        public bool IsPauseBlocked => _isPauseBlocked;
        public bool IsStageClearBlocked => _isStageClearBlocked;
        public bool IsPlayerHudHidden => _isPlayerHudHidden;
        public bool CanSkip => _canSkip;
        public CinematicQueueMode QueueMode => _queueMode;
        public UnityEvent OnSequenceStarted => _onSequenceStarted;
        public UnityEvent OnSequenceCompleted => _onSequenceCompleted;

        public CinemachineBlendDefinition CreateReturnBlendDefinition()
        {
            if (_returnBlendStyle == CinemachineBlendDefinition.Styles.Cut || _returnBlendDuration <= 0f)
            {
                return new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            }
            return new CinemachineBlendDefinition(_returnBlendStyle, _returnBlendDuration);
        }
    }
}
