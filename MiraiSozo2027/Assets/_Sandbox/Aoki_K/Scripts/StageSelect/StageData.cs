using System.Collections.Generic;
using SceneFlow;
using UnityEngine;

namespace Aura.StageSelect
{
    /// <summary>
    /// 1ステージ分の静的定義データ（アセット命名例: SO_Stage_01）
    /// </summary>
    [CreateAssetMenu(fileName = "SO_Stage_", menuName = "Aura/Stage Select/Stage Data")]
    public class StageData : ScriptableObject
    {
        [Header("Stage Identity")]
        [Tooltip("進捗管理や解放判定で使う一意のID（例: stage_01）")]
        [SerializeField] private string _stageId = "stage_01";

        [Tooltip("画面に表示するステージ名")]
        [SerializeField] private string _displayName = "Stage 1";

        [Tooltip("ステージ選択時に詳細パネルへ表示する説明文")]
        [SerializeField, TextArea(2, 5)] private string _description = "";

        [Header("Scene Transition")]
        [Tooltip("遷移先のシーンアセット（Build Settings に登録済みのシーンを指定）")]
        [SerializeField] private SceneReference _targetScene = new SceneReference();

        [Header("Visual (Optional)")]
        [Tooltip("詳細パネル等に表示するサムネイル画像（任意）")]
        [SerializeField] private Sprite _thumbnail;

        [Header("Collectibles")]
        [Tooltip("このステージに存在する収集アイテムの総数（ステージセレクト画面の表示に使用）")]
        [SerializeField, Min(0)] private int _totalCollectibleCount = 3;

        [Header("Unlock Settings (将来の進捗連携用)")]
        [Tooltip("このステージを解放するためにクリアが必要な前提ステージID一覧")]
        [SerializeField] private List<string> _prerequisiteStageIds = new List<string>();

        public string StageId => _stageId;
        public string DisplayName => _displayName;
        public string Description => _description;
        public SceneReference TargetScene => _targetScene;
        public Sprite Thumbnail => _thumbnail;
        public int TotalCollectibleCount => _totalCollectibleCount;
        public IReadOnlyList<string> PrerequisiteStageIds => _prerequisiteStageIds;
    }
}
