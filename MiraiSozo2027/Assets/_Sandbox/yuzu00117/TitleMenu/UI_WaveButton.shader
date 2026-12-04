Shader "MS/UI/WaveButton"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorLeft ("Color Left", Color) = (0.0784314, 0.1019608, 0.2901961, 1)
        _ColorRight ("Color Right", Color) = (0.2901961, 0.1215686, 0.4313726, 1)
        _LineColor ("Line Color", Color) = (0.3098039, 0.9098039, 1, 1)
        _LineCount ("Line Count", Range(0, 12)) = 6
        _LineWidth ("Line Width", Range(0.001, 0.1)) = 0.008
        _GlowWidth ("Glow Width", Range(0.001, 0.3)) = 0.04
        _GlowStrength ("Glow Strength", Range(0, 2)) = 0.6
        _Amplitude ("Amplitude", Range(0, 0.5)) = 0.12
        _Frequency ("Frequency", Range(0.1, 5)) = 1.2
        _Speed ("Speed", Range(-5, 5)) = 0.6
        _PhaseStep ("Phase Step", Range(0, 3)) = 0.6
        _Spread ("Spread", Range(0, 0.2)) = 0.035
        _EdgeFade ("Edge Fade", Range(0, 0.5)) = 0.15
        _BgEdgeFade ("Background Edge Fade", Range(0, 0.5)) = 0.2
        _Randomness ("Randomness", Range(0, 1)) = 0.7
        _Seed ("Seed", Float) = 0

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
            #pragma target 2.0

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
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            fixed4 _ColorLeft;
            fixed4 _ColorRight;
            fixed4 _LineColor;
            float _LineCount;
            float _LineWidth;
            float _GlowWidth;
            float _GlowStrength;
            float _Amplitude;
            float _Frequency;
            float _Speed;
            float _PhaseStep;
            float _Spread;
            float _EdgeFade;
            float _BgEdgeFade;
            float _Randomness;
            float _Seed;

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

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 uv = IN.texcoord;

                float3 background = lerp(_ColorLeft.rgb, _ColorRight.rgb, uv.x);
                float backgroundAlpha = lerp(_ColorLeft.a, _ColorRight.a, uv.x);

                float edgeWidth = max(_EdgeFade, 1e-4);
                float edge = smoothstep(0.0, edgeWidth, uv.x) * smoothstep(0.0, edgeWidth, 1.0 - uv.x);

                float bgEdgeWidth = max(_BgEdgeFade, 1e-4);
                float bgEdge = smoothstep(0.0, bgEdgeWidth, uv.x) * smoothstep(0.0, bgEdgeWidth, 1.0 - uv.x);

                int lineCount = (int)round(_LineCount);
                float R = _Randomness;
                float t = _Time.y;
                float3 lineAccum = 0.0;
                for (int i = 0; i < 12; i++)
                {
                    if (i >= lineCount) break;

                    float h1 = frac(sin((i + 1) * 12.9898 + 1 * 78.233 + _Seed) * 43758.5453);
                    float h2 = frac(sin((i + 1) * 12.9898 + 2 * 78.233 + _Seed) * 43758.5453);
                    float h3 = frac(sin((i + 1) * 12.9898 + 3 * 78.233 + _Seed) * 43758.5453);
                    float h4 = frac(sin((i + 1) * 12.9898 + 4 * 78.233 + _Seed) * 43758.5453);
                    float h5 = frac(sin((i + 1) * 12.9898 + 5 * 78.233 + _Seed) * 43758.5453);
                    float h6 = frac(sin((i + 1) * 12.9898 + 6 * 78.233 + _Seed) * 43758.5453);

                    float freq = _Frequency * (1.0 + R * (h1 - 0.5) * 1.2);
                    float speed = _Speed * (1.0 + R * (h2 - 0.5) * 1.5);
                    float phase = i * _PhaseStep + R * h3 * 6.2832;
                    float amplitude = _Amplitude * lerp(1.0, 0.5 + h4, R);
                    float offset = (i - (lineCount - 1) * 0.5) * _Spread + R * (h5 - 0.5) * 0.25;

                    float y = 0.5 + offset
                        + amplitude * sin(uv.x * freq * 6.2832 + t * speed + phase)
                        + amplitude * 0.5 * R * sin(uv.x * freq * 2.37 * 6.2832 - t * speed * 1.3 + h6 * 6.2832);

                    float d = abs(uv.y - y);
                    float core = 1.0 - smoothstep(0.0, _LineWidth, d);
                    float glow = exp(-d / max(_GlowWidth, 1e-4)) * _GlowStrength;

                    lineAccum += _LineColor.rgb * (core + glow) * lerp(1.0, 0.5 + 0.5 * h6, R);
                }
                lineAccum *= edge;

                float lineLum = max(lineAccum.r, max(lineAccum.g, lineAccum.b));
                float finalAlpha = saturate(backgroundAlpha + lineLum) * bgEdge;

                float3 rgb = background + lineAccum;
                half4 color = half4(rgb, finalAlpha);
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
