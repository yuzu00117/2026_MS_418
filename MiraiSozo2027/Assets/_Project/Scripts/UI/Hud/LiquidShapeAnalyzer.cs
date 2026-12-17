#if UNITY_EDITOR
using System.IO;
using UnityEngine;

namespace Aura.UI.Hud
{
    /// <summary>
    /// 液体を入れる容器の画像から、液体が入る所（縁の太さだけ内側）の高さの範囲を求める（エディタ専用）。
    /// 縁の判定は「MS/UI/LiquidFill」シェーダーの InnerMask と同じやり方にして、シェーダーの見た目と範囲がずれないようにする
    /// </summary>
    internal static class LiquidShapeAnalyzer
    {
        private const int Directions = 16;
        // シェーダーは smoothstep(0.35, 0.65) で縁をぼかしている。その真ん中を「液体が入る」の境目にする
        private const float InnerThreshold = 0.5f;
        // 大きな画像でも待たされないよう、調べる画素をこの数くらいまで間引く
        private const int MaxScanSize = 256;

        /// <summary>液体が入る所の一番下と一番上（テクスチャの UV）を返す。見つからなければ false</summary>
        public static bool TryGetInnerRange(Sprite sprite, float insetPixels, out float bottom, out float top)
        {
            bottom = 0f;
            top = 1f;
            Texture2D texture = LoadReadableTexture(sprite.texture);
            if (texture == null)
            {
                return false;
            }

            try
            {
                int width = texture.width;
                int height = texture.height;
                Color32[] pixels = texture.GetPixels32();
                // 元のファイルから読み直した画像は、読み込み設定の最大サイズで縮む前の大きさのことがある。
                // スプライトの範囲と縁の太さ（シェーダーは読み込み後の画素で数える）を、読んだ画像の大きさに合わせる
                float scale = (float)width / sprite.texture.width;
                Rect spriteRect = sprite.rect;
                var rect = new Rect(spriteRect.x * scale, spriteRect.y * scale, spriteRect.width * scale, spriteRect.height * scale);
                insetPixels *= scale;
                int step = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(rect.width, rect.height) / MaxScanSize));

                var offsets = new Vector2[Directions];
                for (int i = 0; i < Directions; i++)
                {
                    float angle = (i + 0.5f) * (Mathf.PI * 2f / Directions);
                    offsets[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * insetPixels;
                }

                float minY = float.MaxValue;
                float maxY = float.MinValue;
                for (int y = (int)rect.yMin; y < (int)rect.yMax; y += step)
                {
                    for (int x = (int)rect.xMin; x < (int)rect.xMax; x += step)
                    {
                        if (pixels[y * width + x].a < 128)
                        {
                            continue;
                        }
                        if (!IsInner(pixels, width, height, x + 0.5f, y + 0.5f, offsets, insetPixels))
                        {
                            continue;
                        }
                        minY = Mathf.Min(minY, y + 0.5f);
                        maxY = Mathf.Max(maxY, y + 0.5f);
                    }
                }
                if (minY > maxY)
                {
                    return false;
                }
                bottom = minY / height;
                top = maxY / height;
                return true;
            }
            finally
            {
                if (texture != sprite.texture)
                {
                    Object.DestroyImmediate(texture);
                }
            }
        }

        private static bool IsInner(Color32[] pixels, int width, int height, float x, float y, Vector2[] offsets, float inset)
        {
            if (inset <= 0f)
            {
                return true;
            }
            foreach (Vector2 offset in offsets)
            {
                if (SampleAlpha(pixels, width, height, x + offset.x, y + offset.y) < InnerThreshold
                    || SampleAlpha(pixels, width, height, x + offset.x * 0.5f, y + offset.y * 0.5f) < InnerThreshold)
                {
                    return false;
                }
            }
            return true;
        }

        // シェーダーと同じく、近くの 4 画素を混ぜた透明度（バイリニア）。画像の外は端の画素（Clamp）
        private static float SampleAlpha(Color32[] pixels, int width, int height, float x, float y)
        {
            float fx = x - 0.5f;
            float fy = y - 0.5f;
            int x0 = Mathf.FloorToInt(fx);
            int y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0;
            float ty = fy - y0;
            float a00 = GetAlpha(pixels, width, height, x0, y0);
            float a10 = GetAlpha(pixels, width, height, x0 + 1, y0);
            float a01 = GetAlpha(pixels, width, height, x0, y0 + 1);
            float a11 = GetAlpha(pixels, width, height, x0 + 1, y0 + 1);
            return Mathf.Lerp(Mathf.Lerp(a00, a10, tx), Mathf.Lerp(a01, a11, tx), ty);
        }

        private static float GetAlpha(Color32[] pixels, int width, int height, int x, int y)
        {
            x = Mathf.Clamp(x, 0, width - 1);
            y = Mathf.Clamp(y, 0, height - 1);
            return pixels[y * width + x].a / 255f;
        }

        // 読み込み設定で Read/Write がオフの画像は GetPixels できないので、元のファイルから読み直す
        private static Texture2D LoadReadableTexture(Texture2D texture)
        {
            if (texture == null)
            {
                return null;
            }
            if (texture.isReadable)
            {
                return texture;
            }
            string path = UnityEditor.AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }
            var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            // LoadImage が読めるのは PNG と JPG だけ。PSD などは Read/Write をオンにしてもらう
            if (!copy.LoadImage(File.ReadAllBytes(path)))
            {
                Object.DestroyImmediate(copy);
                Debug.LogWarning($"[{nameof(LiquidShapeAnalyzer)}] 画像を読めませんでした。PNG 以外なら、読み込み設定の Read/Write をオンにしてください: {path}");
                return null;
            }
            return copy;
        }
    }
}
#endif
