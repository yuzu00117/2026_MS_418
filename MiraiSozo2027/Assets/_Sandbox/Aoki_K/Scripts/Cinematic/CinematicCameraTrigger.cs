using System.Collections.Generic;
using Aura.Entities;
using Aura.Inspector;
using UnityEngine;

namespace Aura.Cinematic
{
    /// <summary>
    /// ステージに配置して演出カメラシーケンスを発火させる汎用トリガー。
    /// ・ギミックの UnityEvent から Play() を直接呼び出せる
    /// ・コライダーへのプレイヤー進入でも自動発火できる
    /// </summary>
    public class CinematicCameraTrigger : MonoBehaviour
    {
        [Header("Trigger Settings")]
        [Tooltip("プレイヤーが Trigger コライダーに進入したら自動で演出を再生するか")]
        [SerializeField] private bool _isPlayedOnPlayerEnter = false;

        [Tooltip("ON にすると1度再生したあとは再発火しない")]
        [SerializeField] private bool _isPlayOnce = true;

        [Header("Cinematic Sequence")]
        [SerializeField] private CinematicSequence _sequence = new CinematicSequence();

        private readonly HashSet<Collider> _insidePlayerColliders = new HashSet<Collider>();
        private bool _hasPlayed;

        private void OnDisable()
        {
            _insidePlayerColliders.Clear();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!enabled || !_isPlayedOnPlayerEnter || other == null) return;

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
        /// 設定された演出カメラシーケンスを再生する（ギミックの UnityEvent からも呼び出し可能）
        /// </summary>
        [ShowInEventMenu]
        public void Play()
        {
            if (_isPlayOnce && _hasPlayed) return;

            CinematicCameraManager manager = CinematicCameraManager.GetOrCreate();
            if (manager == null) return;

            if (manager.Play(_sequence))
            {
                _hasPlayed = true;
            }
        }

        /// <summary>再生済みフラグをリセットして再度発火可能にする</summary>
        [ShowInEventMenu]
        public void ResetPlayedState()
        {
            _hasPlayed = false;
        }

#if UNITY_EDITOR
        [ContextMenu("Debug: 演出を再生 (Play)")]
        private void DebugPlay()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Playモード中に実行してください。");
                return;
            }
            Play();
        }
#endif
    }
}
