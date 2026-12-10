// 透明な対象が「そこに何かある」と分かるように出す、ヒントの見え方。
// パスの順番はEchoHiddenHintModeの並び（完全な透明を除く）と同じにする。
Shader "Hidden/Echo/HiddenHint"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    float4 _EchoHintColor;
    // x: 強さ（0～1）、y: 模様の細かさ、z: 模様の動く速さ、w: 虹色の強さ（陽炎だけ）
    float4 _EchoHintParams;
    // 透明な物まで描き終えた画面のコピー。陽炎だけが使う。
    TEXTURE2D_X(_EchoHintSceneColor);
    SAMPLER(sampler_EchoHintSceneColor);

    struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; };

    Varyings Vert(Attributes input)
    {
        UNITY_SETUP_INSTANCE_ID(input);
        Varyings output;
        output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
        output.positionCS = TransformWorldToHClip(output.positionWS);
        output.normalWS = TransformObjectToWorldNormal(input.normalOS);
        return output;
    }

    float Hash(float3 p)
    {
        p = frac(p * 0.3183099 + 0.1);
        p *= 17.0;
        return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
    }

    float ValueNoise(float3 p)
    {
        float3 cell = floor(p);
        float3 f = frac(p);
        f = f * f * (3 - 2 * f);
        return lerp(
            lerp(lerp(Hash(cell), Hash(cell + float3(1, 0, 0)), f.x), lerp(Hash(cell + float3(0, 1, 0)), Hash(cell + float3(1, 1, 0)), f.x), f.y),
            lerp(lerp(Hash(cell + float3(0, 0, 1)), Hash(cell + float3(1, 0, 1)), f.x), lerp(Hash(cell + float3(0, 1, 1)), Hash(cell + float3(1, 1, 1)), f.x), f.y),
            f.z);
    }

    // 視線と面が平行に近いほど1。ふちほど強くして、物の形が分かるようにする。
    float Fresnel(Varyings input, float power)
    {
        float3 normal = normalize(input.normalWS);
        float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
        return pow(1 - saturate(abs(dot(normal, view))), power);
    }
    // 色相（0～1）から、あざやかな色を作る。
    float3 HueToRgb(float hue)
    {
        return saturate(abs(frac(hue + float3(0, 2.0 / 3, 1.0 / 3)) * 6 - 3) - 1);
    }

    half3 SampleScene(float2 uv)
    {
        // 画面の外を読むと端の色が伸びるため、画面の中に収める。
        return SAMPLE_TEXTURE2D_X(_EchoHintSceneColor, sampler_EchoHintSceneColor, saturate(uv)).rgb;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        ZWrite Off ZTest LEqual Cull Back

        // 陽炎：後ろの景色を、物の形にゆらゆらゆがめて描く。光学迷彩のように、ゆがみの向きに虹色ににじませる。
        Pass
        {
            Name "HeatHaze"
            Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(Varyings input):SV_Target
            {
                float time = _Time.y * _EchoHintParams.z;
                // 陽炎らしく、模様を上へ流す。
                float3 position = input.positionWS * (_EchoHintParams.y * 3) + float3(0, -time, 0);
                float2 wobble = float2(ValueNoise(position), ValueNoise(position + 17.3)) - 0.5;
                float rim = Fresnel(input, 2);
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 offset = wobble * _EchoHintParams.x * 0.04 * (0.5 + rim);
                float rainbow = _EchoHintParams.w;
                // レンズで色が分かれるように、赤・緑・青をずらす量を変えて読む。
                // ゆがみが小さい所でもにじみが見えるよう、ふちでは少しずらす量を足す。
                float2 spread = (offset + normalize(wobble + 1e-4) * rim * _EchoHintParams.x * 0.006) * rainbow * 1.5;
                half3 color;
                color.r = SampleScene(uv + offset + spread).r;
                color.g = SampleScene(uv + offset).g;
                color.b = SampleScene(uv + offset - spread).b;
                // シャボン玉の膜のように、ふちに場所と時間で色相が流れる虹色をうっすら乗せる。
                float hue = frac(rim * 1.5 + ValueNoise(position * 0.5) * 0.8 + _Time.y * _EchoHintParams.z * 0.1);
                color += HueToRgb(hue) * rim * rainbow * _EchoHintParams.x * 0.35;
                color = lerp(color, _EchoHintColor.rgb, _EchoHintColor.a * rim * _EchoHintParams.x * 0.5);
                return half4(color, 1);
            }
            ENDHLSL
        }

        // 輪郭のほのかな光：ふちだけをうっすら光らせ、ゆっくり明滅させる。
        Pass
        {
            Name "RimGlow"
            Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(Varyings input):SV_Target
            {
                // 細かいほど光るふちを細くする。
                float rim = Fresnel(input, 1 + 4 * _EchoHintParams.y);
                float pulse = 0.75 + 0.25 * sin(_Time.y * _EchoHintParams.z * 3);
                return half4(_EchoHintColor.rgb, saturate(rim * _EchoHintColor.a * _EchoHintParams.x * 2 * pulse));
            }
            ENDHLSL
        }

        // ノイズのちらつき：画面の細かい点を、ときどき入れ替えながら光らせる。
        Pass
        {
            Name "Shimmer"
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(Varyings input):SV_Target
            {
                float cellSize = max(1, 6 / _EchoHintParams.y);
                float2 cell = floor(input.positionCS.xy / cellSize);
                float frame = floor(_Time.y * _EchoHintParams.z * 8);
                float random = Hash(float3(cell, frame));
                // ふちほど点を多くして、物の形が浮かぶようにする。
                float density = _EchoHintParams.x * (0.15 + 0.6 * Fresnel(input, 1.5));
                return half4(_EchoHintColor.rgb, random < density ? _EchoHintColor.a : 0);
            }
            ENDHLSL
        }
    }
}
