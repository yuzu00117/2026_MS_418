// 念力の強調表示（輪郭線＋全体の薄い塗りつぶし）。
// エコーの輪郭線と同じく、まず対象の形を画面サイズの画像（マスク）に描き、
// その画像のフチを輪郭線、内側を塗りつぶしとして画面に重ねる。対象のマテリアルには触れない。
// Resources に置き、Renderer の設定を変えなくてもビルドに含まれるようにしている。
Shader "Hidden/Aura/PhononkinesisHighlight"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }

        // 0: マスク。R = 対象ごとの番号、G = 状態の番号（どちらも 1～255 / 255。0 は何も無い）、
        //    B = うねうねした模様の濃さ（0～1）、A = 物のフチから中心までの距離（ピクセル）。
        //    対象どうしが重なったら手前を残すため、マスク専用の深度で比べる。
        Pass
        {
            Name "Mask"
            Cull Back ZWrite On ZTest LEqual Blend Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 _KinesisHighlightId;    // x: 対象の番号, y: 状態の番号（どちらも /255 済み）, z: フチから中心までの距離（ピクセル）
            float _KinesisHighlightOcclusion; // 1 のとき、手前の壁に隠れた部分は描かない
            float4 _KinesisHighlightPattern;  // x: 模様を出すか, y: 細かさ（1 メートルあたりの数）, z: 動く速さ, w: 線の太さ

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i + float3(0, 0, 0)), Hash(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float4 _KinesisHighlightPattern2; // x: 太さのばらつき, y: 濃さのばらつき, z: 波っぽさ, w: 線のぼかし幅（ピクセル）

            // 雑音の等高線を細い線として取り出し、うねうねした模様にする。
            // 物の中心からの位置で計算するので、物を動かしても模様が一緒に付いていく。
            float WavyPattern(float3 positionWS, float3 origin)
            {
                float time = _Time.y * _KinesisHighlightPattern.z;
                float wave = _KinesisHighlightPattern2.z;
                float3 p = (positionWS - origin) * _KinesisHighlightPattern.y;

                // 波っぽさ：横に引き伸ばして線を横向きに流れやすくし、上下に正弦波でうねらせて、横へ流す。
                float3 q = p * lerp(float3(1, 1, 1), float3(0.55, 1.6, 0.55), wave);
                q.y += (sin(p.x * 1.7 + time * 2.0) + sin(p.z * 1.3 - time * 1.6) * 0.8 + sin((p.x + p.z) * 0.9 + time * 1.1) * 0.6) * 0.3 * wave;
                q.xz -= time * 0.6 * wave;

                // 位置を雑音で少しずらしてから測ると、線が単調にならずに曲がりくねる。
                float3 warp = float3(ValueNoise(q + float3(0, time, 0)), ValueNoise(q + float3(5.2, 1.3, time)), ValueNoise(q + float3(time, 7.1, 2.7)));
                float n = ValueNoise(q + warp * 1.5 + float3(0, 0, time * 0.5)) * 0.65
                        + ValueNoise(q * 2.03 + warp - float3(time * 0.3, 0, 0)) * 0.35;
                // 0.5 付近を線にする。画面上で太さがそろうよう、変化の速さ（fwidth）で割る。
                float d = abs(n - 0.5) / max(fwidth(n), 1e-4);

                // 線に沿ってゆっくり変わる別の雑音で、場所ごとに太さと濃さをばらつかせる。
                // （細くかすれる所、太く濃い所、ほとんど消える所が混ざる）
                float thicknessNoise = ValueNoise(p * 0.8 + float3(11.3, 4.1, 7.7) + time * 0.25);
                float intensityNoise = ValueNoise(p * 1.1 + float3(23.7, 9.2, 1.9) - time * 0.3);
                float thickness = _KinesisHighlightPattern.w * lerp(1, thicknessNoise * 2, _KinesisHighlightPattern2.x);
                float intensity = lerp(1, smoothstep(0.15, 0.85, intensityNoise), _KinesisHighlightPattern2.y);
                float halfWidth = thickness * 0.5;
                // 線の芯はくっきり、その外側は線から離れるほどなめらかに薄くする（ぼかし幅 0 で芯だけ）。
                float core = 1 - smoothstep(halfWidth, halfWidth + 1, d);
                float glowWidth = max(_KinesisHighlightPattern2.w, 1e-4);
                float glow = 1 - saturate((d - halfWidth) / glowWidth);
                glow *= glow * 0.6;
                return max(core, glow) * intensity;
            }

            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 originWS:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.originWS = TransformObjectToWorld(float3(0, 0, 0));
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }
            half4 Frag(Varyings input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_KinesisHighlightOcclusion > 0.5)
                {
                    // カメラの深度画像と比べ、壁などの奥にある部分を捨てる。
                    // 正射影のカメラでも使えるよう、ワールド位置から視点からの距離に直して比べる（エコーと同じ方法）。
                    float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                    float raw = SampleSceneDepth(uv);
                    #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                    #endif
                    float3 sceneWS = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                    float sceneEye = -TransformWorldToView(sceneWS).z;
                    float ourEye = -TransformWorldToView(input.positionWS).z;
                    // 自分自身の表面と深度がほぼ同じでもちらつかないよう、少し余裕を持たせる。
                    if (ourEye > sceneEye * 1.002 + 0.02) discard;
                }
                float pattern = _KinesisHighlightPattern.x > 0.5 ? WavyPattern(input.positionWS, input.originWS) : 0;
                return half4(_KinesisHighlightId.x, _KinesisHighlightId.y, pattern, _KinesisHighlightId.z);
            }
            ENDHLSL
        }

        // 1: マスクを読み、フチを輪郭線、内側を塗りつぶしとして画面に重ねる（事前乗算アルファ）。
        Pass
        {
            Name "Composite"
            ZWrite Off ZTest Always Cull Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _KinesisHighlightColors[4]; // 状態の番号ごとの色（0 は使わない）
            float4 _KinesisHighlightParams;    // x: 輪郭の太さ（中心までの割合）, y: 塗りの濃さ, zw: 1 / 画面サイズ
            float4 _KinesisHighlightParams2;   // x: グラデーションの幅（中心までの割合、0 で無し）, y: 模様の濃さ, z: 輪郭の最小の太さ（ピクセル）
            static const int RingSamples = 16;
            static const int GradientSteps = 8;
            static const int RefineSteps = 3;

            // 半径 radius（ピクセル）の円周上に、別の対象か何も無い所があるか。
            bool IsEdgeWithin(float2 uv, float id, float radius)
            {
                bool found = false;
                [unroll] for (int i = 0; i < RingSamples; i++)
                {
                    float angle = i * 6.2831853 / RingSamples;
                    float2 offset = float2(cos(angle), sin(angle)) * radius * _KinesisHighlightParams.zw;
                    float other = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv + offset, 0).r;
                    found = found || abs(other - id) > 0.5 / 255;
                }
                return found;
            }

            half4 Frag(Varyings input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 center = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, input.texcoord, 0);
                [branch] if (center.x <= 0) return 0;
                // 幅は「フチから物の中心までの距離」に対する割合で決める。物が大きく映るほど太くなる。
                float toCenter = max(center.a, 1);
                float outlineWidth = clamp(_KinesisHighlightParams.x * toCenter, _KinesisHighlightParams2.z, toCenter);
                float fill = _KinesisHighlightParams.y;
                float gradientWidth = min(_KinesisHighlightParams2.x * toCenter, max(toCenter - outlineWidth, 0));

                // 周りに別の対象か何も無い所があれば、そこはフチ（エコーの輪郭線と同じく内側に描く）。
                float strength;
                if (IsEdgeWithin(input.texcoord, center.x, outlineWidth))
                {
                    strength = 1;
                }
                else
                {
                    // フチからの距離を、輪を少しずつ広げて調べる。近いほど輪郭線に近い濃さにする。
                    float depth = 1;
                    [branch] if (gradientWidth > 0.5)
                    {
                        float inside = outlineWidth;  // ここまではフチが無いと分かっている半径
                        float outside = -1;           // ここではフチが見つかった半径
                        [loop] for (int s = 1; s <= GradientSteps; s++)
                        {
                            float radius = outlineWidth + gradientWidth * s / GradientSteps;
                            if (IsEdgeWithin(input.texcoord, center.x, radius)) { outside = radius; break; }
                            inside = radius;
                        }
                        [branch] if (outside > 0)
                        {
                            // 大きな物では 1 段の幅が広いので、間を半分ずつに分けて段差が出ないようにする。
                            [loop] for (int r = 0; r < RefineSteps; r++)
                            {
                                float middle = (inside + outside) * 0.5;
                                if (IsEdgeWithin(input.texcoord, center.x, middle)) outside = middle;
                                else inside = middle;
                            }
                            depth = saturate(((inside + outside) * 0.5 - outlineWidth) / gradientWidth);
                        }
                    }
                    strength = lerp(1, fill, smoothstep(0, 1, depth));
                }

                int state = clamp((int)round(center.y * 255), 1, 3);
                float4 color = _KinesisHighlightColors[state];
                // 模様の線は、塗りの上に足して濃くする。
                strength = saturate(strength + center.z * _KinesisHighlightParams2.y);
                float alpha = color.a * strength;
                return half4(color.rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
