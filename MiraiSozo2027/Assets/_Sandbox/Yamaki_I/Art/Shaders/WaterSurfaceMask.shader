// 海面を隠すための見えない板
// 色は何も描かず、奥行きだけを書き込む。
// 不透明な物（壁や床）を描いたあと、海（Transparent）を描く前に描くので、
// この板より奥にある海面だけが描かれなくなる。階段の中など、海面を見せたくない所に置く。
Shader "Aura/Yamaki/WaterSurfaceMask"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Transparent-1" }

        Pass
        {
            Name "WaterSurfaceMask"
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
