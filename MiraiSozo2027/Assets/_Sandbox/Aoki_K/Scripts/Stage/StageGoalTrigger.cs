using Aura.Entities;
using Aura.Inspector;
using UnityEngine;

namespace Aura.Stage
{
    /// <summary>
    /// 外部オブジェクトから StageManager.ClearStage() を呼び出すための汎用クリアトリガー。
    /// ゴールエリアのコライダー接触、または他ギミックからの UnityEvent 経由の両方で使用できる。
    /// </summary>
    public class StageGoalTrigger : MonoBehaviour
    {
        [Tooltip("対象とする StageManager（未指定時はシーン内の StageManager.Current を自動参照）")]
        [SerializeField] private StageManager _stageManager;

        [Tooltip("プレイヤーが Trigger コライダーに進入したら自動でクリアするか")]
        [SerializeField] private bool _clearOnPlayerEnter = true;

        private bool _hasTriggered;

        private void OnTriggerEnter(Collider other)
        {
            if (!_clearOnPlayerEnter || _hasTriggered || other == null || !enabled) return;

            if (other.GetComponentInParent<Player>() == null && !other.CompareTag("Player"))
            {
                return;
            }

            TriggerClear();
        }

        /// <summary>
        /// クリアAPIを呼び出す（ギミックやイベントからも呼び出し可能）
        /// </summary>
        [ShowInEventMenu]
        public void TriggerClear()
        {
            if (_hasTriggered) return;

            StageManager manager = _stageManager != null ? _stageManager : StageManager.Current;
            if (manager == null)
            {
                Debug.LogWarning($"{nameof(StageGoalTrigger)}: シーン内に StageManager が見つかりません。", this);
                return;
            }

            _hasTriggered = true;
            manager.ClearStage();
        }
    }
}
