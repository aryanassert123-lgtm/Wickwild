Shader "Wickwild/Toon World"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [MainTexture] [NoScaleOffset] _BaseMap ("Texture (characters)", 2D) = "white" {}
        _SoilColor ("Soil Under Moss", Color) = (0.46,0.38,0.72,1)
        [Header(Light)]
        _LightTint ("Light Tint", Color) = (1,0.97,0.88,1)
        _ShadowTint ("Shadow Tint", Color) = (0.42,0.42,0.72,1)
        _BandSoftness ("Band Softness", Range(0.005,0.3)) = 0.05
        [Header(Rim and Glow)]
        _RimColor ("Rim Color", Color) = (1,0.85,0.7,1)
        _RimPower ("Rim Power", Range(1,8)) = 4
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
        [Header(Outline)]
        _OutlineColor ("Outline Color", Color) = (0.16,0.11,0.27,1)
        _OutlineWidth ("Outline Width", Range(0,0.1)) = 0.03
        _OutlineReach ("Outline Reach", Float) = 100000
        [Header(Blocks)]
        [Toggle] _BlockMode ("Is Block Mesh", Float) = 0
        _BevelWidth ("Rounded Edge Width", Range(0.01,0.3)) = 0.11
        _BevelStrength ("Rounded Edge Strength", Range(0,2)) = 0.9
        _WindStrength ("Wind Strength", Range(0,0.4)) = 0.1
        [Header(Dissolve)]
        _Dissolve ("Dissolve", Range(0,1)) = 0
        [HDR] _DissolveColor ("Dissolve Glow", Color) = (3,1.5,0.35,1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_local _ _DISSOLVE
            #include "ToonCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 normalOS   : NORMAL;    // w: light from crystals nearby (blocks only)
                half4  color      : COLOR;
                float4 uv0        : TEXCOORD0; // xy face uv, z material id, w ambient occlusion
                float4 edges      : TEXCOORD1; // open edges: -u +u -v +v
                float3 smoothNormal : TEXCOORD2; // away from the blocks around this corner
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                half4  normalWS    : TEXCOORD1; // w: light from crystals
                float4 uv0         : TEXCOORD2;
                nointerpolation half4 edges : TEXCOORD3;
                half4  color       : TEXCOORD4; // a: fog
                float4 shadowCoord : TEXCOORD5;
                #if defined(_DISSOLVE)
                float3 dissolve    : TEXCOORD6;
                #endif
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.uv0);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = half4(TransformObjectToWorldNormal(v.normalOS.xyz), v.normalOS.w);
                o.uv0 = v.uv0;
                o.edges = v.edges;
                if (_BlockMode > 0.5 && IsRound(v.uv0.z))
                {
                    // Round things have no hard edges: the face direction travels in their place, for the pattern.
                    o.edges = half4(o.normalWS.xyz * 0.5 + 0.5, 0);
                    o.normalWS.xyz = normalize(o.normalWS.xyz * 0.25 + TransformObjectToWorldDir(v.smoothNormal + v.normalOS.xyz * 0.01));
                }
                o.color = half4(v.color.rgb, ComputeFogFactor(o.positionCS.z));
                o.shadowCoord = VertexShadowCoord(o.positionWS);
                o.shadowCoord.w = v.color.a; // daylight: 1 outside, 0 deep in a cave
                #if defined(_DISSOLVE)
                o.dissolve = DissolvePosition(v.positionOS.xyz);
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS.xyz);
                half3 albedo = _BaseColor.rgb;
                half3 glow = _EmissionColor.rgb;
                half ao = 1, rim = 0, day = 1, crystal = 0;
                #if defined(_DISSOLVE)
                glow += _DissolveColor.rgb * DissolveEdge(i.dissolve);
                #endif

                Light sun = GetMainLight();
                half shadow = smoothstep(0.2, 0.7, SunShadow(i.shadowCoord, i.positionWS));

                UNITY_BRANCH
                if (_BlockMode > 0.5)
                {
                    float id = i.uv0.z;
                    float2 uv = i.uv0.xy;
                    ao = i.uv0.w;
                    day = smoothstep(0.0, 0.7, i.shadowCoord.w);
                    crystal = i.normalWS.w;
                    albedo *= i.color.rgb;

                    // Faces are axis aligned, so the pattern plane is just two world axes.
                    bool isRound = IsRound(id);
                    half3 face = isRound ? i.edges.xyz * 2 - 1 : n;
                    half3 an = abs(face);
                    half3 uDir = an.x > 0.5 ? half3(0,0,1) : half3(1,0,0);
                    half3 vDir = an.y > 0.5 ? half3(0,0,1) : half3(0,1,0);
                    float2 plane = an.x > 0.5 ? i.positionWS.zy : (an.y > 0.5 ? i.positionWS.xz : i.positionWS.xy);

                    // Broad two-tone patches keep flat areas from looking empty.
                    half noise = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, plane * 0.044 + face.xy * 0.37).r;
                    half patchTone = smoothstep(0.47, 0.53, noise);
                    albedo *= 0.93 + 0.12 * patchTone;

                    UNITY_BRANCH
                    if (id < 1.5 && id > 0.5) // moss
                    {
                        UNITY_BRANCH
                        if (n.y > 0.5)
                        {
                            // Little painted dashes scattered over the top.
                            float2 g = plane * 3.0;
                            half2 d = abs(frac(g) - 0.5);
                            half luck = step(0.84, Hash21(floor(g)));
                            // Snow glitters instead.
                            UNITY_BRANCH
                            if (id > 1.05) glow += luck * step(d.x + d.y, 0.1) * 0.5 * step(0.4, frac(luck + _Time.y * 0.3 + Hash21(floor(g) + 3.3)));
                            else albedo *= 1 + 0.22 * luck * step(d.x, 0.09) * step(d.y, 0.3);
                        }
                        else
                        {
                            // Moss hangs over the soil in soft scallops.
                            float x = plane.x * 2.5;
                            half len = 0.26 + 0.24 * Hash21(float2(floor(x), 3.1));
                            half w = abs(frac(x) * 2 - 1);
                            half scallop = len - w * w * w * 0.16;
                            half depth = n.y < -0.5 ? 1 : 1 - uv.y;
                            half3 soil = _SoilColor.rgb * (0.92 + 0.16 * patchTone);
                            soil *= lerp(0.68, 1, smoothstep(scallop, scallop + 0.13, depth));
                            albedo = depth > scallop ? soil : albedo;
                        }
                    }
                    else UNITY_BRANCH if (id < 2.5 && id > 1.5) // stone
                        {
                        UNITY_BRANCH
                        if (id > 2.43) // magma: dark crust over a slow glow
                        {
                            half a = abs(frac(plane.x * 0.55 + plane.y * 0.3 + noise * 2.1) - 0.5), b = abs(frac(plane.y * 0.6 - plane.x * 0.25 - noise * 1.7) - 0.5);
                            half crust = smoothstep(0.07, 0.17, min(a, b)) * 0.8;
                            half pulse = 0.85 + 0.25 * sin(_Time.y * 1.1 + noise * 9);
                            glow += albedo * (1 - crust) * pulse * 0.95;
                            albedo *= 1 - 0.75 * crust;
                        }
                        else albedo *= StonePattern(plane, noise, id - 2);
                    }
                    else UNITY_BRANCH if (id < 3.6 && id > 3.45) albedo *= PlankPattern(plane);
                    else UNITY_BRANCH if (id < 3.5 && id > 2.5) // leaves
                    {
                        UNITY_BRANCH
                        if (id > 3.15 && id < 3.25) // glowing mushroom cap with pale spots
                        {
                            float2 g = plane * 1.3;
                            half2 c = frac(g) - 0.5;
                            half r = 0.14 + 0.22 * Hash21(floor(g) + 7.7);
                            half spot = dot(c, c) < r * r ? 1 : 0;
                            glow += albedo * (face.y < -0.5 ? 0.85 : 0.28) + spot * half3(0.35, 0.5, 0.42);
                        }
                        else albedo *= LeafPattern(plane, id - 3);
                    }
                    else UNITY_BRANCH if (id < 0.5 && id > 0.05) // wood
                        albedo *= WoodPattern(plane, face.y, noise, id);
                    else UNITY_BRANCH if (id < 4.5 && id > 3.5) // crystal
                        glow += albedo * (frac((plane.x + plane.y) * 0.9) < 0.3 ? 1.5 : 0.75);

                    // Bend the normal near open edges so hard cubes shade like soft, rounded ones.
                    if (id > 5.25) glow += albedo * 1.1; // glowing plants
                    half4 e = isRound ? 0 : saturate(1 - half4(uv.x, 1 - uv.x, uv.y, 1 - uv.y) / _BevelWidth) * i.edges;
                    n = normalize(n + (uDir * (e.y - e.x) + vDir * (e.w - e.z)) * _BevelStrength);
                }
                else
                {
                    albedo *= SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv0.xy).rgb;
                    half facing = saturate(dot(n, GetWorldSpaceNormalizeViewDir(i.positionWS)));
                    rim = smoothstep(0.35, 0.45, pow(1 - facing, _RimPower)) * 0.55;
                }

                half lit = ToonBand(saturate(dot(n, sun.direction)) * shadow, _BandSoftness);
                half aoStep = 0.62 + 0.38 * smoothstep(0.1, 0.95, ao);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    aoStep *= lerp(0.6, 1.0, SampleAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)));
                #endif

                // Deep in a cave it is as dark by day as at night.
                half outside = day * (1 - 0.75 * _WickNight.a);
                half3 light = lerp(_ShadowTint.rgb * (1 - _WickNight.rgb * day) * (0.88 + 0.12 * n.y), _LightTint.rgb * sun.color, lit) * aoStep * lerp(0.3, 1, day);
                light += LampLight(i.positionWS, n) * (2.2 - 1.2 * outside + 0.3 * _WickNight.a * day) * lerp(1, half3(1.05, 0.86, 0.66), _WickNight.a * day); // a lamp means more in the dark
                light += half3(0.3, 0.85, 1) * (smoothstep(0.06, 0.12, crystal) * 0.22 + smoothstep(0.28, 0.34, crystal) * 0.25 + smoothstep(0.6, 0.66, crystal) * 0.3);
                UNITY_BRANCH
                if (_WickWater.y > 0.5) light += WaterLight(i.positionWS, n.y);

                UNITY_BRANCH
                if (_WickPulse.w > 0 && _BlockMode > 0.5) glow += PulseLight(i.positionWS, normalize(i.normalWS.xyz));

                half3 color = albedo * (light + _RimColor.rgb * rim * (0.25 + 0.75 * lit) * (1 - 0.7 * _WickNight.a)) + glow;
                return half4(MixFog(color, i.color.a), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "InkOutline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_local _ _DISSOLVE
            #include "ToonCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 uv0        : TEXCOORD0;
                float3 smoothNormal : TEXCOORD2; // averaged corner direction, closes the shell on cubes
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fog : TEXCOORD0;
                #if defined(_DISSOLVE)
                float3 dissolve : TEXCOORD1;
                #endif
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                bool block = _BlockMode > 0.5;
                if (block && v.uv0.z > ID_SPRIG - 0.5)
                    return o; // sprigs have no ink line

                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 dir = block ? v.smoothNormal * 1.4 : TransformObjectToWorldNormal(v.normalOS);
                // Grow a little with distance so the line keeps a similar weight, then stop.
                float dist = distance(ws, _WorldSpaceCameraPos);
                ws += dir * _OutlineWidth * clamp(dist * 0.12, 0.14, 2.2) * saturate((_OutlineReach - dist) * 0.05);
                o.positionCS = TransformWorldToHClip(ws);
                o.fog = ComputeFogFactor(o.positionCS.z);
                #if defined(_DISSOLVE)
                o.dissolve = DissolvePosition(v.positionOS.xyz);
                #endif
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 color = _OutlineColor.rgb;
                #if defined(_DISSOLVE)
                color += _DissolveColor.rgb * DissolveEdge(i.dissolve);
                #endif
                return half4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "ToonCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv0 : TEXCOORD0; };

            float4 Vert(Attributes v) : SV_POSITION
            {
                float3 ws = ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.uv0);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 toLight = normalize(_LightPosition - ws);
                #else
                    float3 toLight = _LightDirection;
                #endif
                float3 nws = TransformObjectToWorldNormal(v.normalOS);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(ws, nws, toLight)));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ToonCommon.hlsl"
            struct Attributes { float4 positionOS : POSITION; float4 uv0 : TEXCOORD0; };
            float4 Vert(Attributes v) : SV_POSITION
            {
                return TransformWorldToHClip(ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.uv0));
            }
            half4 Frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ToonCommon.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv0 : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.uv0));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
