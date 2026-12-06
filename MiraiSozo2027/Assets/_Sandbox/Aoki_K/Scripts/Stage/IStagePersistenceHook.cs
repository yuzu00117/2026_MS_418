using System.Collections.Generic;

namespace Aura.Stage
{
    /// <summary>
    /// セーブ＆ロード機能（次フェーズで実装）と StageManager を疎結合につなぐ永続化フック。
    /// セーブ未実装の間は StageManager.PersistenceHook が null のまま動作する。
    /// </summary>
    public interface IStagePersistenceHook
    {
        /// <summary>指定ステージで過去にクリア確定・保存済みの収集スロット一覧を返す</summary>
        IReadOnlyCollection<int> GetSavedCollectedSlots(string stageId);

        /// <summary>ステージクリアと今回の収集スロットをセーブデータへ確定保存する</summary>
        void CommitStageClear(string stageId, IReadOnlyCollection<int> collectedSlots);
    }
}
