Shader "Custom/StylizedSky_Horizon"
{
    Properties
    {
        _ZenithColor("Zenith Deep Blue", Color) = (0.11, 0.42, 0.88, 1)
        _MidSkyColor("Mid Sky Luminous Azure", Color) = (0.28, 0.68, 0.98, 1)
        _HorizonColor("Horizon Azure-Gold Blend", Color) = (0.72, 0.88, 0.98, 1)
        _WarmHorizonGlow("Warm Horizon Sun Haze", Color) = (1.0, 0.91, 0.72, 1)
        _LowerOceanColor("Below Horizon Ocean Haze", Color) = (0.46, 0.74, 0.92, 1)
        _SunColor("Sun Disc Color", Color) = (1.0, 0.97, 0.84, 1)
        _SunSize("Sun Disc Radius", Range(0.01, 0.15)) = 0.042
        _SunHalo("Sun Halo Strength", Range(0.0, 1.5)) = 0.55
        _HorizonExponent("Horizon Curve", Range(0.5, 6.0)) = 2.4
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _WarmHorizonGlow;
                half4 _LowerOceanColor;
                half4 _SunColor;
                half _SunSize;
                half _SunHalo;
                half _HorizonExponent;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS      : TEXCOORD0;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS = IN.positionOS.xyz;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                half3 dir = normalize(IN.dirWS);
                half up = dir.y;

                // Crisp 3-stop luminous Fortnite/Zelda sky gradient
                half skyT = pow(saturate(up), 1.0h / max(_HorizonExponent, 0.25h));
                half3 upperSky = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, smoothstep(0.0h, 0.42h, skyT));
                upperSky = lerp(upperSky, _ZenithColor.rgb, smoothstep(0.32h, 0.96h, skyT));

                // Below horizon blends smoothly into distant ocean haze
                half belowT = saturate(-up * 4.5h);
                half3 skyCol = lerp(upperSky, _LowerOceanColor.rgb, belowT);

                // Warm golden atmospheric glow near the sun & along sunlit horizon
                Light mainLight = GetMainLight();
                half3 sunDir = normalize(mainLight.direction);
                half sunDot = dot(dir, sunDir);

                half horizonBand = exp(-abs(up) * 6.5h);
                half sunAzimuth = saturate(sunDot * 0.5h + 0.5h);
                skyCol = lerp(skyCol, _WarmHorizonGlow.rgb, horizonBand * pow(sunAzimuth, 2.2h) * 0.42h);

                // Stylized crisp sun disc + soft golden halo
                half sunHalo = pow(saturate(sunDot), 18.0h) * _SunHalo * 0.55h + pow(saturate(sunDot), 96.0h) * _SunHalo * 0.75h;
                half sunDisc = smoothstep(1.0h - _SunSize * 0.032h, 1.0h - _SunSize * 0.018h, sunDot);
                skyCol += _SunColor.rgb * sunHalo;
                skyCol = lerp(skyCol, _SunColor.rgb * 1.25h, sunDisc);

                return half4(skyCol, 1.0h);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
