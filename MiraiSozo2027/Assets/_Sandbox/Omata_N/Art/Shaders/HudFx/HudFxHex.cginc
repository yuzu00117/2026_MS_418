// HUD の演出で使う、六角形を敷き詰めた模様の共通の計算。
// 視界が開く演出と音波の輪で同じ並び方の六角形を使い、見た目をそろえるために 1 か所にまとめる
#ifndef HUD_FX_HEX_INCLUDED
#define HUD_FX_HEX_INCLUDED

// 六角形を並べたときの、となりの六角形の中心までの間隔（縦は √3 倍）
static const float2 HexStep = float2(1.0, 1.7320508);

float HexHash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

// p が入っている六角形の、中心からの位置（xy）と、六角形の番号（zw）
float4 GetHexCell(float2 p)
{
    float4 center = floor(float4(p, p - float2(0.5, 1.0)) / HexStep.xyxy) + 0.5;
    float4 local = float4(p - center.xy * HexStep, p - (center.zw + 0.5) * HexStep);
    return dot(local.xy, local.xy) < dot(local.zw, local.zw)
        ? float4(local.xy, center.xy)
        : float4(local.zw, center.zw + 0.5);
}

// 六角形の中心が 0、辺が 1 になる距離
float GetHexDistance(float2 local)
{
    local = abs(local);
    return max(dot(local, HexStep * 0.5), local.x) * 2.0;
}

#endif
