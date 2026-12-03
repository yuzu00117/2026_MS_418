namespace Aura.StageSelect
{
    /// <summary>
    /// ステージセレクト画面の操作状態
    /// </summary>
    public enum StageSelectState
    {
        /// <summary>俯瞰視点でステージノードを選ぶ状態</summary>
        Overview,

        /// <summary>選択したステージにカメラが寄り、詳細確認・出発待機している状態</summary>
        Focused,

        /// <summary>ステージシーンへ遷移中の状態（入力ロック）</summary>
        Transitioning
    }
}
