using UnityEngine;

namespace LoadingTest.C
{
    /// <summary>
    /// ロード画面に出す Tips の一覧。文言をコードから分けて、Inspector で差し替えられるようにする。
    /// </summary>
    [CreateAssetMenu(fileName = "SO_LoadingTips", menuName = "LoadingTest/Loading Tips")]
    public class LoadingTipsData : ScriptableObject
    {
        [SerializeField, TextArea(1, 3)] private string[] _tips;

        /// <summary>Tips が1件以上あるか。</summary>
        public bool HasTips => _tips != null && _tips.Length > 0;

        /// <summary>
        /// ランダムに1件返す。前回と同じ文言が続かないよう、前回の番号を渡すと除いて選ぶ。
        /// </summary>
        /// <param name="previousIndex">前回の番号。なければ -1</param>
        /// <param name="index">今回選んだ番号</param>
        /// <returns>Tips の文言。1件も無ければ空文字</returns>
        public string GetRandomTip(int previousIndex, out int index)
        {
            index = -1;
            if (!HasTips) return string.Empty;

            if (_tips.Length == 1)
            {
                index = 0;
                return _tips[0];
            }

            // 前回の番号を除いた範囲から選ぶ(O(1))
            int pick = Random.Range(0, _tips.Length - 1);
            if (previousIndex >= 0 && pick >= previousIndex) pick++;
            index = pick;
            return _tips[pick];
        }
    }
}
