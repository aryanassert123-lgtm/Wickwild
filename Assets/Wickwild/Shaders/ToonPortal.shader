Shader "Wickwild/Toon Portal"
{
    // Drawn first, so nothing behind it has to be painted.
    // The opening of a gate: painted bands turning around a look at floating lands far away.
    Properties
    {
        _BandA ("Band A", Color) = (0.16,0.72,0.70,1)
        _BandB ("Band B", Color) = (0.36,0.24,0.66,1)
        _EdgeColor ("Edge", Color) = (1,0.80,0.42,1)
        _SkyLow ("Sky at the Horizon", Color) = (1,0.80,0.68,1)
        _SkyHigh ("Sky above", Color) = (0.45,0.47,0.88,1)
        _LandTop ("Land Top", Color) = (0.25,0.72,0.60,1)
        _LandBelow ("Land Below", Color) = (0.40,0.32,0.62,1)
        _Radius ("Radius", Float) = 1.95
        _Open ("Open", Range(0,1)) = 1
        [NoScaleOffset] _View ("World behind (all around)", 2D) = "black" {}
        _HasView ("Has a view", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BandA, _BandB, _EdgeColor, _SkyLow, _SkyHigh, _LandTop, _LandBelow;
                float _Radius, _Open, _HasView;
            CBUFFER_END
            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);
            TEXTURE2D(_View); SAMPLER(sampler_View);
            float4 _WickNight;

            struct Attributes { float4 positionOS : POSITION; float4 data : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 place : TEXCOORD0; float4 look : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = v.positionOS.xyz;
                o.place = float4(p.xy, 0, 0);
                if (v.data.x > 0.5) // a spark, circling in towards the middle on both sides of the gate
                {
                    float t = frac(v.data.y + _Time.y * 0.22 * v.data.w), a = v.data.z + t * 5.0;
                    float r = lerp(2.9, 0.5, t * t) * lerp(0.6, 1, _Open);
                    float3 centre = float3(cos(a) * r, sin(a) * r, sin(v.data.z * 7) * 1.1 * (1 - t));
                    float3 ws = TransformObjectToWorld(centre);
                    float size = smoothstep(0, 0.15, t) * smoothstep(1, 0.8, t) * smoothstep(0.6, 2.0, distance(ws, _WorldSpaceCameraPos));
                    ws += (UNITY_MATRIX_V[0].xyz * p.x + UNITY_MATRIX_V[1].xyz * p.y) * size;
                    o.positionCS = TransformWorldToHClip(ws);
                    o.place.z = 1 + t;
                }
                else o.positionCS = TransformObjectToHClip(p);
                o.place.w = ComputeFogFactor(o.positionCS.z);
                o.look = float4(p - TransformWorldToObject(_WorldSpaceCameraPos), 0);
                return o;
            }

            // Floating land made of little squares: flat on top, tapering below. x: is land, y: is its top.
            half2 Land(float2 q, float2 at, float size)
            {
                q = (floor(q * 7) + 0.5) / 7 - at;
                float x = abs(q.x) / size;
                float top = 0.18 * size * (1 - x * x) + 0.12 * size * sin(q.x * 9 / size);
                half inside = step(x, 1) * step(q.y, top) * step(-0.85 * size * (1 - x * x), q.y);
                return half2(inside, step(top - 0.16 * size - 0.05, q.y));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (i.place.z > 0.5) return half4(MixFog(lerp(_BandA.rgb * 1.3, _EdgeColor.rgb, saturate(i.place.z * 2 - 2)), i.place.w), 1);

                float2 p = i.place.xy;
                float r = length(p) / _Radius, a = atan2(p.y, p.x), t = _Time.y;
                float reach = _Open * (1 + 0.03 * sin(a * 7 + t * 3.1) + 0.02 * sin(a * 11 - t * 4.3));
                clip(reach - r);
                r /= max(reach, 0.01);

                // Bands of paint wind around it, thick at the edge.
                float turn = a / 6.28318;
                half n = SAMPLE_TEXTURE2D_LOD(_WickNoise, sampler_WickNoise, float2(turn * 2 + r * 0.9 - t * 0.09, r * 0.55 + t * 0.05), 0).r;
                half arms = 0.5 + 0.5 * sin(a * 4 + r * 7 - t * 2.2);
                // With a world to look at, the paint stays nearer to the edge.
                half paint = r + (n - 0.5) * lerp(0.9, 0.42, _HasView) + arms * lerp(0.16, 0.10, _HasView);
                half3 band = lerp(_BandA.rgb, _BandB.rgb, step(0.5, frac(n * 3 + arms * 0.5 + t * 0.1)));
                half3 c = band;
                UNITY_BRANCH
                if (paint < 0.8 && _HasView > 0.5)
                {
                    // A window: what is seen depends on where one looks through it, and the surface ripples like water.
                    float3 d = normalize(i.look.xyz);
                    d.z = max(abs(d.z), 0.02);
                    float wave = sin(length(p) * 9 - t * 2.6) * 0.012 + (n - 0.5) * 0.05 * r;
                    d.xy += p / max(length(p), 0.05) * wave + p * 0.10;
                    d = normalize(d);
                    float2 uv = float2(atan2(d.x, d.z) / 6.28318 + 0.5, asin(clamp(d.y, -1, 1)) / 3.14159 + 0.5);
                    c = SAMPLE_TEXTURE2D_LOD(_View, sampler_View, uv, 0).rgb;
                    c *= lerp(1, half3(0.42, 0.46, 0.72), _WickNight.a);
                    // A soft shine where the paint begins, and thin rings of light moving outwards.
                    c += _BandA.rgb * smoothstep(0.45, 0.8, paint) * 0.35;
                    c += _EdgeColor.rgb * step(0.985, sin(length(p) * 5 - t * 1.7)) * 0.16;
                }
                else if (paint < 0.8) // only where no paint covers it
                {
                    // The picture behind lies deeper than the gate, so it shifts as you walk past.
                    float3 d = i.look.xyz;
                    float2 q = p + d.xy / max(abs(d.z), 0.35) * 2.2;
                    q.x *= 0.9;
                    c = lerp(_SkyLow.rgb, _SkyHigh.rgb, saturate(floor((q.y + 1.6) * 3) / 3 / 3.4));
                    half2 l = Land(q, float2(-1.6, 1.0 + 0.05 * sin(t * 0.9)), 0.7);
                    c = lerp(c, lerp(_LandBelow.rgb, _LandTop.rgb, l.y) * 0.6 + c * 0.4, l.x);
                    l = Land(q, float2(1.7, 0.35 + 0.07 * sin(t * 0.7 + 2)), 1.0);
                    c = lerp(c, lerp(_LandBelow.rgb, _LandTop.rgb, l.y) * 0.8 + c * 0.2, l.x);
                    l = Land(q, float2(-0.1, -0.35 + 0.09 * sin(t * 0.6 + 4)), 1.35);
                    c = lerp(c, lerp(_LandBelow.rgb, _LandTop.rgb, l.y), l.x);
                }
                c = lerp(c, _EdgeColor.rgb, step(0.78, paint) * step(paint, 0.83));
                c = lerp(c, _EdgeColor.rgb * 1.15, step(0.965, r));
                return half4(MixFog(c, i.place.w), 1);
            }
            ENDHLSL
        }
    }
}
