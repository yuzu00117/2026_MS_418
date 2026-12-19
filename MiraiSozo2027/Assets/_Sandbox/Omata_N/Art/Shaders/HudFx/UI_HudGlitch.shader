// HUD にグリッチノイズをかける UI 用シェーダー。普段の UI の見た目（UI/Default と同じ）に、
// 横の帯ずれ・色ずれ（赤と青が左右に分かれる）・欠け・走査線のちらつきを足す。
// 強さとノイズの模様は、HudGlitchController がグローバルな値（_HudGlitchStrength / _HudGlitchSeed）で全部の画像にまとめて渡す
Shader "Omata/UI/HudGlitch"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _BandCount ("横の帯の数（画面の高さあたり）", Float) = 28
        _MaxShift ("帯がずれる最大の幅（画像の幅に対する割合）", Range(0, 0.5)) = 0.18
        _ColorSplit ("色ずれの幅（画像の幅に対する割合）", Range(0, 0.1)) = 0.025
        _DropoutAmount ("欠ける量", Range(0, 1)) = 0.3
        _NoiseColor ("帯に混ぜる色", Color) = (0.35, 0.95, 1, 1)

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
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }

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
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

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
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float _BandCount;
            float _MaxShift;
            float _ColorSplit;
            float _DropoutAmount;
            fixed4 _NoiseColor;

            // HudGlitchController が全部の画像にまとめて渡す値
            float _HudGlitchStrength;
            float _HudGlitchSeed;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.screenPos = ComputeScreenPos(o.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            fixed4 SampleSprite(float2 uv)
            {
                return tex2D(_MainTex, uv) + _TextureSampleAdd;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float strength = saturate(_HudGlitchStrength);
                float2 screenUv = i.screenPos.xy / i.screenPos.w;

                // 画面の横の帯ごとに、ずらすかどうかとずらす量を決める（画像をまたいでも同じ帯は同じようにずれる）
                float band = floor(screenUv.y * _BandCount);
                float bandRandom = Hash(float2(band, _HudGlitchSeed));
                float isBandShifted = step(1.0 - strength * 0.7, bandRandom);
                float shift = (Hash(float2(band, _HudGlitchSeed + 3.7)) - 0.5) * 2.0 * _MaxShift * strength * isBandShifted;

                float2 uv = i.texcoord + float2(shift, 0);
                float split = _ColorSplit * strength;
                fixed4 center = SampleSprite(uv);
                fixed4 red = SampleSprite(uv + float2(split, 0));
                fixed4 blue = SampleSprite(uv - float2(split, 0));

                fixed4 color;
                color.r = red.r;
                color.g = center.g;
                color.b = blue.b;
                color.a = max(center.a, max(red.a, blue.a));
                color *= i.color;

                // ずれた帯には、ときどき機械っぽい色を混ぜる
                float isTinted = isBandShifted * step(0.6, Hash(float2(band, _HudGlitchSeed + 9.1)));
                color.rgb = lerp(color.rgb, _NoiseColor.rgb, isTinted * 0.6 * strength);

                // 四角いかたまりで、ところどころ欠ける
                float block = Hash(floor(screenUv * float2(18.0, 10.0)) + _HudGlitchSeed);
                color.a *= 1.0 - step(1.0 - strength * _DropoutAmount, block);

                // 細かい走査線のちらつき
                float scanNoise = Hash(float2(floor(screenUv.y * _ScreenParams.y * 0.5), _HudGlitchSeed + 1.3));
                color.rgb += (scanNoise - 0.5) * 0.35 * strength;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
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
