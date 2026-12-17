using UnityEngine;

namespace Aura.Wave
{
    /// @brief WaveEmitter の撃ち方の段階。引き金を押してからの流れ（扇 → しぼむ → ビーム）のどこにいるか
    /// エフェクトの部品（WaveFireEffect）が、段階ごとにエフェクトを出し分けるのに使う
    /// シーンやプレハブには番号で保存されるので、番号を変えず、新しい値は最後に足す
    public enum WaveFireStage
    {
        [InspectorName("扇")]
        Fan = 0,        ///< 扇（「長押しでしぼむ」で、まだしぼみ始めていない間も含む）

        [InspectorName("しぼむ")]
        Narrowing = 1,  ///< 「長押しでしぼむ」で、しぼんでいる扇（「しぼみきったらビームにする」がオフなら、しぼみきった後も）

        [InspectorName("ビーム")]
        Beam = 2,       ///< ビーム（点と線）。「撃ち方」がビームのときと、「しぼみきったらビームにする」でしぼみきった後
    }
}
