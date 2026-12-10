// 念力の強調表示で、1 つの Renderer をどう描くかの情報。
using UnityEngine;

namespace Aura.Kinesis
{
    /// <summary>強調表示する 1 つの Renderer。</summary>
    internal struct PhononkinesisHighlightItem
    {
        public Renderer Renderer;
        public int SubMeshCount;
        /// <summary>x: 対象の番号、y: 状態の番号（どちらもシェーダーに渡すため /255 済み）。</summary>
        public Vector4 Id;
        /// <summary>対象全体（この Renderer を含む物すべて）のワールドでの範囲。</summary>
        public Bounds TargetBounds;
        /// <summary>対象全体が画面に映る大きさ（ビューポート単位の幅と高さ）。カメラごとに求める。</summary>
        public Vector2 ViewportSize;
    }
}
