using UnityEngine;

namespace Aura.ObjectInfo
{
    /// @brief 波の種類の選択肢。プレイヤーが撃つのは電磁波と超音波の 2 種
    /// 共鳴波はギミック専用（クリスタルを起動するタレットなど）で、プレイヤーは撃てない
    /// 対応する WaveType のアセットは、WaveTypeInfo（Resources/SO_WaveTypeInfo）の枠で割り当てる
    public enum WaveKind
    {
        [InspectorName("電磁波")]
        Electromagnetic = 0,

        [InspectorName("超音波")]
        Ultrasound = 1,

        [InspectorName("共鳴波")]
        Resonance = 2,
    }
}
