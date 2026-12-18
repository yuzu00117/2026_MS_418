// UI の画像（Image）を、横から見た容器として描き、中に液体を入れるシェーダー（HP のフラスコなど）
// ・画像の形の外側「縁の太さ」ピクセルは、液体を入れずに「縁の色」で描く（容器のガラスの縁）
// ・その内側は、「水位」まで「液体の色」、それより上は「空の部分の色」で描く
// ・液体の表面は、横位置と時間で揺れる 2 つの波を重ねて波立たせる。「揺れの強さ（追加）」はスクリプトから入れ、被弾したときなどに大きく揺らす
// 画像は 1 色（白）で形だけを描いた物を想定する。形は画像の透明度から読むので、丸以外の形にも使える
// スプライトアトラスに入れた画像では、UV が画像の一部になるので「水位の下端・上端」を合わせ直す必要がある
Shader "MS/UI/LiquidFill"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        [Header(Frame)]
        _FrameColor ("縁の色", Color) = (1, 1, 1, 1)
        _Inset ("縁の太さ（画像のピクセル）", Range(0, 64)) = 10
        _EmptyColor ("空の部分の色", Color) = (1, 1, 1, 0.12)

        [Header(Liquid)]
        _LiquidColor ("液体の色", Color) = (0.25, 0.85, 0.75, 1)
        _SurfaceColor ("液体の表面の色", Color) = (0.75, 1, 0.95, 1)
        _SurfaceWidth ("液体の表面の太さ（UV）", Range(0, 0.1)) = 0.025
        _Fill ("水位（0〜1）", Range(0, 1)) = 1
        _FillBottom ("水位 0 の高さ（UV）", Range(0, 1)) = 0.06
        _FillTop ("水位 1 の高さ（UV）", Range(0, 1)) = 0.7

        [Header(Wave)]
        _WaveAmplitude ("波の高さ（UV）", Range(0, 0.1)) = 0.012
        _WaveFrequency ("波の数（横幅あたり）", Range(0, 8)) = 1.5
        _WaveSpeed ("波の速さ", Range(0, 10)) = 2.5
        [HideInInspector] _WaveTime ("波の進み（スクリプトから入れる。負なら使わない）", Float) = -1
        _Slosh ("揺れの強さ（追加。スクリプトから入れる）", Range(0, 0.2)) = 0
        _EdgeCalmRange ("満タン・空の近くで波を静める範囲（水位。0 なら静めない）", Range(0, 0.5)) = 0.08

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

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
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
        CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // 液体の境目をなめらかにするのに fwidth を使うため 3.0
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;

            fixed4 _FrameColor;
            float _Inset;
            fixed4 _EmptyColor;
            fixed4 _LiquidColor;
            fixed4 _SurfaceColor;
            float _SurfaceWidth;
            float _Fill;
            float _FillBottom;
            float _FillTop;
            float _WaveAmplitude;
            float _WaveFrequency;
            float _WaveSpeed;
            float _WaveTime;
            float _Slosh;
            float _EdgeCalmRange;

            // 縁の太さを調べる向きの数。多いほど形に沿うが、1 ピクセルあたりの読み込みが増える
            #define INSET_DIRECTIONS 16

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color;
                return OUT;
            }

            float SampleShape(float2 uv)
            {
                return tex2Dlod(_MainTex, float4(uv, 0, 0)).a;
            }

            // 「縁の太さ」だけ内側に入った所か（0〜1）。周りの「縁の太さ」の距離に、形の外（透明）が 1 つでもあれば縁とみなす
            // 細い所を見落とさないよう、半分の距離でも調べる
            float InnerMask(float2 uv)
            {
                if (_Inset <= 0.0)
                {
                    return 1.0;
                }
                float minAlpha = 1.0;
                [unroll]
                for (int i = 0; i < INSET_DIRECTIONS; i++)
                {
                    float angle = (i + 0.5) * (6.2831853 / INSET_DIRECTIONS);
                    float2 offset = float2(cos(angle), sin(angle)) * _Inset * _MainTex_TexelSize.xy;
                    minAlpha = min(minAlpha, SampleShape(uv + offset));
                    minAlpha = min(minAlpha, SampleShape(uv + offset * 0.5));
                }
                return smoothstep(0.35, 0.65, minAlpha);
            }

            // 横位置 x での液体の表面の高さ（UV）。水位が 0 なら液体は無い
            float SurfaceHeight(float x)
            {
                float baseHeight = lerp(_FillBottom, _FillTop, saturate(_Fill));
                // 満タン・空の近くでは波を小さくする（満タンなのに波の谷で上に隙間が見えないように）
                float edgeCalm = _EdgeCalmRange > 0.0 ? saturate(min(_Fill, 1.0 - _Fill) / _EdgeCalmRange) : 1.0;
                float amplitude = (_WaveAmplitude + _Slosh) * edgeCalm;
                // スクリプトが速さを途中で変えるときは、進みを足し上げた値をもらう（時間×速さだと、速さを変えた瞬間に波が飛ぶため）
                float t = _WaveTime >= 0.0 ? _WaveTime : _Time.y * _WaveSpeed;
                float phase = x * _WaveFrequency * 6.2831853;
                // 速さと細かさの違う 2 つの波を重ねて、同じ形が繰り返して見えないようにする
                float wave = sin(phase + t) * 0.6 + sin(phase * 1.7 - t * 1.3 + 1.3) * 0.4;
                float height = baseHeight + wave * amplitude;
                return _Fill <= 0.0001 ? -1.0 : height;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 uv = IN.texcoord;
                fixed4 shape = tex2D(_MainTex, uv) + _TextureSampleAdd;

                float inner = InnerMask(uv);

                float surface = SurfaceHeight(uv.x);
                float depth = surface - uv.y;                 // 表面からどれだけ下か（UV）。負なら液体より上
                float aa = max(fwidth(uv.y), 1e-5);           // 1 ピクセル分の幅で境目をなめらかにする
                float liquid = smoothstep(-aa, aa, depth);
                float surfaceLine = liquid * (1.0 - smoothstep(_SurfaceWidth - aa, _SurfaceWidth + aa, depth));

                fixed4 liquidColor = lerp(_LiquidColor, _SurfaceColor, surfaceLine);
                fixed4 interior = lerp(_EmptyColor, liquidColor, liquid);
                fixed4 color = lerp(_FrameColor, interior, inner);

                // 形は画像の透明度で切り抜き、Image の Color（頂点色）を全体に掛ける
                color.a *= shape.a;
                color *= IN.color;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
        ENDCG
        }
    }
}
