// 念力の強調表示の描き方の設定。PhononkinesisHighlighter のインスペクターの値を、描画パスへ渡すためにまとめる。
using UnityEngine;

namespace Aura.Kinesis
{
    /// <summary>強調表示の描き方の設定。</summary>
    internal struct PhononkinesisHighlightStyle
    {
        /// <summary>状態の番号ごとの色。0 は使わない。</summary>
        public Vector4[] Colors;
        /// <summary>輪郭線の太さ（フチから物の中心までの距離に対する割合）。</summary>
        public float OutlineRatio;
        /// <summary>輪郭線の最小の太さ（ピクセル）。遠くの小さな物でも輪郭が消えないようにする。</summary>
        public float MinOutlineWidth;
        public float FillOpacity;
        public bool IsThroughWalls;
        /// <summary>輪郭線から内側へ、だんだん薄くしていく幅（フチから物の中心までの距離に対する割合）。0 で無し。</summary>
        public float GradientRatio;
        public bool HasPattern;
        public float PatternScale;
        public float PatternSpeed;
        public float PatternThickness;
        public float PatternOpacity;
        /// <summary>模様の線の太さのばらつき（0～1）。</summary>
        public float PatternThicknessVariation;
        /// <summary>模様の線の濃さのばらつき（0～1）。</summary>
        public float PatternOpacityVariation;
        /// <summary>模様の波っぽさ（0～1）。</summary>
        public float PatternWave;
        /// <summary>模様の線から外側へ薄くしていく幅（ピクセル）。0 でぼかし無し。</summary>
        public float PatternGlowWidth;
    }
}
