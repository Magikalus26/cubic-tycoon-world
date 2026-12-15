Shader "Custom/Foliage_WindCel"
{
    Properties
    {
        [MainColor] _BaseColor("Tint Color", Color) = (1, 1, 1, 1)
        _TipBoost("Sunlit Tip Tint", Color) = (1.14, 1.12, 0.92, 1)
        _ShadowTint("Cool Shadow Tint", Color) = (0.48, 0.62, 0.80, 1)

        [Header(GPU Vertex Wind 0ms CPU)]
        _WindSpeed("Wind Speed", Range(0.0, 5.0)) = 2.1
        _WindStrength("Wind Strength", Range(0.0, 0.45)) = 0.14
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

        // Ultra-fast single-pass GPU-Instanced foliage shader:
        // - Zero shadow caster / zero depth-only / zero outline / zero discard
        // - Pure GPU Vertex Shader wind waves + smooth distance scale-out
        // - Uses Blender-baked vertex colors (dark root -> bright sunlit tips)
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

                // Instance root world position via URP instancing-safe TransformObjectToWorld!
                float3 rootWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float dist = distance(rootWS, _WorldSpaceCameraPos);

                // Smooth GPU distance shrink to zero between _FadeStart and _FadeEnd (no pop-in!)
                float fadeScale = 1.0 - saturate((dist - _FadeStart) / max(_FadeEnd - _FadeStart, 0.5));
                float3 localPos = IN.positionOS.xyz * fadeScale;

                float3 posWS = TransformObjectToWorld(localPos);

                // Pure GPU Wind Sway (weighted quadratically by blade height above ground -> roots locked!)
                float heightWeight = saturate(localPos.y * 1.55);
                heightWeight *= heightWeight;

                float t = _Time.y * _WindSpeed;
                float gustPhase = (rootWS.x * 0.72 + rootWS.z * 0.54) * _WindGustScale;
                float primaryWave = sin(t + gustPhase);
                float flutter = cos(t * 2.3 + rootWS.x * 0.61 - rootWS.z * 0.43) * 0.35;
                float sway = (primaryWave + flutter) * _WindStrength * heightWeight;

                posWS.x += sway;
                posWS.z += sway * 0.58;
                posWS.y -= abs(sway) * 0.22;

                OUT.positionCS = TransformWorldToHClip(posWS);

                // Per-vertex stylized cel shading + meadow world color variation (blazing fast on A18!)
                half3 normalWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                // Bias normal slightly upward so thin grass blades look soft and cohesive like Breath of the Wild / Fortnite
                half3 softN = normalize(lerp(normalWS, half3(0.0h, 1.0h, 0.0h), 0.55h));

                Light mainLight = GetMainLight();
                half ndotl = dot(softN, mainLight.direction);
                half litStep = smoothstep(-0.10h, 0.42h, ndotl);
                half3 lightBand = lerp(_ShadowTint.rgb, _TipBoost.rgb, litStep) * mainLight.color + half3(0.16h, 0.20h, 0.24h);

                // Subtle organic world-space variation so meadows feel rich and painterly
                half meadowVar = half(sin(rootWS.x * 0.045 + rootWS.z * 0.038) * 0.5 + 0.5);
                half3 varTint = lerp(half3(0.92h, 0.98h, 0.94h), half3(1.10h, 1.05h, 0.88h), meadowVar);

                // Tip sunlight glow
                half tipFactor = half(saturate(localPos.y * 1.4));
                half3 baseCol = IN.color.rgb * _BaseColor.rgb * varTint;
                half3 finalCol = baseCol * lightBand;
                finalCol += half3(0.06h, 0.08h, 0.02h) * tipFactor * litStep;

                OUT.shadedCol = finalCol;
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
