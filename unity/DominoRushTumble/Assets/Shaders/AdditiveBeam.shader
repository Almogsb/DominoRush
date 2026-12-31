Shader "DominoRush/AdditiveBeam"
{
    Properties
    {
        [HDR] _BeamColor("Beam Color", Color) = (1, 0.85, 0.45, 1)
        _Intensity("Intensity", Range(0, 8)) = 1.5
        _CoreWidth("Core Width", Range(0.01, 1)) = 0.3
        _EdgePower("Edge Falloff Power", Range(0.5, 8)) = 2.2
        _LengthFade("Length Fade (start, end)", Vector) = (0.12, 0.35, 0, 0)
        _ScrollSpeed("UV Scroll Speed", Vector) = (0, -0.5, 0, 0)
        _PulseScale("Pulse Scale", Float) = 5
        _PulseSpeed("Pulse Speed", Float) = 4
        _Pulse("Pulse Amount", Range(0, 1)) = 0.25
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
        LOD 100

        Pass
        {
            Name "BeamForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex BeamVert
            #pragma fragment BeamFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                float4 _LengthFade;
                float4 _ScrollSpeed;
                float _Intensity;
                float _CoreWidth;
                float _EdgePower;
                float _PulseScale;
                float _PulseSpeed;
                float _Pulse;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings BeamVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 BeamFrag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float across = saturate(abs(uv.x * 2.0 - 1.0));
                float falloff = pow(saturate(1.0 - across), max(_EdgePower, 0.001));

                float coreWidth = max(_CoreWidth, 0.001);
                float core = saturate(1.0 - across / coreWidth);
                core *= core;

                float startFade = smoothstep(0.0, max(_LengthFade.x, 0.0001), uv.y);
                float endFade = smoothstep(0.0, max(_LengthFade.y, 0.0001), 1.0 - uv.y);

                float2 scrolled = uv + _ScrollSpeed.xy * _Time.y;
                float ripple = 0.5 + 0.5 * sin(scrolled.y * _PulseScale * 6.2831853 + _Time.y * _PulseSpeed - uv.x * 4.0);
                float pulse = lerp(1.0 - _Pulse, 1.0, ripple);

                float shape = (falloff + core * 0.8) * pulse * startFade * endFade;
                float alpha = saturate(shape * _BeamColor.a * input.color.a);

                float3 color = _BeamColor.rgb * input.color.rgb * (_Intensity * (falloff + core * 0.8) * pulse * startFade * endFade);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
