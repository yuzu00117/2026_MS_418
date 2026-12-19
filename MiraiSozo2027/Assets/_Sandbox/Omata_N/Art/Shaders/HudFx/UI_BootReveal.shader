// シーン開始の演出で、真っ暗な画面を「六角形のパネルが中央から外へ順に開いていく」ように開ける UI 用シェーダー。
// 画面いっぱいの Image に使う。_Progress を 0 → 1 にすると、中央から外へ視界が開く（開く瞬間のパネルの縁が光る）
Shader "Omata/UI/BootReveal"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Progress ("開き具合（0 で真っ暗、1 で全部開く）", Range(0, 1)) = 0
        _CellSize ("六角形の大きさ（ピクセル）", Float) = 56
        _EdgeColor ("開くときに光る縁の色", Color) = (0.35, 0.95, 1, 1)
        _EdgeWidth ("光る縁の太さ（六角形の大きさに対する割合）", Range(0.01, 0.5)) = 0.12
        _OpenSpread ("中央と端で開く時間のずれ（大きいほど波のように順に開く）", Range(0.1, 2)) = 1
        _CellOpenTime ("1 枚のパネルが開ききるまでの長さ（開き具合の単位）", Range(0.02, 1)) = 0.18
        _Randomness ("開く順番のばらつき", Range(0, 0.5)) = 0.12

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        // 黒の部分は濃さで隠し、光る縁は上に足すので、色に濃さを掛けた状態（事前乗算）で重ねる
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"
            #include "HudFxHex.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 pixel : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float _Progress;
            float _CellSize;
            fixed4 _EdgeColor;
            float _EdgeWidth;
            float _OpenSpread;
            float _CellOpenTime;
            float _Randomness;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                // この板は画面にぴったり重なるように置くので、UV（左下 0、右上 1）に画面の大きさを掛ければ画面のピクセルになる。
                // 描き方や機種で上下が反転しない UV を使い、音波の輪と視界の板で六角形の並びと位置をそろえる
                o.pixel = v.texcoord * _ScreenParams.xy;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 cellSpace = i.pixel / max(_CellSize, 1.0);
                float4 cell = GetHexCell(cellSpace);

                // 六角形の中心が画面の中央からどれだけ離れているか（画面の角で 1）
                float2 cellCenterPixel = (cellSpace - cell.xy) * _CellSize;
                float2 halfScreen = _ScreenParams.xy * 0.5;
                float distanceFromCenter = length(cellCenterPixel - halfScreen) / length(halfScreen);

                // 中央に近い六角形から順に、少しずつばらつかせて開く
                float openStart = distanceFromCenter * _OpenSpread + HexHash(cell.zw) * _Randomness;
                float totalLength = _OpenSpread + _Randomness + _CellOpenTime;
                float openAmount = saturate((_Progress * totalLength - openStart) / _CellOpenTime);

                // 六角形の中心から穴が広がって開く
                float hexDistance = GetHexDistance(cell.xy);
                float holeEdge = openAmount * 1.05;
                float isOutsideHole = smoothstep(holeEdge - 0.04, holeEdge, hexDistance);
                float darkness = openAmount >= 1.0 ? 0.0 : isOutsideHole;

                // 開いている途中の六角形は、穴の縁と六角形の輪郭が光る
                float isOpening = step(0.001, openAmount) * (1.0 - step(1.0, openAmount));
                float holeGlow = (1.0 - smoothstep(0.0, _EdgeWidth, abs(hexDistance - holeEdge))) * isOpening;
                float outlineGlow = smoothstep(1.0 - _EdgeWidth, 1.0, hexDistance) * isOpening * (1.0 - openAmount);
                float glow = saturate(holeGlow + outlineGlow);

                float alpha = saturate(darkness + glow * _EdgeColor.a);
                float3 color = _EdgeColor.rgb * glow * _EdgeColor.a;
                return fixed4(color, alpha) * i.color.a;
            }
            ENDCG
        }
    }
}
