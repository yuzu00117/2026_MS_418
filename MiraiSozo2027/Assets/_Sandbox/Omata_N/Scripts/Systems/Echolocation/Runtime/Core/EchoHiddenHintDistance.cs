using UnityEngine;

namespace Aura.Echolocation
{
    /// <summary>透明な時のヒントを距離で変えるときの、プレイヤーから物までの距離。</summary>
    public static class EchoHiddenHintDistance
    {
        /// <summary>
        /// 物の向きに合わせた箱（Rendererのローカルの境界）の一番近い所までの距離。中にいるときは0。
        /// 世界の軸にそろえた箱（Renderer.bounds）だと、回転した細長い物で箱が大きく膨らみ、離れているのに近いと判定されるため使わない。
        /// メッシュの面まで正確に測ると毎フレームの負荷が大きく、スキンメッシュでは形が毎フレーム変わるため、箱で近似する。
        /// </summary>
        public static float FromRenderer(Renderer renderer, Vector3 point)
        {
            // スキンメッシュのローカルの境界は、ルートボーンの空間で表される。
            var space = renderer is SkinnedMeshRenderer skinned && skinned.rootBone ? skinned.rootBone : renderer.transform;
            return FromLocalBounds(space.localToWorldMatrix, renderer.localBounds, point);
        }

        /// <summary>localToWorldで置いた箱boundsの、一番近い所までの距離。</summary>
        public static float FromLocalBounds(Matrix4x4 localToWorld, Bounds bounds, Vector3 point)
        {
            var local = localToWorld.inverse.MultiplyPoint3x4(point);
            // 拡大率が軸ごとに違うと、ローカルで一番近い点が世界でも一番近いとは限らないが、
            // 箱の上の点までの距離なので、実際より近く判定することはない。
            var closest = localToWorld.MultiplyPoint3x4(bounds.ClosestPoint(local));
            return Vector3.Distance(point, closest);
        }
    }
}
