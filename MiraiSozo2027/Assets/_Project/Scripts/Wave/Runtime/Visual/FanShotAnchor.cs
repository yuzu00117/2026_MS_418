using UnityEngine;

namespace Aura.Wave
{
    /// @brief 撃ち手の今の出る位置と向き。WaveEmitter が毎フレーム書き直し、撃ち手についていく扇の 1 発（FanShotInfo）が読む
    /// 1 つの WaveEmitter が 1 つだけ持ち、ついていく 1 発はすべて同じ物を読む（どの 1 発も、今の撃ち手の位置からまっすぐ並ぶ）
    public sealed class FanShotAnchor
    {
        /// @brief 今の出る位置
        public Vector3 Origin { get; private set; }

        /// @brief 今の向き（正規化したもの）
        public Vector3 Direction { get; private set; } = Vector3.forward;

        /// @brief 今の、出る位置の上の向き
        public Vector3 Up { get; private set; } = Vector3.up;

        /// @brief 今の位置と向きを書き直す（WaveEmitter が呼ぶ）
        /// @param origin 出る位置
        /// @param direction 向き（正規化したもの）
        /// @param up 出る位置の上の向き
        internal void Set(Vector3 origin, Vector3 direction, Vector3 up)
        {
            Origin = origin;
            Direction = direction;
            Up = up;
        }
    }
}
