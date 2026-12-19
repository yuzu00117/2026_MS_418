// 音波の輪を、視界が開く演出と同じ六角形のパネルで描く UI 用シェーダー。
// 画面いっぱいの Image に使う。_WaveCenter から半径 _WaveRadius の所にある六角形が光り、内側へ向かって薄く尾を引く。
// 画面にぴったり重なる板に使い、位置は板の UV から求めるので、描き方や機種で上下が反転しない
Shader "Omata/UI/HexWave"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _WaveCenter ("輪の中心（画面のピクセル）", Vector) = (0, 0, 0, 0)
        _WaveRadius ("輪の半径（ピクセル）", Float) = 0
        _WaveWidth ("輪の尾の長さ（ピクセル）", Float) = 200
        _CellSize ("六角形の大きさ（ピクセル）", Float) = 56
        _WaveColor ("輪の色", Color) = (0.35, 0.95, 1, 1)
        _EdgeWidth ("光る縁の太さ（六角形の大きさに対する割合）", Range(0.01, 0.5)) = 0.14
        _FillAmount ("六角形の中の明るさ（縁に対する割合）", Range(0, 1)) = 0.25
        _Flicker ("パネルごとのチラつき", Range(0, 1)) = 0.35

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
        // 光として重ねたいので、下の色に足す
        Blend One One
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

            float4 _WaveCenter;
            float _WaveRadius;
            float _WaveWidth;
            float _CellSize;
            fixed4 _WaveColor;
            float _EdgeWidth;
            float _FillAmount;
            float _Flicker;

            // チラつきの模様が変わる速さ（1 秒あたり）
            static const float FlickerRate = 20.0;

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
                float cellSize = max(_CellSize, 1.0);
                float2 cellSpace = i.pixel / cellSize;
                float4 cell = GetHexCell(cellSpace);
                float2 cellCenterPixel = (cellSpace - cell.xy) * cellSize;

                // 輪の先がこの六角形をどれだけ過ぎたか（マイナスならまだ届いていない）
                float passed = _WaveRadius - length(cellCenterPixel - _WaveCenter.xy);
                // 先頭がいちばん明るく、過ぎた後ろへ向かって消えていく
                float head = smoothstep(-cellSize * 0.5, 0.0, passed);
                float tail = 1.0 - saturate(passed / max(_WaveWidth, 1.0));
                float intensity = head * tail * tail;

                // パネルごとに少しずつ明るさを揺らして、電子の光らしくする
                float flicker = HexHash(cell.zw + floor(_Time.y * FlickerRate));
                intensity *= 1.0 - _Flicker * flicker;

                float hexDistance = GetHexDistance(cell.xy);
                float outline = smoothstep(1.0 - _EdgeWidth, 1.0, hexDistance);
                float shape = lerp(_FillAmount, 1.0, outline);

                float amount = intensity * shape * _WaveColor.a * i.color.a;
                return fixed4(_WaveColor.rgb * amount, amount);
            }
            ENDCG
        }
    }
}
