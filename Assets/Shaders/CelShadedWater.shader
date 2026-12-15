Shader "Custom/CelShadedWater"
{
    Properties
    {
        _ShallowColor("Shallow Water Color", Color) = (0.14, 0.78, 0.88, 0.82)
        _DeepColor("Deep Water Color", Color) = (0.04, 0.34, 0.66, 0.94)
        _DepthMaxDistance("Depth Max Distance", Range(0.5, 15.0)) = 4.5

        [Header(Stylized Animated Shoreline Foam)]
        _FoamColor("Foam Color", Color) = (0.96, 0.99, 1.0, 1.0)
        _FoamDistance("Foam Edge Width", Range(0.1, 3.0)) = 1.15
        _FoamSpeed("Foam Wave Speed", Range(0.1, 4.0)) = 1.35
        _FoamNoiseScale("Foam Noise Scale", Range(0.1, 2.0)) = 0.45

        [Header(Surface Waves)]
        _WaveSpeed("Wave Speed", Range(0.1, 3.0)) = 0.85
        _WaveScale("Wave Scale", Range(0.05, 1.0)) = 0.18
        _WaveHeight("Vertex Wave Height", Range(0.0, 0.25)) = 0.06
        _SparkleStrength("Cel Sparkle Strength", Range(0.0, 1.0)) = 0.30
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half _DepthMaxDistance;
                half4 _FoamColor;
                half _FoamDistance;
                half _FoamSpeed;
                half _FoamNoiseScale;
                half _WaveSpeed;
                half _WaveScale;
                half _WaveHeight;
                half _SparkleStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos  : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fogFactor    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Fast mobile-friendly 2D value noise for stylized foam & ripples
            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float camDist = distance(posWS, _WorldSpaceCameraPos);
                float nearFade = 1.0 - saturate((camDist - 90.0) / 160.0);
                float wave = sin(posWS.x * 0.45 + _Time.y * _WaveSpeed * 1.4)
                           * cos(posWS.z * 0.35 + _Time.y * _WaveSpeed);
                posWS.y += wave * _WaveHeight * nearFade;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 0.0001);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfaceEyeDepth = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                float depthDiff = clamp(sceneEyeDepth - surfaceEyeDepth, 0.0, 50.0);

                // Quantized 2-step cel water gradient (shallow turquoise -> mid -> deep ocean blue)
                half depth01 = saturate(depthDiff / max(_DepthMaxDistance, 0.01));
                half steppedDepth = smoothstep(0.18h, 0.25h, depth01) * 0.5h + smoothstep(0.55h, 0.65h, depth01) * 0.5h;
                half4 waterCol = lerp(_ShallowColor, _DeepColor, steppedDepth);

                // Animated stylized surface ripple bands (faded softly at far ocean distances to avoid aliasing)
                float camDist = distance(IN.positionWS, _WorldSpaceCameraPos);
                float detailFade = 1.0 - saturate((camDist - 85.0) / 180.0);
                float t = _Time.y;
                float2 uvA = IN.positionWS.xz * _WaveScale + float2(t * 0.14, t * 0.08) * _WaveSpeed;
                float2 uvB = IN.positionWS.xz * (_WaveScale * 1.6) - float2(t * 0.09, t * 0.15) * _WaveSpeed;
                float nA = valueNoise(uvA);
                float nB = valueNoise(uvB);
                float surfacePattern = (nA + nB) * 0.5;
                half rippleBand = step(0.66, surfacePattern) * half(detailFade);
                waterCol.rgb = lerp(waterCol.rgb, waterCol.rgb + half3(0.10h, 0.16h, 0.18h), rippleBand * _SparkleStrength);

                // Animated white shoreline foam where water meets banks/coast/rocks (only near shore)
                float foamNoise = valueNoise(IN.positionWS.xz * _FoamNoiseScale + float2(t * 0.3, -t * 0.22));
                float wavePulse = sin(depthDiff * 7.0 - t * _FoamSpeed * 2.5) * 0.5 + 0.5;
                float foamZone = (1.0 - saturate(depthDiff / max(_FoamDistance, 0.05))) * detailFade;
                float foamEdge = step(0.32, foamZone + foamNoise * 0.28 - 0.12);
                float foamRing = step(0.68, foamZone * 0.85 + wavePulse * 0.42) * step(0.08, foamZone);
                half foamMask = saturate(max(foamEdge, foamRing));

                half3 finalRGB = lerp(waterCol.rgb, _FoamColor.rgb, foamMask);
                half finalAlpha = lerp(waterCol.a, 1.0h, foamMask);

                finalRGB = MixFog(finalRGB, IN.fogFactor);
                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}
