// ダメージを受けた瞬間に、ゲーム画面（カメラの映像）にかけるグリッチ。ScreenGlitchPass が画面全体に描く。
// 横の帯ずれ・色ずれ・ブロックノイズで、カメラに強い衝撃が来たように見せる
Shader "Hidden/Omata/ScreenGlitch"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "ScreenGlitch"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _ScreenGlitchStrength;
            float _ScreenGlitchSeed;

            // 帯の数・ずれの幅などの見た目の決まり。強さ 1 のときの値
            static const float BandCount = 36.0;
            static const float MaxShift = 0.06;
            static const float ColorSplit = 0.012;
            static const float2 BlockCount = float2(24.0, 14.0);

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            half4 SampleScreen(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float strength = saturate(_ScreenGlitchStrength);
                float2 uv = input.texcoord;

                // 横の帯ごとにずらす
                float band = floor(uv.y * BandCount);
                float isBandShifted = step(1.0 - strength * 0.6, Hash(float2(band, _ScreenGlitchSeed)));
                float shift = (Hash(float2(band, _ScreenGlitchSeed + 3.7)) - 0.5) * 2.0 * MaxShift * strength * isBandShifted;

                // 四角いかたまりで、さらに大きくずらす
                float2 block = floor(uv * BlockCount);
                float isBlockShifted = step(1.0 - strength * 0.15, Hash(block + _ScreenGlitchSeed));
                shift += (Hash(block + _ScreenGlitchSeed + 5.3) - 0.5) * 0.2 * strength * isBlockShifted;

                float2 shiftedUv = uv + float2(shift, 0);
                float split = ColorSplit * strength;
                half3 color;
                color.r = SampleScreen(shiftedUv + float2(split, 0)).r;
                color.g = SampleScreen(shiftedUv).g;
                color.b = SampleScreen(shiftedUv - float2(split, 0)).b;

                // ずれたかたまりは色を反転させ、信号が乱れた感じを出す
                color = lerp(color, 1.0 - color, isBlockShifted * 0.8);

                // 走査線のちらつき
                float scanNoise = Hash(float2(floor(uv.y * _ScreenParams.y * 0.5), _ScreenGlitchSeed + 1.3));
                color += (scanNoise - 0.5) * 0.2 * strength;

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
