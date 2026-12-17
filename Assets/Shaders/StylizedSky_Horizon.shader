Shader "Custom/StylizedSky_Horizon"
{
    Properties
    {
        _ZenithColor("Zenith Deep Atmospheric Blue", Color) = (0.09, 0.28, 0.64, 1)
        _MidSkyColor("Mid Sky Natural Azure", Color) = (0.28, 0.56, 0.88, 1)
        _HorizonColor("Atmospheric Horizon Veil", Color) = (0.76, 0.86, 0.95, 1)
        _WarmHorizonGlow("Warm 5600K Sun Haze", Color) = (1.0, 0.93, 0.80, 1)
        _LowerOceanColor("Below Horizon Ocean Haze", Color) = (0.42, 0.58, 0.74, 1)
        _SunColor("Sun Disc Color", Color) = (1.0, 0.96, 0.88, 1)
        _SunSize("Sun Disc Radius", Range(0.01, 0.15)) = 0.032
        _SunHalo("Mie Scattering Strength", Range(0.0, 1.5)) = 0.62
        _HorizonExponent("Rayleigh Curve", Range(0.5, 6.0)) = 2.6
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

                // Physical Rayleigh atmospheric zenith -> mid -> misty horizon gradient
                half skyT = pow(saturate(up), 1.0h / max(_HorizonExponent, 0.25h));
                half3 upperSky = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, smoothstep(0.0h, 0.36h, skyT));
                upperSky = lerp(upperSky, _ZenithColor.rgb, smoothstep(0.28h, 0.95h, skyT));

                // Smooth atmospheric fade below horizon (feeds ReflectionProbe naturally!)
                half belowT = saturate(-up * 4.5h);
                half3 skyCol = lerp(upperSky, _LowerOceanColor.rgb, belowT);

                // Warm Mie scattering haze near the sun direction along the horizon
                Light mainLight = GetMainLight();
                half3 sunDir = normalize(mainLight.direction);
                half sunDot = dot(dir, sunDir);

                half horizonBand = exp(-abs(up) * 7.2h);
                half sunAzimuth = saturate(sunDot * 0.5h + 0.5h);
                skyCol = lerp(skyCol, _WarmHorizonGlow.rgb, horizonBand * pow(sunAzimuth, 2.4h) * 0.48h);

                // Crisp natural sun disc + realistic Mie scattering corona (HDR capped so ACES keeps it clean)
                half mieWide = pow(saturate(sunDot), 10.0h) * _SunHalo * 0.30h;
                half mieTight = pow(saturate(sunDot), 120.0h) * _SunHalo * 0.85h;
                half sunDisc = smoothstep(1.0h - _SunSize * 0.026h, 1.0h - _SunSize * 0.015h, sunDot);
                skyCol += _SunColor.rgb * (mieWide + mieTight);
                skyCol = lerp(skyCol, _SunColor.rgb * 1.45h, sunDisc);

                return half4(skyCol, 1.0h);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
