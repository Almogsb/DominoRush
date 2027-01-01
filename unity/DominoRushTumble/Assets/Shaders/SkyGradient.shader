Shader "DominoRush/SkyGradient"
{
    Properties
    {
        _TopColor("Top Color", Color) = (0.18, 0.52, 0.92, 1)
        _HorizonColor("Horizon Color", Color) = (0.72, 0.88, 1.0, 1)
        _BottomColor("Bottom Color", Color) = (0.22, 0.48, 0.72, 1)
        _GradientPower("Gradient Power", Range(0.1, 6)) = 0.9
        [HDR] _SunColor("Sun Color", Color) = (1.0, 0.92, 0.72, 1)
        _SunDirection("Sun Direction", Vector) = (0.35, 0.5, 0.6, 0)
        _SunSize("Sun Size (radians)", Range(0.005, 0.3)) = 0.045
        _SunIntensity("Sun Disc Intensity", Range(0, 16)) = 4
        _SunGlow("Sun Glow", Range(0, 4)) = 0.6
        _SunGlowPower("Sun Glow Power", Range(1, 128)) = 24
        _CloudColor("Cloud Color", Color) = (1, 0.98, 0.94, 1)
        _CloudCoverage("Cloud Coverage", Range(0, 1)) = 0.46
        _CloudSoftness("Cloud Softness", Range(0.01, 0.6)) = 0.22
        _CloudScale("Cloud Scale", Range(0.2, 12)) = 2.6
        _CloudSpeed("Cloud Speed", Range(0, 0.2)) = 0.012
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
        LOD 100

        Pass
        {
            Name "SkyGradient"
            // No LightMode: the pipeline skips a skybox pass that carries one and shows the flat background colour instead.

            ZWrite Off
            Cull Off
            ZTest LEqual
            Blend Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex SkyVert
            #pragma fragment SkyFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _BottomColor;
                half4 _SunColor;
                half4 _CloudColor;
                float4 _SunDirection;
                float _GradientPower;
                float _SunSize;
                float _SunIntensity;
                float _SunGlow;
                float _SunGlowPower;
                float _CloudCoverage;
                float _CloudSoftness;
                float _CloudScale;
                float _CloudSpeed;
            CBUFFER_END

            float SkyHash(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.7);
                return frac(p.x * p.y);
            }

            float SkyNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = SkyHash(i);
                float b = SkyHash(i + float2(1.0, 0.0));
                float c = SkyHash(i + float2(0.0, 1.0));
                float d = SkyHash(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float SkyFbm(float2 p)
            {
                float value = 0.0;
                float amplitude = 0.55;
                for (int k = 0; k < 4; k++)
                {
                    value += SkyNoise(p) * amplitude;
                    p = p * 2.03 + float2(7.1, 3.7);
                    amplitude *= 0.5;
                }
                return value;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 directionOS : TEXCOORD0;
            };

            Varyings SkyVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.directionOS = input.positionOS.xyz;
                return output;
            }

            half4 SkyFrag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.directionOS);
                float y = dir.y;
                float gradientPower = max(_GradientPower, 0.01);
                float up = pow(saturate(y), gradientPower);
                float down = pow(saturate(-y), gradientPower);
                float3 upper = lerp(_HorizonColor.rgb, _TopColor.rgb, up);
                float3 lower = lerp(_HorizonColor.rgb, _BottomColor.rgb, down);
                float3 color = y >= 0.0 ? upper : lower;

                float3 sunDir = normalize(_SunDirection.xyz + float3(0.0, 0.0001, 0.0));
                float sunDot = dot(dir, sunDir);
                float sunAngle = acos(clamp(sunDot, -1.0, 1.0));

                float disc = 1.0 - smoothstep(_SunSize * 0.85, _SunSize, sunAngle);
                float glow = pow(saturate(sunDot), max(_SunGlowPower, 1.0));
                float horizonBand = pow(saturate(1.0 - abs(y)), 6.0);

                color += _SunColor.rgb * (disc * _SunIntensity);
                color += _SunColor.rgb * (glow * _SunGlow);
                color = lerp(color, _SunColor.rgb, saturate(horizonBand * glow * 0.35));

                // Drifting storybook clouds: a cheap 4-octave fbm projected onto the upper dome.
                float upMask = smoothstep(0.015, 0.2, y);
                if (upMask > 0.001)
                {
                    float2 cloudUv = dir.xz / max(y + 0.55, 0.25);
                    cloudUv = (cloudUv * _CloudScale) + float2(_Time.y * _CloudSpeed, _Time.y * _CloudSpeed * 0.35);
                    float density = SkyFbm(cloudUv);
                    float puffs = smoothstep(_CloudCoverage, _CloudCoverage + max(_CloudSoftness, 0.01), density);
                    float belly = smoothstep(_CloudCoverage, _CloudCoverage + max(_CloudSoftness, 0.01) * 1.8, density);
                    float3 cloudShade = lerp(_CloudColor.rgb * 0.8, _CloudColor.rgb, saturate(density * 1.35));
                    cloudShade += _SunColor.rgb * (glow * 0.35);
                    float cloudAlpha = saturate(puffs * upMask * 0.82);
                    color = lerp(color, cloudShade, cloudAlpha);
                    color += _CloudColor.rgb * (belly * 0.04 * upMask);
                }

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
