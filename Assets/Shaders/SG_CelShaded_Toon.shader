Shader "Custom/SG_CelShaded_Toon"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)

        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 2)) = 0.6

        [Header(Cel Shading 3 Bands)]
        _HighlightColor("Warm Golden Highlight", Color) = (1.22, 1.15, 0.98, 1)
        _MidtoneColor("Midtone Tint", Color) = (0.86, 0.89, 0.93, 1)
        _ShadowColor("Cool Blue Shadow", Color) = (0.30, 0.44, 0.72, 1)
        _BandHigh("Highlight Threshold", Range(-0.5, 1.0)) = 0.36
        _BandLow("Shadow Threshold", Range(-0.5, 1.0)) = 0.02
        _BandSmooth("Band Smoothness", Range(0.001, 0.15)) = 0.018

        [Header(Stylized Rim and Emission)]
        _RimColor("Rim Light Color", Color) = (1.0, 0.96, 0.84, 0.45)
        _RimPower("Rim Power", Range(1.0, 10.0)) = 3.2
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Stylized Micro Grain and Cel Specular)]
        _DetailScale("Procedural Grain Scale", Range(0.5, 24.0)) = 4.5
        _DetailStrength("Procedural Grain Strength", Range(0.0, 0.35)) = 0.09
        _SpecularStrength("Cel Specular Strength", Range(0.0, 1.0)) = 0.22
        _SpecularThreshold("Cel Specular Threshold", Range(0.5, 0.99)) = 0.86

        [Header(Inverted Hull Outline)]
        _OutlineWidth("Outline Width (0 = Off)", Range(0.0, 0.08)) = 0.0
        _OutlineColor("Outline Color", Color) = (0.07, 0.09, 0.15, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        // =====================================================================
        // PASS 1: Crisp 3-Band Cel-Shaded Forward Pass + Golden/Blue Contrast + Rim
        // =====================================================================
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                half4 _HighlightColor;
                half4 _MidtoneColor;
                half4 _ShadowColor;
                half _BandHigh;
                half _BandLow;
                half _BandSmooth;
                half4 _RimColor;
                half _RimPower;
                half4 _EmissionColor;
                half _DetailScale;
                half _DetailStrength;
                half _SpecularStrength;
                half _SpecularThreshold;
                half _OutlineWidth;
                half4 _OutlineColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS    : TEXCOORD2;
                half3 tangentWS   : TEXCOORD3;
                half3 bitangentWS : TEXCOORD4;
                half fogFactor    : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.normalWS = normInputs.normalWS;
                OUT.tangentWS = normInputs.tangentWS;
                OUT.bitangentWS = normInputs.bitangentWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half4 albedoTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 albedo = albedoTex.rgb * _BaseColor.rgb;

                // Subtle world-space stylized facet/grain variation (wood grain, rock facets, brushed metal)
                if (_DetailStrength > 0.001h)
                {
                    float3 pGrain = IN.positionWS * _DetailScale;
                    float g1 = sin(pGrain.x * 1.7 + pGrain.y * 3.1 + sin(pGrain.z * 2.3));
                    float g2 = cos(pGrain.z * 2.1 - pGrain.y * 1.9 + pGrain.x * 0.8);
                    half grain = half((g1 * 0.55 + g2 * 0.45) * 0.5);
                    albedo *= (1.0h + grain * _DetailStrength);
                }

                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                half3x3 tbn = half3x3(normalize(IN.tangentWS), normalize(IN.bitangentWS), normalize(IN.normalWS));
                half3 normalWS = normalize(mul(normalTS, tbn));

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndotl = dot(normalWS, mainLight.direction);
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;

                // Crisp 3-band quantization: saturated cool blue shadow -> midtone -> warm golden sunlit top
                half litTerm = ndotl * lerp(0.15h, 1.0h, shadowAtten);
                half s = max(_BandSmooth, 0.001h);
                half midFactor = smoothstep(_BandLow - s, _BandLow + s, litTerm);
                half highFactor = smoothstep(_BandHigh - s, _BandHigh + s, litTerm);

                half3 bandTint = lerp(_ShadowColor.rgb, _MidtoneColor.rgb, midFactor);
                bandTint = lerp(bandTint, _HighlightColor.rgb, highFactor);

                half3 lightCol = mainLight.color;
                half3 ambient = SampleSH(normalWS) * 0.22h;
                half3 color = albedo * (bandTint * lightCol + ambient);

                // Crisp stylized cel specular catchlight (brushed metal, faceted rocks, ore crystals)
                half3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                if (_SpecularStrength > 0.001h)
                {
                    half3 halfVec = normalize(mainLight.direction + viewDirWS);
                    half ndoth = saturate(dot(normalWS, halfVec));
                    half specStep = smoothstep(_SpecularThreshold, _SpecularThreshold + 0.03h, ndoth) * shadowAtten * highFactor;
                    color += mainLight.color * (specStep * _SpecularStrength * 0.65h);
                }

                // Crisp stylized cel rim highlight on vegetation & rocks
                half fresnel = pow(saturate(1.0h - dot(normalWS, viewDirWS)), _RimPower);
                half rimStep = smoothstep(0.28h, 0.42h, fresnel) * saturate(ndotl * 0.55h + 0.55h) * lerp(0.35h, 1.0h, shadowAtten);
                color += _RimColor.rgb * (_RimColor.a * rimStep);

                // Emissive accent (diamond crystals, clouds)
                color += _EmissionColor.rgb;

                color = MixFog(color, IN.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 2: Inverted Hull Outline Pass
        // =====================================================================
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertOutline
            #pragma fragment FragOutline
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                half4 _HighlightColor;
                half4 _MidtoneColor;
                half4 _ShadowColor;
                half _BandHigh;
                half _BandLow;
                half _BandSmooth;
                half4 _RimColor;
                half _RimPower;
                half4 _EmissionColor;
                half _DetailScale;
                half _DetailStrength;
                half _SpecularStrength;
                half _SpecularThreshold;
                half _OutlineWidth;
                half4 _OutlineColor;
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
                half fogFactor    : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings VertOutline(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                if (_OutlineWidth <= 0.0001h)
                {
                    OUT.positionCS = float4(0, 0, 0, 0);
                    OUT.fogFactor = 0;
                    return OUT;
                }

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);

                float camDist = distance(posWS, _WorldSpaceCameraPos);
                float scaledWidth = _OutlineWidth * clamp(camDist * 0.08, 0.65, 1.8);
                posWS += normalize(normWS) * scaledWidth;

                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 FragOutline(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                if (_OutlineWidth <= 0.0001h) discard;
                half3 col = MixFog(_OutlineColor.rgb, IN.fogFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 3: ShadowCaster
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
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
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

            Varyings ShadowPassVertex(Attributes IN)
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

            half4 ShadowPassFragment(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

        // =====================================================================
        // PASS 4: DepthOnly
        // =====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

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

        // =====================================================================
        // PASS 5: DepthNormals
        // =====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormVert
            #pragma fragment DepthNormFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS    : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 DepthNormFrag(Varyings IN) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
