#ifndef WICKWILD_TOON_COMMON
#define WICKWILD_TOON_COMMON

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Every pass shares this buffer so the SRP Batcher can batch the material.
CBUFFER_START(UnityPerMaterial)
    half4 _BaseColor;
    half4 _SoilColor;
    half4 _ShadowTint;
    half4 _LightTint;
    half4 _RimColor;
    half4 _OutlineColor;
    half4 _EmissionColor;
    float _OutlineWidth;
    float _OutlineReach;
    float _RimPower;
    float _BevelWidth;
    float _BevelStrength;
    float _BandSoftness;
    float _BlockMode;
    float _WindStrength;
    float _Dissolve;
    half4 _DissolveColor;
CBUFFER_END

// Material ids written by BlockWorld.cs into uv0.z
#define ID_SPRIG   5

float Hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}


// Leaves (3 to 3.4) and wood (0.1 to 0.4) are drawn with soft, rounded light.
bool IsRound(float id) { return (id > 0.05 && id < 0.5) || (id > 2.95 && id < 3.45); }

// Rows of overlapping leaves, each with its own shade and a dark line where the next one lies on top.
half LeafPattern(float2 plane, half kind)
{
    float2 g = plane * (kind > 0.25 ? float2(5.0, 1.6) : kind > 0.05 ? float2(6.0, 3.2) : float2(3.2, 3.6));
    float row = floor(g.y);
    g.x += row * 0.5 + 0.25 * Hash21(float2(row, 1.7));
    half2 c = half2(abs(frac(g.x) - 0.5) * 2, frac(g.y));
    bool lower = c.y < c.x * c.x * 0.55; // under the tip of the leaf above
    half shade = Hash21(float2(floor(g.x), lower ? row - 1 : row) + 5.1);
    half edge = smoothstep(0.0, 0.14, abs(c.y - c.x * c.x * 0.55));
    return (0.86 + 0.26 * shade) * lerp(0.74, 1, edge);
}

half StonePattern(float2 p, half noise, half kind)
{
    UNITY_BRANCH
    if (kind < 0.05) return frac(p.y * 1.4 + noise * 0.9) > 0.16 ? 1.0 : 0.88; // plain layers
    if (kind < 0.15) // ice-blue: long slanted cracks
    {
        half a = abs(frac(p.x * 0.45 + p.y * 0.8 + noise * 1.6) - 0.5), b = abs(frac(p.x * 0.9 - p.y * 0.35 - noise * 1.2) - 0.5);
        return min(a, b) < 0.03 ? 1.25 : a < 0.16 ? 1.07 : 0.97;
    }
    if (kind < 0.25) // dark: rough pebbles
    {
        float2 g = p * 2.2 + float2(noise, -noise) * 0.8;
        half2 c = frac(g) - 0.5;
        half r = 0.3 + 0.16 * Hash21(floor(g));
        return dot(c, c) < r * r ? 1.0 + 0.22 * Hash21(floor(g) + 2.3) : 0.8;
    }
    if (kind < 0.35) // desert: many thin, wavy bands
    {
        float y = p.y * 2.6 + noise * 1.1 + sin(p.x * 0.7) * 0.12;
        return (0.88 + 0.24 * Hash21(float2(floor(y), 4.4))) * (frac(y) < 0.12 ? 0.86 : 1);
    }
    float2 g = float2(p.x * 0.9, p.y * 1.5); // red: big broken bricks
    g.x += floor(g.y) * 0.5 + noise * 0.3;
    half2 c = abs(frac(g) - 0.5);
    return max(c.x * 1.05, c.y) > 0.455 ? 0.76 : 0.92 + 0.18 * Hash21(floor(g));
}

half PlankPattern(float2 p)
{
    // Boards of half a block, each with its own shade, joined here and there.
    float row = floor(p.y * 2.0), x = p.x * 0.42 + Hash21(float2(row, 6.1)) * 3.0;
    half line_ = min(frac(p.y * 2.0), 1 - frac(p.y * 2.0));
    half joint = min(frac(x), 1 - frac(x));
    half shade = 0.90 + 0.20 * Hash21(float2(row, floor(x)) + 2.7);
    half grain = frac(p.y * 9.0 + 0.4 * sin(p.x * 2.3 + row)) < 0.16 ? 0.94 : 1;
    return shade * grain * (line_ < 0.06 || joint < 0.018 ? 0.62 : 1);
}

half WoodPattern(float2 p, half up, half noise, half kind)
{
    UNITY_BRANCH
    if (abs(up) > 0.5) // rings where it was cut
    {
        half2 c = frac(p) - 0.5;
        return frac(length(c) * 5) < 0.25 ? 0.85 : 1.15;
    }
    if (kind < 0.15) // bark: long grooves
        return frac(p.x * 4 + noise * 1.5 + Hash21(float2(floor(p.y * 0.8 + noise), 2.2)) * 0.5) < 0.2 ? 0.78 : 1.04;
    if (kind < 0.25) // pale bark with short dark dashes
    {
        float2 g = float2(p.x * 1.7, p.y * 4);
        return Hash21(floor(g) + 1.3) > 0.72 && abs(frac(g.y) - 0.5) < 0.24 ? 0.62 : 1.06;
    }
    if (kind < 0.35) return frac(p.x * 5) < 0.3 ? 0.9 : 1.05; // mushroom stem
    return frac(p.y * 2.5 + abs(frac(p.x) - 0.5) * 0.6) < 0.22 ? 0.74 : 1.05; // palm: rings
}

// Sprigs bend in the wind; uv0.y is 0 at the root and 1 at the tip.
float3 ApplyWind(float3 positionWS, float4 uv0)
{
    if (_BlockMode > 0.5 && uv0.z > ID_SPRIG - 0.5)
    {
        float phase = _Time.y * 1.8 + positionWS.x * 0.45 + positionWS.z * 0.3;
        float sway = (sin(phase) + 0.4 * sin(phase * 2.7)) * _WindStrength * uv0.y;
        positionWS.xz += float2(sway, sway * 0.5);
    }
    return positionWS;
}

// Breaks a model into little cubes that vanish one by one. Only compiled in while _DISSOLVE is on.
#if defined(_DISSOLVE)
float3 DissolvePosition(float3 positionOS)
{
    // Undo the object's scale so the cubes are the same size on every part.
    float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
    return positionOS * scale;
}

// Drops missing cubes and returns 0..1 for how close this one is to going.
half DissolveEdge(float3 p)
{
    float3 cell = floor(p * 22 + 0.37);
    half left = Hash21(cell.xy + cell.z * 7.31) * 0.98 + 0.02 - _Dissolve * 1.01;
    clip(left);
    return (1 - smoothstep(0.0, 0.22, left)) * saturate(_Dissolve * 8);
}
#endif

// Quantises light into three soft-edged steps.
half ToonBand(half x, half softness)
{
    half low  = smoothstep(0.04, 0.04 + softness, x);
    half high = smoothstep(0.42, 0.42 + softness, x);
    return low * 0.62h + high * 0.38h;
}

TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

// Pre-drawn tiling patterns from ToonNoise.cs: r patches, g clouds, b water net.
TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);

// Wick's lamp, set by WickController. One light by hand is far cheaper than URP's light loop.
float4 _WickLamp;      // xyz position, w 1 / range (0 = off)
half4 _WickLampColor;

half4 _WickNight;      // rgb: how much darker the shadows are, a: 1 at night. All zero by day. Set by DayNight

float4 _WickWater;     // x surface height, y 1 while the camera is under water (set by WaterView)

float4 _WickPulse;     // a ring of light running over the ground: xyz centre, w radius (0 = off). Set by BlockEffects
half4 _WickPulseColor; // a: width of the ring

// Lights up whole pixels of the blocks, brightest at the front of the ring and crumbling behind it.
half3 PulseLight(float3 p, float3 n)
{
    // Most of the screen is outside the ring and leaves after this one comparison.
    float3 d = p - _WickPulse.xyz;
    float far2 = dot(d, d), outer = _WickPulse.w + 0.5, inner = max(0, _WickPulse.w - _WickPulseColor.a - 0.5);
    half3 light = 0;
    UNITY_BRANCH
    if (far2 < outer * outer && far2 > inner * inner)
    {
        float3 q = (floor(p * 4 - n * 0.2) + 0.5) * 0.25;
        float behind = _WickPulse.w - distance(q, _WickPulse.xyz);
        half k = 1 - saturate(behind / _WickPulseColor.a);
        half on = step(0, behind) * step(Hash21(q.xz * 3.7 + q.y * 1.9), k * k + 0.02 * k);
        light = _WickPulseColor.rgb * on * (0.35 + 0.9 * k * k);
    }
    return light;
}

// Dancing bright lines on everything under water that faces up.
half3 WaterLight(float3 p, half up)
{
    float2 q = p.xz * 0.16;
    half bend = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, q * 0.8 - _Time.y * 0.012).r - 0.5;
    half net = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, q + bend * 0.1 + _Time.y * 0.018).b;
    return half3(0.55, 0.8, 0.7) * (1 - smoothstep(0.03, 0.12, net)) * saturate(up) * step(p.y, _WickWater.x) * 0.5;
}

half3 LampLight(float3 positionWS, half3 n)
{
    float3 d = _WickLamp.xyz - positionWS;
    half falloff = saturate(1 - dot(d, d) * _WickLamp.w * _WickLamp.w) * step(0.0001, _WickLamp.w);
    half a = falloff * falloff * saturate(dot(n, normalize(d)) * 0.5 + 0.5);
    return _WickLampColor.rgb * (smoothstep(0.1, 0.16, a) * 0.25 + smoothstep(0.42, 0.5, a) * 0.3);
}

// With one shadow cascade the lookup position can be worked out per vertex.
float4 VertexShadowCoord(float3 positionWS)
{
    #if defined(_MAIN_LIGHT_SHADOWS)
        return TransformWorldToShadowCoord(positionWS);
    #else
        return 0;
    #endif
}

half SunShadow(float4 vertexCoord, float3 positionWS)
{
    #if defined(_MAIN_LIGHT_SHADOWS_CASCADE)
        vertexCoord = TransformWorldToShadowCoord(positionWS);
    #endif
    #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
        return lerp(MainLightRealtimeShadow(vertexCoord), 1, GetMainLightShadowFade(positionWS));
    #else
        return 1;
    #endif
}
#endif
