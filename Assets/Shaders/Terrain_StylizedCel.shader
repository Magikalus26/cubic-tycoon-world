Shader "Custom/Terrain_StylizedCel"
{
    Properties
    {
        [Header(Photorealistic Biome Albedo Palette)]
        _GrassBase("Grass Deep Loam", Color) = (0.14, 0.34, 0.12, 1)
        _GrassBright("Grass Sunlit Turf", Color) = (0.24, 0.46, 0.16, 1)
        _GrassMeadow("Grass Dry Meadow", Color) = (0.38, 0.48, 0.18, 1)
        _DirtColor("Rich Soil & Trails", Color) = (0.36, 0.25, 0.16, 1)
        _RockColor("Cliff Rock Granite", Color) = (0.38, 0.41, 0.46, 1)
        _RockDark("Cliff Basalt Strata", Color) = (0.20, 0.23, 0.28, 1)
        _SandColor("Natural Warm Sand", Color) = (0.76, 0.65, 0.44, 1)
        _WetSandColor("Shoreline Wet Sand", Color) = (0.44, 0.35, 0.22, 1)
        _SnowColor("Alpine Snow", Color) = (0.88, 0.92, 0.97, 1)

        [Header(World Elevation and Biome Rules)]
        _WaterLevel("Water Level Y", Float) = 8.0
        _SandHeight("Sand Height Above Water", Range(0.5, 8.0)) = 3.2
        _SnowHeight("Snow Altitude Y", Float) = 42.0
        _DesertMaxZ("Desert Biome Max Z", Float) = -70.0
        _TaigaMinZ("Taiga Biome Min Z", Float) = 540.0

        [Header(PBR Micro Detail and Surface Relief)]
        _HighlightColor("Sun Specular Tint", Color) = (1.05, 1.00, 0.92, 1)
        _MidtoneColor("Surface Tint", Color) = (1.0, 1.0, 1.0, 1)
        _ShadowColor("Sky Indirect Tint", Color) = (0.58, 0.72, 0.92, 1)
        _BandHigh("Normal Relief Strength", Range(0.0, 1.0)) = 0.55
        _BandLow("Crevice AO Strength", Range(0.0, 1.0)) = 0.38
        _BandSmooth("PBR Specular Scale", Range(0.01, 1.0)) = 0.45
        _MicroDetailStrength("Micro Detail Strength", Range(0.0, 0.55)) = 0.28
        _MicroDetailFade("Micro Detail Fade Dist", Float) = 36.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry-100"
        }

        // =====================================================================
        // PASS 1: High-Density Mobile PBR Multi-Biome Terrain (Zero Tiling!)
        // =====================================================================
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GrassBase;
                half4 _GrassBright;
                half4 _GrassMeadow;
                half4 _DirtColor;
                half4 _RockColor;
                half4 _RockDark;
                half4 _SandColor;
                half4 _WetSandColor;
                half4 _SnowColor;
                float _WaterLevel;
                float _SandHeight;
                float _SnowHeight;
                float _DesertMaxZ;
                float _TaigaMinZ;
                half4 _HighlightColor;
                half4 _MidtoneColor;
                half4 _ShadowColor;
                half _BandHigh;
                half _BandLow;
                half _BandSmooth;
                half _MicroDetailStrength;
                float _MicroDetailFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS    : TEXCOORD1;
                half fogFactor    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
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

            float fbm2(float2 p)
            {
                float n = vnoise(p) * 0.65;
                float2 p2 = float2(p.x * 1.62 - p.y * 1.18, p.x * 1.18 + p.y * 1.62);
                n += vnoise(p2 + 19.37) * 0.35;
                return n;
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 wp = IN.positionWS;
                half3 N = normalize(IN.normalWS);
                half3 V = normalize(half3(_WorldSpaceCameraPos - wp));

                float camDist = distance(wp, _WorldSpaceCameraPos);
                float nearMask = 1.0 - saturate((camDist - 4.0) / max(_MicroDetailFade, 1.0));

                // Multi-scale anti-tiling procedural height fields for dense PBR detail
                float macroPatch = fbm2(wp.xz * 0.018);
                float midPatch   = fbm2(wp.xz * 0.085 + 7.4);
                float fineDetail = vnoise(wp.xz * 0.72);
                float fineDx     = vnoise(wp.xz * 0.72 + float2(0.18, 0.0)) - fineDetail;
                float fineDz     = vnoise(wp.xz * 0.72 + float2(0.0, 0.18)) - fineDetail;

                float microHeight = 0.5;
                float microDx = 0.0;
                float microDz = 0.0;
                if (nearMask > 0.01)
                {
                    float m0 = vnoise(wp.xz * 3.8 + float2(midPatch * 1.6, 0.0));
                    float m1 = vnoise(wp.xz * 8.6 - float2(0.0, fineDetail * 1.4));
                    microHeight = m0 * 0.62 + m1 * 0.38;
                    microDx = (vnoise(wp.xz * 3.8 + float2(midPatch * 1.6 + 0.14, 0.0)) - m0) * nearMask;
                    microDz = (vnoise(wp.xz * 3.8 + float2(midPatch * 1.6, 0.14)) - m0) * nearMask;
                }

                // 1) Rich natural grass & loam soil variation (zero flat plastic look)
                half3 grassCol = lerp(_GrassBase.rgb, _GrassBright.rgb, smoothstep(0.24, 0.76, macroPatch));
                half meadowBand = smoothstep(0.52, 0.82, midPatch * 0.65 + macroPatch * 0.35);
                grassCol = lerp(grassCol, _GrassMeadow.rgb, meadowBand * 0.58h);
                half grassMicro = (half(microHeight) - 0.5h) * _MicroDetailStrength * 1.35h * half(nearMask);
                grassCol *= (0.90h + 0.20h * half(fineDetail) + grassMicro);

                // 2) Earthy soil & worn paths
                float dirtNoise = fbm2(wp.xz * 0.055 + 31.2);
                half3 dirtCol = _DirtColor.rgb * (0.84h + 0.32h * half(fineDetail) + half(microHeight - 0.5) * 0.22h * half(nearMask));
                half dirtWeight = smoothstep(0.62, 0.80, dirtNoise) * smoothstep(0.04h, 0.22h, 1.0h - N.y + 0.10h);

                // 3) Dense striated cliff basalt/granite rock on slopes & mountains
                float strata = sin(wp.y * 1.75 + macroPatch * 5.2 + fineDetail * 0.9) * 0.5 + 0.5;
                float rockCracks = vnoise(float2(wp.x + wp.z, wp.y * 1.8) * 0.55);
                half3 rockCol = lerp(_RockDark.rgb, _RockColor.rgb, half(strata * 0.60 + rockCracks * 0.40));
                rockCol *= (0.86h + 0.26h * half(microHeight));

                // 4) Natural desert & coastal sand with wind ripples + glossy wet shoreline
                float ripple = sin((wp.x * 0.65 + wp.z * 0.45) * 2.4 + midPatch * 4.2) * 0.5 + 0.5;
                half3 sandCol = lerp(_SandColor.rgb * 0.90h, _SandColor.rgb * 1.06h, half(ripple * 0.50 + fineDetail * 0.50));
                float heightAboveWater = wp.y - _WaterLevel;
                half wetMask = 1.0h - smoothstep(-0.25, 1.15, heightAboveWater);
                sandCol = lerp(sandCol, _WetSandColor.rgb, wetMask * 0.88h);

                // 5) Alpine snow with crystalline sparkle
                half3 snowCol = _SnowColor.rgb * (0.94h + 0.10h * half(microHeight));

                // Biome & slope blending weights (exact same gameplay map layout!)
                float coastSandMask = 1.0 - smoothstep(_SandHeight * 0.55, _SandHeight + macroPatch * 1.8, heightAboveWater);
                float southDesert   = 1.0 - smoothstep(_DesertMaxZ - 75.0, _DesertMaxZ + 75.0, wp.z + (macroPatch - 0.5) * 90.0);
                float nearDesertDist  = length(wp.xz - float2(330.0, 195.0)) + (macroPatch - 0.5) * 26.0;
                float nearDesertBiome = 1.0 - smoothstep(42.0, 62.0, nearDesertDist);
                float desertBiome   = max(southDesert, nearDesertBiome);
                float taigaBiome    = smoothstep(_TaigaMinZ - 80.0, _TaigaMinZ + 80.0, wp.z + (macroPatch - 0.5) * 90.0);
                float alpineSnow    = smoothstep(_SnowHeight - 6.0, _SnowHeight + 6.0, wp.y + (macroPatch - 0.5) * 8.0);
                float snowWeight    = saturate(max(alpineSnow, taigaBiome * smoothstep(10.0, 16.0, wp.y)));
                float sandWeight    = saturate(max(coastSandMask, desertBiome * (1.0 - snowWeight)));

                float slope = 1.0 - saturate(N.y);
                float rockWeight = smoothstep(0.18, 0.36, slope + (midPatch - 0.5) * 0.08);
                rockWeight = saturate(max(rockWeight, smoothstep(28.0, 38.0, wp.y) * smoothstep(0.08, 0.22, slope)));

                // Composite final PBR Albedo & Per-Biome Smoothness!
                half3 albedo = lerp(grassCol, dirtCol, dirtWeight * 0.55h);
                half smoothness = lerp(0.18h, 0.14h, dirtWeight * 0.55h);

                half sandSmooth = lerp(0.22h, 0.78h, wetMask); // Wet shoreline reflects sky realistically!
                albedo = lerp(albedo, sandCol, half(sandWeight));
                smoothness = lerp(smoothness, sandSmooth, half(sandWeight));

                albedo = lerp(albedo, snowCol, half(snowWeight));
                smoothness = lerp(smoothness, 0.52h, half(snowWeight));

                albedo = lerp(albedo, rockCol, half(rockWeight));
                smoothness = lerp(smoothness, lerp(0.18h, 0.32h, half(rockCracks)), half(rockWeight));

                // Micro-roughness modulation for rich tactile surface density
                smoothness = saturate(smoothness + (half(microHeight) - 0.5h) * 0.10h * half(nearMask));

                // Procedural micro-normal perturbation (gives strong tactile relief under oblique sun!)
                half bumpAmp = lerp(0.32h, 0.65h, half(rockWeight)) * max(_BandHigh, 0.25h);
                half3 perturbedN = normalize(N + half3(half(fineDx * 1.1 + microDx * 1.6) * bumpAmp, 0.0h, half(fineDz * 1.1 + microDz * 1.6) * bumpAmp));

                // Subtle crevice & micro Ambient Occlusion
                half microAO = lerp(1.0h - _BandLow * 0.35h, 1.0h, saturate(half(fineDetail * 0.55 + microHeight * 0.45)));
                half cliffAO = lerp(1.0h, 0.78h + 0.22h * half(strata), half(rockWeight));
                half ao = microAO * cliffAO;

                // Physically-Based Direct Lighting (URP Main Sun + PCF Soft Shadows + GGX Specular)
                float4 shadowCoord = TransformWorldToShadowCoord(wp);
                Light mainLight = GetMainLight(shadowCoord);
                half3 L = normalize(mainLight.direction);
                half3 H = normalize(L + V);
                half NdotL = saturate(dot(perturbedN, L));
                half NdotH = saturate(dot(perturbedN, H));
                half NdotV = saturate(dot(perturbedN, V));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;

                // Mobile GGX specular lobe (F0 = 0.04 dielectric)
                half rough = max(0.08h, 1.0h - smoothness);
                half rough2 = rough * rough;
                half dDenom = NdotH * NdotH * (rough2 - 1.0h) + 1.0h;
                half D = rough2 / max(3.14159h * dDenom * dDenom, 0.001h);
                half fresnel = 0.04h + 0.96h * pow(1.0h - NdotV, 5.0h);
                half3 specDirect = (D * fresnel * 0.28h * _BandSmooth) * mainLight.color * _HighlightColor.rgb * NdotL * shadowAtten;

                // Indirect Diffuse (Sky SH) + Subtle Sky Specular Reflection on wet sand / snow / rock
                half3 shAmbient = SampleSH(perturbedN) * ao;
                half3 reflDir = reflect(-V, perturbedN);
                half3 skyRefl = lerp(half3(0.45h, 0.58h, 0.72h), half3(0.24h, 0.48h, 0.84h), saturate(reflDir.y * 0.8h + 0.2h));
                half3 envSpec = skyRefl * fresnel * smoothness * smoothness * ao * 0.45h;

                half3 directDiffuse = albedo * mainLight.color * (NdotL * shadowAtten);
                half3 indirectDiffuse = albedo * shAmbient;
                half3 color = (directDiffuse + indirectDiffuse + specDirect + envSpec) * _MidtoneColor.rgb;

                color = MixFog(color, IN.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 2: ShadowCaster
        // =====================================================================
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, lightDir));
                #if UNITY_REVERSED_Z
                    posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = posCS;
                return OUT;
            }

            half4 ShadowFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

        // =====================================================================
        // PASS 3: DepthOnly (for water depth shoreline & shadows)
        // =====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 DepthFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}
