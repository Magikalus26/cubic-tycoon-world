Shader "Custom/Foliage_WindCel"
{
    Properties
    {
        [MainColor] _BaseColor("Tint Color", Color) = (0.86, 0.92, 0.82, 1)
        _TipBoost("Sunlit Tip Translucency", Color) = (1.08, 1.06, 0.84, 1)
        _ShadowTint("Ground Contact AO Tint", Color) = (0.34, 0.44, 0.36, 1)

        [Header(GPU Vertex Wind 0ms CPU)]
        _WindSpeed("Wind Speed", Range(0.0, 5.0)) = 1.9
        _WindStrength("Wind Strength", Range(0.0, 0.45)) = 0.13
        _WindGustScale("Wind Wave Scale", Range(0.02, 0.5)) = 0.14

        [Header(Smooth Distance Scale Fade)]
        _FadeStart("Fade Start Distance", Float) = 48.0
        _FadeEnd("Fade End Distance", Float) = 68.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        // Ultra-fast single-pass GPU-Instanced PBR foliage shader (0ms CPU wind + Base Contact AO + Sun Translucency)
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _TipBoost;
                half4 _ShadowTint;
                float _WindSpeed;
                float _WindStrength;
                float _WindGustScale;
                float _FadeStart;
                float _FadeEnd;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3  shadedCol  : TEXCOORD0;
                half   fogFactor  : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 rootWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float dist = distance(rootWS, _WorldSpaceCameraPos);
                float fadeScale = 1.0 - saturate((dist - _FadeStart) / max(_FadeEnd - _FadeStart, 0.5));
                float3 localPos = IN.positionOS.xyz * fadeScale;

                float3 posWS = TransformObjectToWorld(localPos);

                // GPU Wind Sway (roots locked to terrain)
                float heightWeight = saturate(localPos.y * 1.55);
                heightWeight *= heightWeight;

                float t = _Time.y * _WindSpeed;
                float gustPhase = (rootWS.x * 0.72 + rootWS.z * 0.54) * _WindGustScale;
                float primaryWave = sin(t + gustPhase);
                float flutter = cos(t * 2.3 + rootWS.x * 0.61 - rootWS.z * 0.43) * 0.35;
                float sway = (primaryWave + flutter) * _WindStrength * heightWeight;

                posWS.x += sway;
                posWS.z += sway * 0.58;
                posWS.y -= abs(sway) * 0.20;

                OUT.positionCS = TransformWorldToHClip(posWS);

                // Photorealistic Mobile PBR Foliage Lighting: Base Contact AO + Soft Lambert + Backlit SSS Translucency
                half3 normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                half3 softN = normalize(lerp(normalWS, half3(0.0h, 1.0h, 0.0h), 0.52h));
                half3 viewDir = normalize(half3(_WorldSpaceCameraPos - posWS));

                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 L = normalize(mainLight.direction);
                half shadowAtten = lerp(0.35h, 1.0h, mainLight.shadowAttenuation * mainLight.distanceAttenuation);
                half ndotl = saturate(dot(softN, L) * 0.75h + 0.25h);

                // Ground-to-tip Contact AO (roots grounded naturally into soil!)
                half tipFactor = half(saturate(localPos.y * 1.45));
                half contactAO = lerp(0.52h, 1.0h, tipFactor);

                // Subsurface backlit sunlight glow through grass blades
                half backlit = pow(saturate(dot(viewDir, -L)), 3.0h) * tipFactor * shadowAtten * 0.32h;
                half meadowVar = half(sin(rootWS.x * 0.045 + rootWS.z * 0.038) * 0.5 + 0.5);
                half3 varTint = lerp(half3(0.86h, 0.94h, 0.88h), half3(1.06h, 1.02h, 0.84h), meadowVar);

                half3 baseCol = IN.color.rgb * _BaseColor.rgb * varTint * contactAO;
                half3 ambient = SampleSH(softN) * contactAO;
                half3 direct = mainLight.color * (ndotl * shadowAtten);
                half3 sss = _TipBoost.rgb * mainLight.color * backlit;

                OUT.shadedCol = baseCol * (direct + ambient) + baseCol * sss;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                half3 col = MixFog(IN.shadedCol, IN.fogFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
