Shader "Wickwild/Toon Fire"
{
    // A camp fire out of whole pixels, like all fire in this world. uv.z: 0 the flame, 1 light on the ground, 2 sparks.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+8" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);
            half4 _WickNight;
            struct Attributes { float4 positionOS : POSITION; float4 uv : TEXCOORD0; float4 more : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; float age : TEXCOORD1; };
            float Cells(float2 p) { return SAMPLE_TEXTURE2D_LOD(_WickNoise, sampler_WickNoise, (floor(p) + 0.5) / 29.0, 0).r; }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.uv = v.uv;
                o.age = 0;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                if (v.uv.z < 0.5 || v.uv.z > 1.5)
                {
                    // Turns to the eye, but stays upright. more.xyz is the middle, uv.xy the corner.
                    float3 middle = TransformObjectToWorld(v.more.xyz);
                    float3 right = normalize(cross(float3(0, 1, 0), _WorldSpaceCameraPos - middle));
                    if (v.uv.z < 0.5) ws = middle + right * v.uv.x * v.more.w + float3(0, v.uv.y * v.more.w * 2.5, 0);
                    else
                    {
                        // A spark rises, drifts, and starts again.
                        float seed = v.uv.w, t = frac(_Time.y * (0.35 + 0.3 * seed) + seed * 7.3);
                        o.age = t;
                        middle += float3(sin(t * 5 + seed * 40) * 0.28 + (seed - 0.5) * 0.5, 0.4 + t * 2.5, cos(t * 4 + seed * 60) * 0.28);
                        ws = middle + (right * v.uv.x + float3(0, v.uv.y, 0)) * 0.045 * (1 - t);
                    }
                }
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                if (i.uv.z > 1.5) return half4(half3(1, 0.62, 0.16) * (1 - i.age), 1 - i.age);
                if (i.uv.z > 0.5)
                {
                    // Warm light on the ground, much stronger in the dark.
                    float r = length((floor(i.uv.xy * 22) + 0.5) / 22);
                    half flicker = 0.88 + 0.12 * sin(t * 9) * sin(t * 5.3);
                    half k = saturate(1 - r);
                    return half4(half3(1, 0.46, 0.12) * k * k * flicker * (0.10 + 0.75 * _WickNight.a), 0);
                }
                // The flame: wide and pale below, thin and red at the tips, with tongues that run upwards.
                float2 q = float2((floor(i.uv.x * 9) + 0.5) / 9, (floor(i.uv.y * 20) + 0.5) / 20);
                float y = q.y;
                float n = Cells(float2(q.x * 9 + 40, q.y * 20 - floor(t * 15)));
                float tongue = Cells(float2(q.x * 4.5 + 11, y * 7 - floor(t * 8)));
                q.x += sin(t * 3.1 + y * 4) * 0.20 * y + sin(t * 7.3 + y * 9) * 0.06 * y;
                float wide = sqrt(saturate(y * 9 + 0.35)) * (1 - y) * (0.92 - 0.25 * y);
                float v = 1 - abs(q.x) / max(wide, 0.02);
                v = v * (1.15 - 0.45 * y) - (0.10 + 0.95 * y) * n - 0.55 * y * tongue;
                clip(v - 0.02);
                half3 c = v > 0.60 ? half3(1, 0.95, 0.66) : v > 0.36 ? half3(1, 0.72, 0.20) : v > 0.16 ? half3(1, 0.40, 0.07) : half3(0.86, 0.15, 0.06);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
