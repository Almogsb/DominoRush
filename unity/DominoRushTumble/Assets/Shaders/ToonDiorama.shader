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
        // Ground only: 0 none, 1 mottle, 2 sprinkles, 3 glowing veins, 4 paving, 5 brick studs, 6 fallen petals.
        // Course stones: 11 earth, 12 air, 13 fire, 14 water; the colour is the light in the carving, its alpha varies the cracks
        _Pattern("Ground Pattern", Float) = 0
        _PatternColor("Ground Pattern Color", Color) = (1, 1, 1, 1)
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
                half4 _PatternColor;
                half _Pattern;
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
                float3 positionOS : TEXCOORD3;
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
                output.positionOS = input.positionOS.xyz;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            float2 GroundHash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx + q.yz) * q.zy);
            }

            float GroundNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(GroundHash(i).x, GroundHash(i + float2(1, 0)).x, f.x), lerp(GroundHash(i + float2(0, 1)).x, GroundHash(i + float2(1, 1)).x, f.x), f.y);
            }

            // Drawn from the world position, so it is sharp at any resolution and needs no texture.
            half3 GroundPattern(half3 base, float2 p, out half3 glow)
            {
                glow = 0;
                float aa = max(length(fwidth(p)), 0.002);
                half mottle = GroundNoise(p * 0.45) * 0.6 + GroundNoise(p * 1.7) * 0.4;
                half3 c = base * lerp(0.84h, 1.1h, mottle);
                if (_Pattern < 1.5) return c;

                if (_Pattern < 2.5 || _Pattern > 5.5) // sprinkles, petals
                {
                    bool petals = _Pattern > 5.5;
                    float size = petals ? 0.85 : 0.6;
                    float2 cell = floor(p / size);
                    float2 h = GroundHash(cell + 7.0);
                    float2 q = (frac(p / size) - 0.5) * size + (h - 0.5) * size * 0.4;
                    float angle = h.x * 6.283;
                    q = float2(q.x * cos(angle) + q.y * sin(angle), q.y * cos(angle) - q.x * sin(angle));
                    q.x -= clamp(q.x, -0.07, 0.07);
                    float width = petals ? 0.055 : 0.032;
                    half on = (1.0 - smoothstep(width - aa, width + aa, length(q))) * step(0.4, h.y);
                    half3 hue = petals ? _PatternColor.rgb : 0.62 + 0.38 * cos(6.283 * (h.y * 3.0 + float3(0.0, 0.33, 0.67)));
                    return lerp(c, hue, on * 0.9);
                }

                if (_Pattern < 3.5) // veins between the cells of the rock
                {
                    float2 i = floor(p * 0.55);
                    float2 f = frac(p * 0.55);
                    float near = 8.0;
                    float next = 8.0;
                    for (int y = -1; y <= 1; y++)
                    {
                        for (int x = -1; x <= 1; x++)
                        {
                            float2 o = float2(x, y);
                            float2 d = o + GroundHash(i + o) - f;
                            float m = dot(d, d);
                            if (m < near) { next = near; near = m; }
                            else next = min(next, m);
                        }
                    }

                    float edge = sqrt(next) - sqrt(near);
                    half patch = smoothstep(0.42, 0.7, GroundNoise(p * 0.3 + 9.0));
                    half pulse = 0.75 + 0.25 * sin(_Time.y * 1.4 + p.x + p.y);
                    c *= lerp(0.72h, 1.0h, smoothstep(0.0, 0.16, edge));
                    glow = _PatternColor.rgb * (1.0 - smoothstep(0.015, 0.05 + aa, edge)) * patch * pulse * 0.8;
                    return c;
                }

                if (_Pattern < 4.5) // paving with grass in the joints
                {
                    float2 q = p / float2(1.3, 1.0);
                    q.x += 0.5 * fmod(abs(floor(q.y)), 2.0);
                    float2 cell = floor(q);
                    float2 d = abs(frac(q) - 0.5) * float2(1.3, 1.0) - float2(0.65, 0.5) + 0.12;
                    float outside = length(max(d, 0.0)) - 0.085;
                    half3 stone = c * (0.9 + 0.16 * GroundHash(cell).x);
                    return lerp(stone, _PatternColor.rgb * (0.7 + 0.5 * mottle), smoothstep(-aa, aa, outside));
                }

                // studs of a building-brick plate, lit from the upper left
                float2 q = frac(p / 0.7) - 0.5;
                float r = length(q) * 0.7;
                half stud = 1.0 - smoothstep(0.2 - aa, 0.2 + aa, r);
                half rim = smoothstep(0.13, 0.2, r) * stud;
                half side = dot(normalize(q + 0.0001), normalize(float2(-0.6, 0.8)));
                half shade = (1.0 - smoothstep(0.2, 0.3, length(q * 0.7 - float2(0.05, -0.06)))) * (1.0 - stud);
                return base * (1.0 + 0.05 * stud + rim * side * 0.28 - shade * 0.22);
            }

            // Distance to the carved lines of an element, in the stone's own units (0.38 wide, 0.84 high).
            float ElementLines(float2 p)
            {
                const float gap = 0.066;
                if (_Pattern < 11.5) // earth: level layers, cut in from the right edge
                {
                    float y = p.y - 0.06;
                    return length(float2(max(-0.1 - p.x, 0.0), y - gap * clamp(round(y / gap), 0.0, 4.0)));
                }

                if (_Pattern < 12.5) // air: gusts bending over
                {
                    float y = p.y - 0.01 - 0.055 * cos((p.x - 0.03) * 8.5);
                    return length(float2(max(-0.13 - p.x, 0.0), y - gap * clamp(round(y / gap), 0.0, 4.0)));
                }

                if (_Pattern < 13.5) // fire: tongues rising from the foot, the middle ones highest
                {
                    float x = p.x - 0.024 * sin(p.y * 17.0 + 1.0);
                    float column = clamp(round(x / 0.084 - 0.5), -2.0, 1.0) + 0.5;
                    float top = abs(column) < 1.0 ? 0.06 : -0.05;
                    return length(float2(x - column * 0.084, max(p.y - top, 0.0)));
                }

                float wave = p.y + 0.34 - 0.017 * sin(p.x * 33.0); // water: waves running right across
                return abs(wave - gap * clamp(round(wave / gap), 0.0, 4.0));
            }

            // A weathered slab with an element carved in it. Drawn from the shape itself, so it stays sharp up close.
            half3 CarvedStone(half3 base, float3 positionOS, float3 positionWS, inout half3 normalWS, out half3 glow)
            {
                float3 s = positionOS * float3(0.38, 0.84, 0.14);
                float2 p = s.xy;
                float2 flat = p + s.z * float2(0.9, 0.35) + _PatternColor.a * 37.0;
                float aa = max(length(fwidth(flat)), 0.0008);
                float away = ElementLines(p);
                float groove = 1.0 - smoothstep(0.011, 0.018 + aa, away);

                // Cracks run along the borders of large warped cells and fade out over the carved half.
                float2 q = flat * float2(4.2, 3.2) + 0.9 * float2(GroundNoise(flat * 9.0), GroundNoise(flat * 9.0 + 31.0)) + 0.25 * float2(GroundNoise(flat * 30.0), GroundNoise(flat * 30.0 + 17.0));
                float2 i = floor(q);
                float2 f = frac(q);
                float near = 8.0;
                float next = 8.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 o = float2(x, y);
                        float2 d = o + GroundHash(i + o) - f;
                        float m = dot(d, d);
                        if (m < near) { next = near; near = m; }
                        else next = min(next, m);
                    }
                }

                float carvedHalf = _Pattern < 12.5 ? p.y : -p.y;
                float where = smoothstep(0.42, 0.6, GroundNoise(flat * 5.0 + 5.0) + 0.06 - 0.55 * carvedHalf);
                float crack = (1.0 - smoothstep(0.008, 0.04 + aa * 4.0, sqrt(next) - sqrt(near))) * where * (1.0 - groove);

                float grain = GroundNoise(flat * 60.0);
                float blotch = GroundNoise(flat * 9.0);
                float height = (grain * 0.1 - groove - crack * 0.6) * 0.014 * saturate(0.012 / aa);
                float3 dx = ddx(positionWS);
                float3 dy = ddy(positionWS);
                float3 r1 = cross(dy, normalWS);
                float3 r2 = cross(normalWS, dx);
                float det = dot(dx, r1);
                normalWS = normalize(abs(det) * normalWS - sign(det) * (ddx(height) * r1 + ddy(height) * r2));

                half pulse = _Pattern > 12.5 && _Pattern < 13.5 ? 0.85 + 0.15 * sin(_Time.y * 3.0 + p.y * 20.0) : 1.0;
                // Light from deep inside the cut: the walls stay dark.
                glow = _PatternColor.rgb * ((1.0 - smoothstep(0.0, 0.011 + aa, away)) * pulse * 0.42);
                return base * (0.74 + 0.28 * blotch + 0.16 * grain) * (1.0 - 0.8 * groove) * (1.0 - 0.7 * crack);
            }

            half4 ToonForwardFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 glow = 0;
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                half alpha = tex.a * _BaseColor.a;
                half3 normalWS = normalize(input.normalWS);
                if (_Pattern > 10.5) albedo = CarvedStone(albedo, input.positionOS, input.positionWS, normalWS, glow);
                else if (_Pattern > 0.5) albedo = GroundPattern(albedo, input.positionWS.xz, glow);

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
                // Less sky light reaches the foot of a wall: everything sits on the ground instead of floating over it.
                half foot = smoothstep(-0.1, 0.7, input.positionWS.y);
                color *= lerp(1.0h, lerp(0.7h, 1.0h, foot), (1.0h - saturate(normalWS.y)) * realistic);
                color += glow;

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
                half4 _PatternColor;
                half _Pattern;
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
                half4 _PatternColor;
                half _Pattern;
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
                half4 _PatternColor;
                half _Pattern;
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
