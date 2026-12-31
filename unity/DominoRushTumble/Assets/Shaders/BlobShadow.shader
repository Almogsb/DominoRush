Shader "DominoRush/BlobShadow"
{
    Properties
    {
        _Color("Shadow Color", Color) = (0.12, 0.07, 0.24, 0.46)
        _Falloff("Falloff", Range(0.5, 6)) = 2.2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Blob"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex BlobVert
            #pragma fragment BlobFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Falloff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings BlobVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 BlobFrag(Varyings input) : SV_Target
            {
                float2 p = (input.uv * 2.0) - 1.0;
                float r = length(p);
                float a = pow(saturate(1.0 - r), max(_Falloff, 0.5));
                return half4(_Color.rgb, _Color.a * a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
