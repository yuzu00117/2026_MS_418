using UnityEngine;

namespace Aura.Gimmick
{
    /// @brief 念力で掴まれている間、物理で運ばれる代わりに「プレイヤーが狙っている点」を受け取る物（レバーなど）
    /// 念力は、掴んだ物の親までにこれがあれば物を引っぱらず、毎 FixedUpdate で狙っている点を渡すだけにする。
    /// どう動くかは受け取った側が決める（運ぶための補正に動きをゆがめられないようにするため）
    public interface IHoldAimReceiver
    {
        /// @brief 念力が狙っている点（ワールド座標）を受け取る。掴まれている間だけ、毎 FixedUpdate で呼ばれる
        void ReceiveHoldAim(Vector3 aimPoint);
    }
}
