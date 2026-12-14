Shader "Custom/SG_CelShaded_Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)

        [Header(Ultra Light 3 Band Cel Shading)]
        _HighlightColor("Warm Golden Highlight", Color) = (1.18, 1.12, 0.96, 1)
        _MidtoneColor("Midtone Tint", Color) = (0.88, 0.91, 0.94, 1)
        _ShadowColor("Cool Blue Shadow", Color) = (0.42, 0.56, 0.78, 1)
        _BandHigh("Highlight Threshold", Range(-0.5, 1.0)) = 0.38
        _BandLow("Shadow Threshold", Range(-0.5, 1.0)) = 0.02
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        // Single ultra-light forward pass: NO outline pass, NO shadow pass, NO normal map,
        // NO shadow map fetch, NO discard -> optimal for Apple A18 TBDR & Safari WebGL2 60 FPS!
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
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _HighlightColor;
                half4 _MidtoneColor;
                half4 _ShadowColor;
                half _BandHigh;
                half _BandLow;
                half4 _EmissionColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half3 litColor    : TEXCOORD1;
                half fogFactor    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                half3 normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);

                // Compute 3-band cel lighting per-vertex for ultra-fast mobile fragment shading!
                Light mainLight = GetMainLight();
                half ndotl = dot(normalWS, mainLight.direction);
                half midF = step(_BandLow, ndotl);
                half highF = step(_BandHigh, ndotl);
                half3 band = lerp(_ShadowColor.rgb, _MidtoneColor.rgb, midF);
                band = lerp(band, _HighlightColor.rgb, highF);

                OUT.litColor = band * mainLight.color + half3(0.14h, 0.17h, 0.22h);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb * _BaseColor.rgb;
                half3 col = albedo * IN.litColor + _EmissionColor.rgb;
                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
