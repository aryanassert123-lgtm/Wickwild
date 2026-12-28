Shader "Wickwild/Toon Drop"
{
    // A block lying in the world as an item. It carries exactly the pattern of the real block, only fixed to the block
    // instead of to the world, so it can turn. Edges of light, a passing shine and a glowing outline set it apart.
    // The block numbers (soil, bevel, light) are copied from the world's own material.
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        _SoilColor ("Soil Under Moss", Color) = (0.46,0.38,0.72,1)
        _LightTint ("Light Tint", Color) = (1,0.97,0.88,1)
        _ShadowTint ("Shadow Tint", Color) = (0.42,0.42,0.72,1)
        _BandSoftness ("Band Softness", Range(0.005,0.3)) = 0.05
        _RimColor ("Rim Color", Color) = (1,0.85,0.7,1)
        _RimPower ("Rim Power", Range(1,8)) = 4
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
        _OutlineColor ("Outline Color", Color) = (0.16,0.11,0.27,1)
        _OutlineWidth ("Outline Width", Range(0,0.1)) = 0.03
        _OutlineReach ("Outline Reach", Float) = 100000
        _BlockMode ("Is Block Mesh", Float) = 1
        _BevelWidth ("Rounded Edge Width", Range(0.01,0.3)) = 0.11
        _BevelStrength ("Rounded Edge Strength", Range(0,2)) = 0.9
        _WindStrength ("Wind Strength", Range(0,0.4)) = 0.1
        _Dissolve ("Dissolve", Range(0,1)) = 0
        [HDR] _DissolveColor ("Dissolve Glow", Color) = (3,1.5,0.35,1)
    }

    HLSLINCLUDE
    #include "Assets/Wickwild/Shaders/ToonCommon.hlsl"
    half4 _DropTint; // the light around it
    float4 _DropLife; // x: 0 to 1 while it is woven, y: its own number, for the rhythm

    // Little cubes of the block appear one after another. Returns how fresh this one is.
    half Weave(float3 p)
    {
        float3 cell = floor(p * 7.99);
        half late = Hash21(cell.xy + cell.z * 7.31 + 0.5);
        clip(_DropLife.x * 1.05 - late);
        return (1 - smoothstep(0, 0.25, _DropLife.x * 1.05 - late)) * step(_DropLife.x, 0.999);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }

        Pass
        {
            Name "Drop"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 normalOS   : NORMAL;
                half4  color      : COLOR;
                float4 uv0        : TEXCOORD0;
                float4 edges      : TEXCOORD1;
                float3 smoothNormal : TEXCOORD2;
            };
            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                half3  normalOS    : TEXCOORD1; // for light, rounded on leaves and wood
                float4 uv0         : TEXCOORD2;
                nointerpolation half4 edges : TEXCOORD3;
                half4  color       : TEXCOORD4; // a: fog
                float4 shadowCoord : TEXCOORD5;
                float3 place       : TEXCOORD6; // 0 to 1 inside the block
                nointerpolation half3 face : TEXCOORD7;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv0 = v.uv0;
                o.edges = v.edges;
                o.face = v.normalOS.xyz;
                o.normalOS = v.normalOS.xyz;
                if (IsRound(v.uv0.z)) o.normalOS = normalize(v.normalOS.xyz * 0.25 + normalize(v.smoothNormal + v.normalOS.xyz * 0.01));
                o.color = half4(v.color.rgb, ComputeFogFactor(o.positionCS.z));
                o.shadowCoord = VertexShadowCoord(o.positionWS);
                o.place = v.positionOS.xyz + 0.5;
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                half fresh = Weave(i.place);
                float id = i.uv0.z;
                float2 uv = i.uv0.xy;
                half3 n = normalize(i.normalOS), face = i.face, albedo = _BaseColor.rgb * i.color.rgb, glow = 0;
                bool isRound = IsRound(id), plant = id > ID_SPRIG - 0.5;

                // ---- the same patterns as in ToonWorld, on the axes of the block itself
                half3 an = abs(face);
                half3 uDir = an.x > 0.5 ? half3(0,0,1) : half3(1,0,0);
                half3 vDir = an.y > 0.5 ? half3(0,0,1) : half3(0,1,0);
                float3 p = i.place;
                float2 plane = an.x > 0.5 ? p.zy : (an.y > 0.5 ? p.xz : p.xy);
                half noise = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, plane * 0.044 + face.xy * 0.37).r;
                half patchTone = smoothstep(0.47, 0.53, noise);
                albedo *= 0.93 + 0.12 * patchTone;
                if (id < 1.5 && id > 0.5)
                {
                    if (face.y > 0.5)
                    {
                        float2 g = plane * 3.0;
                        half2 d = abs(frac(g) - 0.5);
                        half luck = step(0.84, Hash21(floor(g)));
                        if (id > 1.05) glow += luck * step(d.x + d.y, 0.1) * 0.5;
                        else albedo *= 1 + 0.22 * luck * step(d.x, 0.09) * step(d.y, 0.3);
                    }
                    else
                    {
                        float x = plane.x * 2.5;
                        half len = 0.26 + 0.24 * Hash21(float2(floor(x), 3.1));
                        half w = abs(frac(x) * 2 - 1);
                        half scallop = len - w * w * w * 0.16;
                        half depth = face.y < -0.5 ? 1 : 1 - uv.y;
                        half3 soil = _SoilColor.rgb * (0.92 + 0.16 * patchTone);
                        soil *= lerp(0.68, 1, smoothstep(scallop, scallop + 0.13, depth));
                        albedo = depth > scallop ? soil : albedo;
                    }
                }
                else if (id < 2.5 && id > 1.5)
                {
                    if (id > 2.43)
                    {
                        half a = abs(frac(plane.x * 0.55 + plane.y * 0.3 + noise * 2.1) - 0.5), b = abs(frac(plane.y * 0.6 - plane.x * 0.25 - noise * 1.7) - 0.5);
                        half crust = smoothstep(0.07, 0.17, min(a, b)) * 0.8;
                        glow += albedo * (1 - crust) * (0.85 + 0.25 * sin(_Time.y * 1.1 + noise * 9)) * 0.95;
                        albedo *= 1 - 0.75 * crust;
                    }
                    else albedo *= StonePattern(plane, noise, id - 2);
                }
                else if (id < 3.6 && id > 3.45) albedo *= PlankPattern(plane);
                else if (id < 3.5 && id > 2.5)
                {
                    if (id > 3.15 && id < 3.25)
                    {
                        float2 g = plane * 1.3;
                        half2 c = frac(g) - 0.5;
                        half r = 0.14 + 0.22 * Hash21(floor(g) + 7.7);
                        half spot = dot(c, c) < r * r ? 1 : 0;
                        glow += albedo * (face.y < -0.5 ? 0.85 : 0.28) + spot * half3(0.35, 0.5, 0.42);
                    }
                    else albedo *= LeafPattern(plane, id - 3);
                }
                else if (id < 0.5 && id > 0.05) albedo *= WoodPattern(plane, face.y, noise, id);
                else if (id < 4.5 && id > 3.5) glow += albedo * (frac((plane.x + plane.y) * 0.9) < 0.3 ? 1.5 : 0.75);
                if (id > 5.25) glow += albedo * 1.1;
                half4 e = isRound || plant ? 0 : saturate(1 - half4(uv.x, 1 - uv.x, uv.y, 1 - uv.y) / _BevelWidth) * i.edges;
                n = normalize(n + (uDir * (e.y - e.x) + vDir * (e.w - e.z)) * _BevelStrength);

                // ---- light: like the world, but never dark
                half3 nWS = normalize(TransformObjectToWorldNormal(n));
                Light sun = GetMainLight();
                half shadow = smoothstep(0.2, 0.7, SunShadow(i.shadowCoord, i.positionWS));
                half lit = ToonBand(saturate(dot(nWS, sun.direction)) * shadow, _BandSoftness);
                half3 light = lerp(_ShadowTint.rgb * (0.88 + 0.12 * nWS.y) * (1 - 0.5 * _WickNight.a), _LightTint.rgb * sun.color, lit);
                light = max(light + LampLight(i.positionWS, nWS), 0.62) + 0.10;

                // ---- its own light
                float t = _Time.y + _DropLife.y * 6.3;
                half breath = 0.75 + 0.25 * sin(t * 2.6);
                half3 tint = _DropTint.rgb;
                if (!plant && !isRound)
                {
                    // Threads of light along the edges, with a brighter piece running round.
                    float2 q = floor(uv * 16) / 16 + 0.03125;
                    half line_ = 1 - smoothstep(0.05, 0.07, min(min(q.x, 1 - q.x), min(q.y, 1 - q.y)));
                    half run = smoothstep(0.80, 0.98, frac((p.x + p.y * 1.7 + p.z) * 0.32 - t * 0.38));
                    glow += tint * line_ * (0.42 * breath + 1.1 * run);
                }
                // A shine that passes over in small steps.
                float s = frac((floor(p.x * 12) + floor(p.y * 12) + floor(p.z * 12)) / 36 * 0.8 - t * 0.27);
                glow += (tint * 0.5 + 0.35) * smoothstep(0.90, 0.92, s) * (1 - smoothstep(0.98, 1, s)) * 0.55;
                half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half rim = pow(1 - saturate(abs(dot(nWS, view))), 3);
                glow += tint * smoothstep(0.30, 0.42, rim) * (plant ? 0.25 : 0.40) * breath;
                glow += half3(1.0, 0.75, 0.35) * fresh * 2.2;

                return half4(MixFog(albedo * light + glow, i.color.a), 1);
            }
            ENDHLSL
        }

        Pass
        {
            // Instead of the dark ink of the world: a line of light that breathes.
            Name "LightOutline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv0 : TEXCOORD0; float3 smoothNormal : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; float3 place : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                if (v.uv0.z > ID_SPRIG - 0.5) return o; // blades of grass are too thin for one
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float far = distance(ws, _WorldSpaceCameraPos);
                float breath = 0.8 + 0.2 * sin((_Time.y + _DropLife.y * 6.3) * 2.6);
                ws += TransformObjectToWorldDir(v.smoothNormal + v.normalOS * 0.001) * clamp(0.010 + far * 0.0032, 0.014, 0.06) * breath;
                o.positionCS = TransformWorldToHClip(ws);
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.place = v.positionOS.xyz + 0.5;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                Weave(i.place);
                half up = saturate(i.place.y);
                return half4(MixFog(_DropTint.rgb * lerp(0.85, 1.35, up), i.fog), 1);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 Vert(Attributes v) : SV_POSITION
            {
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(ws, TransformObjectToWorldNormal(v.normalOS), _LightDirection)));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 place : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.place = v.positionOS.xyz + 0.5;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { Weave(i.place); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
