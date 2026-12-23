#ifndef WICKWILD_TOON_LIGHT
#define WICKWILD_TOON_LIGHT
// Shared by the cracks and the shards, so a hole glows exactly where a little cube came loose.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

#define PIECES 4 // a block comes apart into 4 x 4 x 4 cubes; same number in BlockEffects.cs

float Hash13(float3 p)
{
    p = frac(p * 0.1031 + 0.071);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

// When (0..1 of the breaking time) this piece comes loose: near the lantern's light first, with some disorder.
float LooseAt(float3 id, float3 hit)
{
    float away = saturate(distance((id + 0.5) / PIECES, hit) / 1.35);
    return 0.12 + 0.5 * away + 0.3 * Hash13(id);
}

// Ember to gold to white.
half3 Heat(half h)
{
    half3 c = lerp(half3(0.55, 0.10, 0.22), half3(1.0, 0.42, 0.16), saturate(h * 3));
    c = lerp(c, half3(1.0, 0.80, 0.32), saturate(h * 3 - 1));
    return lerp(c, half3(1.0, 0.98, 0.86), saturate(h * 3 - 2));
}
#endif
