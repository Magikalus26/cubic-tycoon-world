Shader "Custom/CelShadedWater"
{
    Properties
    {
        _ShallowColor("Shallow Crystal Water", Color) = (0.10, 0.52, 0.58, 0.72)
        _DeepColor("Deep Marine Ocean", Color) = (0.02, 0.16, 0.34, 0.95)
        _DepthMaxDistance("Depth Max Distance", Range(0.5, 15.0)) = 5.5

        [Header(Photorealistic Shoreline Foam)]
        _FoamColor("Foam Color", Color) = (0.94, 0.97, 0.99, 1.0)
        _FoamDistance("Foam Edge Width", Range(0.1, 3.0)) = 1.05
        _FoamSpeed("Foam Wave Speed", Range(0.1, 4.0)) = 1.15
        _FoamNoiseScale("Foam Noise Scale", Range(0.1, 2.0)) = 0.55

        [Header(PBR Surface Waves and Fresnel)]
        _WaveSpeed("Wave Speed", Range(0.1, 3.0)) = 0.80
        _WaveScale("Wave Scale", Range(0.05, 1.0)) = 0.24
        _WaveHeight("Vertex Wave Height", Range(0.0, 0.25)) = 0.05
        _SparkleStrength("Sun Specular Intensity", Range(0.0, 2.0)) = 1.25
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
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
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

            float waveHeightField(float2 xz, float t)
            {
                float2 uvA = xz * _WaveScale + float2(t * 0.16, t * 0.09) * _WaveSpeed;
                float2 uvB = xz * (_WaveScale * 1.85) - float2(t * 0.11, t * 0.18) * _WaveSpeed;
                return valueNoise(uvA) * 0.62 + valueNoise(uvB) * 0.38;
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

                // Smooth Beer-Lambert optical water depth absorption
                half opticalDepth = 1.0h - exp(-half(depthDiff) / max(_DepthMaxDistance * 0.45h, 0.1h));
                half4 waterCol = lerp(_ShallowColor, _DeepColor, saturate(opticalDepth));

                float camDist = distance(IN.positionWS, _WorldSpaceCameraPos);
                float detailFade = 1.0 - saturate((camDist - 90.0) / 190.0);
                float t = _Time.y;

                // Dual scrolling wave normal for crisp PBR specular & sky Fresnel reflection
                float hC = waveHeightField(IN.positionWS.xz, t);
                float hX = waveHeightField(IN.positionWS.xz + float2(0.22, 0.0), t);
                float hZ = waveHeightField(IN.positionWS.xz + float2(0.0, 0.22), t);
                half waveSlope = half(0.42 * detailFade);
                half3 N = normalize(half3(half(hC - hX) * waveSlope, 1.0h, half(hC - hZ) * waveSlope));
                half3 V = normalize(half3(_WorldSpaceCameraPos - IN.positionWS));

                Light mainLight = GetMainLight();
                half3 L = normalize(mainLight.direction);
                half3 H = normalize(L + V);

                // Physical Schlick Fresnel (F0 = 0.02 for water)
                half NdotV = saturate(dot(N, V));
                half fresnel = 0.02h + 0.98h * pow(1.0h - NdotV, 5.0h);

                // Sky reflection gradient
                half3 R = reflect(-V, N);
                half3 skyRefl = lerp(half3(0.62h, 0.78h, 0.92h), half3(0.14h, 0.36h, 0.76h), saturate(R.y * 1.1h));
                half sunGlint = pow(saturate(dot(N, H)), 180.0h) * _SparkleStrength * half(0.45 + 0.55 * detailFade);
                half broadSpec = pow(saturate(dot(N, H)), 24.0h) * 0.22h * _SparkleStrength;

                half3 surfaceRGB = lerp(waterCol.rgb, skyRefl, saturate(fresnel * 0.82h));
                surfaceRGB += mainLight.color * (sunGlint * 1.6h + broadSpec);

                // Soft organic shoreline foam where water meets banks/rocks
                float foamNoise = valueNoise(IN.positionWS.xz * _FoamNoiseScale + float2(t * 0.28, -t * 0.20));
                float wavePulse = sin(depthDiff * 6.5 - t * _FoamSpeed * 2.4) * 0.5 + 0.5;
                float foamZone = (1.0 - saturate(depthDiff / max(_FoamDistance, 0.05))) * detailFade;
                half foamMask = saturate(smoothstep(0.32, 0.68, foamZone + foamNoise * 0.30 - 0.14) * 0.85h +
                                         smoothstep(0.68, 0.88, foamZone * 0.85 + wavePulse * 0.38) * step(0.06, foamZone) * 0.65h);

                half3 litFoam = _FoamColor.rgb * (mainLight.color * 0.85h + SampleSH(half3(0, 1, 0)) * 0.45h);
                half3 finalRGB = lerp(surfaceRGB, litFoam, foamMask);
                half finalAlpha = lerp(saturate(waterCol.a + fresnel * 0.22h), 0.96h, foamMask);

                finalRGB = MixFog(finalRGB, IN.fogFactor);
                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
