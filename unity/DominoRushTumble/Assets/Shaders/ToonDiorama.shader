Shader "DominoRush/ToonDiorama"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _BandThresholds("Band Thresholds (low, high)", Vector) = (0.25, 0.6, 0, 0)
        _BandSoftness("Band Softness", Range(0.001, 0.25)) = 0.03
        _ShadowTint("Shadow Tint", Color) = (0.55, 0.62, 0.85, 1)
        _ShadowStrength("Shadow Tint Strength", Range(0, 1)) = 0.65
        _AmbientStrength("Ambient Strength", Range(0, 2)) = 0.6
        _RimColor("Rim Color", Color) = (1, 0.95, 0.8, 1)
        _RimPower("Rim Power", Range(0.5, 8)) = 3.5
        _RimStrength("Rim Strength", Range(0, 2)) = 0.5
        _SpecColor("Gloss Color", Color) = (1, 0.98, 0.9, 1)
        _SpecPower("Gloss Power", Range(4, 160)) = 32
        _SpecStrength("Gloss Strength", Range(0, 2)) = 0
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionStrength("Emission Strength", Range(0, 8)) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        _OutlineColor("Outline Color", Color) = (0.17, 0.09, 0.22, 1)
        _OutlineWidth("Outline Width (screen)", Range(0, 0.02)) = 0.0032
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "SimpleLit"
            "IgnoreProjector" = "True"
            "Queue" = "Geometry"
        }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ToonForwardVert
            #pragma fragment ToonForwardFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _BandThresholds;
                half4 _ShadowTint;
                half4 _RimColor;
                half4 _SpecColor;
                half4 _EmissionColor;
                half _BandSoftness;
                half _ShadowStrength;
                half _AmbientStrength;
                half _RimPower;
                half _RimStrength;
                half _SpecPower;
                half _SpecStrength;
                half _EmissionStrength;
                half _Cull;
                half4 _OutlineColor;
                half _OutlineWidth;
            CBUFFER_END

            // Global look switch: 0 = banded toon, 1 = smooth physically-plausible shading (set by GreyboxGame).
            float _DominoRealistic;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ToonForwardVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 ToonForwardFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                half alpha = tex.a * _BaseColor.a;

                half3 normalWS = normalize(input.normalWS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndl = dot(normalWS, mainLight.direction);
                half soft = max(_BandSoftness, 0.001h);
                half threshold0 = _BandThresholds.x;
                half threshold1 = _BandThresholds.y;

                half band0 = smoothstep(threshold0 - soft, threshold0 + soft, ndl);
                half band1 = smoothstep(threshold1 - soft, threshold1 + soft, ndl);
                half band = saturate(0.5h * band0 + 0.5h * band1);
                half realistic = saturate(_DominoRealistic);
                band = lerp(band, saturate(ndl), realistic); // smooth Lambert falloff instead of two bands

                half castShadow = mainLight.shadowAttenuation;
                half lit = band * lerp(lerp(0.4h, 0.0h, realistic), 1.0h, castShadow);

                half3 shadowTint = lerp(half3(1.0h, 1.0h, 1.0h), _ShadowTint.rgb, _ShadowStrength * (1.0h - realistic));
                half3 ambient = SampleSH(normalWS) * _AmbientStrength;
                half3 shadowMix = lerp(shadowTint, half3(1.0h, 1.0h, 1.0h), saturate(band * castShadow));

                half3 color = albedo * (mainLight.color * (lit * mainLight.distanceAttenuation) + ambient * shadowMix * 0.85h);

                half rim = pow(1.0h - saturate(dot(normalWS, viewDirWS)), max(_RimPower, 0.001h));
                half rimLit = saturate(ndl * 0.5h + 0.5h) * castShadow;
                color += _RimColor.rgb * (rim * _RimStrength * rimLit * (1.0h - realistic));
                // Realistic look: Fresnel sky reflection at grazing angles in place of the painted rim.
                color += SampleSH(reflect(-viewDirWS, normalWS)) * (rim * 0.35h * realistic * _SpecStrength);

                half3 halfDir = normalize(mainLight.direction + viewDirWS);
                half gloss = pow(saturate(dot(normalWS, halfDir)), max(_SpecPower, 1.0h) * lerp(1.0h, 3.0h, realistic)) * _SpecStrength * lerp(band0, saturate(ndl * 4.0h), realistic) * castShadow;
                color += _SpecColor.rgb * mainLight.color * gloss;

                color += _EmissionColor.rgb * _BaseColor.rgb * _EmissionStrength;

                return half4(color, alpha);
            }
            ENDHLSL
        }

        // Ink outline: back faces pushed out in screen space, so the line keeps one width at any distance.
        // _DominoOutline is a global switch (0 on low-end phones, where the extra pass is not worth it).
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _BandThresholds;
                half4 _ShadowTint;
                half4 _RimColor;
                half4 _SpecColor;
                half4 _EmissionColor;
                half _BandSoftness;
                half _ShadowStrength;
                half _AmbientStrength;
                half _RimPower;
                half _RimStrength;
                half _SpecPower;
                half _SpecStrength;
                half _EmissionStrength;
                half _Cull;
                half4 _OutlineColor;
                half _OutlineWidth;
            CBUFFER_END

            float _DominoOutline;

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            OutlineVaryings OutlineVert(OutlineAttributes input)
            {
                OutlineVaryings output = (OutlineVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float4 clip = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float2 dir = mul((float3x3)UNITY_MATRIX_VP, normalWS).xy;
                float len = length(dir);
                dir = len > 0.0001 ? dir / len : float2(0, 0);
                dir.x *= _ScreenParams.y / _ScreenParams.x;
                float width = _OutlineWidth * _DominoOutline;
                clip.xy += dir * width * clip.w * 2.0;
                // Width 0 collapses the shell so it costs no fill.
                output.positionCS = width > 0.0 ? clip : float4(0, 0, 0, 0);
                return output;
            }

            half4 OutlineFrag(OutlineVaryings input) : SV_Target
            {
                return half4(_OutlineColor.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _BandThresholds;
                half4 _ShadowTint;
                half4 _RimColor;
                half4 _SpecColor;
                half4 _EmissionColor;
                half _BandSoftness;
                half _ShadowStrength;
                half _AmbientStrength;
                half _RimPower;
                half _RimStrength;
                half _SpecPower;
                half _SpecStrength;
                half _EmissionStrength;
                half _Cull;
                half4 _OutlineColor;
                half _OutlineWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                positionCS = ApplyShadowClamping(positionCS);
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return half4(0, 0, 0, 0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ZTest LEqual
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthPassVertex
            #pragma fragment DepthPassFragment

            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _BandThresholds;
                half4 _ShadowTint;
                half4 _RimColor;
                half4 _SpecColor;
                half4 _EmissionColor;
                half _BandSoftness;
                half _ShadowStrength;
                half _AmbientStrength;
                half _RimPower;
                half _RimStrength;
                half _SpecPower;
                half _SpecStrength;
                half _EmissionStrength;
                half _Cull;
                half4 _OutlineColor;
                half _OutlineWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthPassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthPassFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }

    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
