Shader "DominoRush/Water"
{
    Properties
    {
        [MainColor] _ShallowColor("Shallow Color", Color) = (0.24, 0.82, 0.88, 1)
        _DeepColor("Deep Color", Color) = (0.05, 0.36, 0.66, 1)
        _FoamColor("Foam Color", Color) = (1, 1, 1, 1)
        _SkyColor("Sky Reflection Color", Color) = (0.75, 0.9, 1, 1)
        _WaveScale("Wave Scale", Float) = 0.45
        _WaveSpeed("Wave Speed", Float) = 0.35
        _NormalStrength("Normal Strength", Range(0, 1)) = 0.28
        _FoamScale("Foam Scale", Float) = 1.6
        _FoamSpeed("Foam Speed", Float) = 0.45
        _FoamThreshold("Foam Threshold", Range(0.05, 0.95)) = 0.55
        _FoamSharpness("Foam Sharpness", Range(1, 16)) = 5
        _SpecPower("Specular Power", Range(1, 256)) = 64
        _SpecIntensity("Specular Intensity", Range(0, 4)) = 0.8
        _Alpha("Alpha", Range(0, 1)) = 0.86
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }
        LOD 200

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WaterVert
            #pragma fragment WaterFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                half4 _SkyColor;
                float _WaveScale;
                float _WaveSpeed;
                float _NormalStrength;
                float _FoamScale;
                float _FoamSpeed;
                float _FoamThreshold;
                float _FoamSharpness;
                float _SpecPower;
                float _SpecIntensity;
                float _Alpha;
            CBUFFER_END

            float WaterWaveHeight(float2 p, float t)
            {
                float h = sin(p.x * 0.9 + t * 1.3) * 0.5;
                h += sin(p.y * 1.3 - t * 1.7 + sin(p.x * 0.8 + t * 0.5)) * 0.35;
                h += sin((p.x + p.y) * 1.7 + t * 2.1) * 0.2;
                return h;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WaterVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.uv = input.uv;
                return output;
            }

            half4 WaterFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float t = _Time.y * _WaveSpeed;
                float2 p = input.positionWS.xz * max(_WaveScale, 0.001);
                float h0 = WaterWaveHeight(p, t);

                const float eps = 0.08;
                float hx = WaterWaveHeight(p + float2(eps, 0.0), t);
                float hz = WaterWaveHeight(p + float2(0.0, eps), t);
                float3 normalWS = normalize(float3((h0 - hx) * _NormalStrength / eps, 1.0, (h0 - hz) * _NormalStrength / eps));

                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                float ft = _Time.y * _FoamSpeed;
                float2 flow = float2(0.35, 0.2) * ft;
                float2 uvA = input.positionWS.xz * (_FoamScale * 0.5) + flow; // world space: one foam size however large the plane is
                float2 uvB = input.positionWS.xz * (_FoamScale * 0.85) - flow * 0.6;
                float nA = WaterWaveHeight(uvA, ft);
                float nB = WaterWaveHeight(uvB + 4.2, ft * 1.3);
                float ridge = saturate(1.0 - abs(nA * 0.6 + nB * 0.4));
                float ridgeSharp = pow(max(ridge, 0.0001), max(_FoamSharpness, 0.001));
                float foam = saturate((ridgeSharp - (1.0 - _FoamThreshold)) / max(_FoamThreshold, 0.001));

                float depthMix = saturate(0.5 + 0.45 * h0);
                float3 waterColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthMix);

                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 4.0);
                waterColor = lerp(waterColor, _SkyColor.rgb, fresnel * 0.5);
                waterColor = lerp(waterColor, _FoamColor.rgb, foam * 0.35);

                Light mainLight = GetMainLight();
                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                float spec = pow(saturate(dot(normalWS, halfVec)), max(_SpecPower, 1.0)) * _SpecIntensity;
                waterColor += mainLight.color * (spec * (1.0 - foam * 0.6));

                float alpha = saturate(lerp(_Alpha, 1.0, foam));
                return half4(waterColor, alpha);
            }
            ENDHLSL
        }
    }

    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
