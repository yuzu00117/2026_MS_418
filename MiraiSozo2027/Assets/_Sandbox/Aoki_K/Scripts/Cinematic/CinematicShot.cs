using System;
using Aura.Inspector;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;

namespace Aura.Cinematic
{
    /// <summary>
    /// 演出シーケンス内の1カット（1台の CinemachineCamera）の定義
    /// </summary>
    [Serializable]
    public class CinematicShot
    {
        [Tooltip("このカットで使用する CinemachineCamera（シーン上に配置）")]
        [SerializeField] private CinemachineCamera _camera;

        [Tooltip("このカットへ切り替える際のブレンド方式")]
        [SerializeField] private CinemachineBlendDefinition.Styles _blendInStyle = CinemachineBlendDefinition.Styles.EaseInOut;

        [Tooltip("このカットへ切り替えるブレンド秒数（0 または Cut で瞬時切替）")]
        [SerializeField, Min(0f)] private float _blendInDuration = 0.6f;

        [Tooltip("カメラ到達後にこのカットへ留まる秒数")]
        [SerializeField, Min(0f)] private float _holdDuration = 1.5f;

        [Tooltip("このカットへのブレンド開始時に呼ばれるイベント")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onShotStarted = new UnityEvent();

        [Tooltip("このカットへカメラが到達した瞬間に呼ばれるイベント（扉が開き始めるタイミング同期等に利用）")]
        [SerializeField, FilteredEventMenu] private UnityEvent _onShotArrived = new UnityEvent();

        public CinemachineCamera Camera => _camera;
        public CinemachineBlendDefinition.Styles BlendInStyle => _blendInStyle;
        public float BlendInDuration => _blendInDuration;
        public float HoldDuration => _holdDuration;
        public UnityEvent OnShotStarted => _onShotStarted;
        public UnityEvent OnShotArrived => _onShotArrived;

        public CinemachineBlendDefinition CreateBlendInDefinition()
        {
            if (_blendInStyle == CinemachineBlendDefinition.Styles.Cut || _blendInDuration <= 0f)
            {
                return new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            }
            return new CinemachineBlendDefinition(_blendInStyle, _blendInDuration);
        }
    }
}
