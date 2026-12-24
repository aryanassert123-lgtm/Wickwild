Shader "Wickwild/Toon Sky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.33,0.42,0.78,1)
        _MidColor ("Middle", Color) = (0.68,0.66,0.92,1)
        _HorizonColor ("Horizon", Color) = (1,0.82,0.74,1)
        _BelowColor ("Below", Color) = (0.62,0.58,0.84,1)
        _CloudColor ("Clouds", Color) = (1,0.95,0.93,1)
        _CloudShade ("Cloud Shade", Color) = (0.86,0.76,0.9,1)
        _SunColor ("Sun", Color) = (1,0.94,0.74,1)
        _CloudAmount ("Cloud Amount", Range(0,1)) = 0.48
        _MoonColor ("Moon", Color) = (0.86,0.97,0.95,1)
        _LittleMoonColor ("Little Moon", Color) = (1,0.66,0.60,1)
        [HideInInspector] _SunDir ("Sun Direction", Vector) = (0,0,0,0)
        [HideInInspector] _SkyAxis ("Sky Axis", Vector) = (0,0,1,0)
        [HideInInspector] _Moon ("Moon Phase", Vector) = (0,0,0,0)
        [HideInInspector] _Glow ("Sunset Glow", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor, _MidColor, _HorizonColor, _BelowColor, _CloudColor, _CloudShade, _SunColor, _MoonColor, _LittleMoonColor;
                float4 _SunDir, _SkyAxis, _Moon; // set by DayNight
                float _CloudAmount, _Glow;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.dir = positionOS.xyz;
                return o;
            }

            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);
            half Cloud(float2 p) { return SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, p / 8).g; }

            half4 _WickNight; // a: 1 at night
            float Hash(float3 p) { p = frac(p * 0.1031 + 0.071); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

            // Round stars with a soft glow; the brightest have a fine four-pointed sparkle. One layer of cells of a given size.
            half3 Stars(float3 q, float cells, half rare, half most)
            {
                float3 g = q * cells, cell = floor(g);
                float luck = Hash(cell);
                if (luck < rare) return 0;
                float bright = (luck - rare) / (1 - rare);
                // The star lies exactly on the sky and far enough from the sides of its cell to be whole.
                float3 at = normalize(cell + 0.25 + 0.5 * float3(Hash(cell + 7.1), Hash(cell + 3.7), Hash(cell + 9.4))) * cells;
                float3 inner = at - cell;
                float room = min(min(min(inner.x, inner.y), inner.z), min(min(1 - inner.x, 1 - inner.y), 1 - inner.z));
                if (room < 0.05) return 0;
                float3 off = g - at;
                float size = most * (0.45 + 0.55 * bright), r = length(off), glow = min(room, size * 3.5);
                half core = 1 - smoothstep(size * 0.35, size, r);
                half halo = saturate(1 - r / glow);
                half3 ahead = normalize(at);
                half3 u = normalize(cross(ahead, half3(0.3, 0.9, 0.2))), v = cross(ahead, u);
                half2 p = abs(half2(dot(off, u), dot(off, v)));
                float reach = min(room, size * 4);
                half ray = saturate(1 - (p.x + p.y) / reach) * (1 - smoothstep(0, size * 0.32, min(p.x, p.y))) * step(0.7, bright);
                half blink = 0.78 + 0.22 * sin(_Time.y * (0.5 + 1.4 * frac(luck * 37)) + luck * 90);
                half3 tone = lerp(half3(0.72, 0.86, 1), half3(1, 0.82, 0.68), smoothstep(0.55, 0.8, frac(luck * 53)));
                return (lerp(tone, 1, core * 0.6) * (core + ray * 0.8) + tone * halo * halo * 0.22) * blink * (0.45 + 0.55 * bright);
            }

            // Every now and then one falls.
            half3 ShootingStar(float3 d)
            {
                float turn = _Time.y / 13, id = floor(turn), t = frac(turn) * 13 / 0.9;
                if (t > 1.4) return 0;
                float3 a = normalize(float3(Hash(id + 1.3) * 2 - 1, 0.45 + 0.5 * Hash(id + 5.9), Hash(id + 8.2) * 2 - 1));
                float3 b = normalize(cross(a, float3(Hash(id + 2.1) - 0.5, 1, Hash(id + 4.4) - 0.5)) + float3(0, -0.35, 0));
                float3 off = d - a;
                float along = dot(off, b) / 0.45, behind = t - along;
                half trail = along > 0 && along < 1 && behind > 0 ? saturate(1 - behind / 0.45) : 0;
                half wide = length(off - b * dot(off, b));
                return half3(0.85, 0.95, 1) * trail * trail * (1 - smoothstep(0.0008, 0.0045 * trail + 0.0009, wide)) * saturate((1.4 - t) * 4);
            }

            // The sky turns with the sun. In its own space x points at the sun and z is the axis.
            half3 NightSky(half3 c, float3 d)
            {
                float3 side = cross(_SkyAxis.xyz, _SunDir.xyz);
                float3 q = float3(dot(d, _SunDir.xyz), dot(d, side), dot(d, _SkyAxis.xyz));
                half dark = smoothstep(0.35, 1, _WickNight.a);

                half high = dark * smoothstep(-0.25, 0.12, d.y);

                // A soft river of light across the sky, with darker holes in it.
                half river = q.z * 0.86 + q.y * 0.5;
                half dust = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, q.xy * 0.45 + q.z * 0.2).r;
                river = saturate(1 - abs(river + (dust - 0.5) * 0.3) * 3.4);
                c += half3(0.10, 0.12, 0.34) * river * river * (0.35 + 1.1 * dust) * high;

                c += (Stars(q, 58, 0.75, 0.10) * (0.5 + 0.5 * river) + Stars(q, 21, 0.55, 0.13)) * high;
                c += ShootingStar(d) * dark;

                // The big moon opposite the sun, with its shape changing from day to day, and a little one that goes with it.
                UNITY_BRANCH
                if (q.x < -0.8)
                {
                    float2 m = q.yz / 0.085;
                    half r = dot(m, m), show = smoothstep(0.02, 0.4, _WickNight.a) * smoothstep(-0.12, 0.0, d.y);
                    half halo = (r < 5.5 ? 0.07 : 0) + (r < 2.6 ? 0.08 : 0);
                    float swing = cos(_Moon.x * 6.2832); // 1 full, -1 new
                    half edge = sqrt(saturate(1 - m.y * m.y)), full = _Moon.x < 0.5 ? m.x : -m.x;
                    half bright = r < 1 && full > -edge * swing ? 1 : 0;
                    half2 h1 = m - half2(-0.3, 0.28), h2 = m - half2(0.34, -0.2), h3 = m - half2(0.12, 0.55);
                    half holes = dot(h1, h1) < 0.07 || dot(h2, h2) < 0.11 || dot(h3, h3) < 0.03 ? 0.86 : 1;
                    c = lerp(c, _MoonColor.rgb, halo * show * (0.4 + 0.6 * saturate(swing * 0.5 + 0.5)));
                    c = r < 1 ? lerp(c, lerp(_MidColor.rgb * 1.5, _MoonColor.rgb * holes, bright), show) : c;
                    float2 l = (q.yz - float2(0.2, 0.13)) / 0.026;
                    c = dot(l, l) < 1 ? lerp(c, _LittleMoonColor.rgb * (l.x + l.y < -0.5 ? 0.8 : 1), show) : c;
                }
                return c;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 c = lerp(_HorizonColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.22, d.y));
                c = lerp(c, _TopColor.rgb, smoothstep(0.18, 0.75, d.y));
                c = lerp(c, _BelowColor.rgb, smoothstep(0.0, -0.35, d.y));

                // Sun: a crisp disc with two flat halos.
                float3 toSun = _SunDir.w > 0.5 ? _SunDir.xyz : GetMainLight().direction;
                float s = dot(d, toSun);
                // Sunrise and sunset: warm bands around the sun, along the horizon.
                UNITY_BRANCH
                if (_Glow > 0.001)
                {
                    half near = saturate(dot(normalize(d.xz + 0.0001), normalize(toSun.xz + 0.0001)) * 0.5 + 0.5);
                    half wide = near * near * near * (1 - smoothstep(0.0, 0.5, abs(d.y - 0.04)));
                    half bands = smoothstep(0.18, 0.22, wide) * 0.28 + smoothstep(0.42, 0.46, wide) * 0.3 + smoothstep(0.68, 0.72, wide) * 0.32;
                    c = lerp(c, lerp(half3(1, 0.60, 0.34), _HorizonColor.rgb * half3(1.25, 0.95, 0.8), saturate(_WickNight.a * 1.6)), bands * _Glow);
                }
                UNITY_BRANCH
                if (_WickNight.a > 0.02 && _SunDir.w > 0.5) c = NightSky(c, d);
                half seen = _SunDir.w > 0.5 ? smoothstep(-0.12, 0.0, d.y) * (1 - smoothstep(0.5, 0.8, _WickNight.a)) : 1;
                c = lerp(c, _SunColor.rgb, step(0.972, s) * 0.18 * seen);
                c = lerp(c, _SunColor.rgb, step(0.986, s) * 0.3 * seen);
                c = lerp(c, _SunColor.rgb * 1.6, smoothstep(0.9948, 0.9952, s) * seen);

                // Flat, cut-paper clouds in two tones.
                if (d.y > 0.02)
                {
                    float2 p = d.xz / (d.y + 0.18) * 1.5 + _Time.y * float2(0.012, 0.004);
                    float n = Cloud(p), cut = 1 - _CloudAmount;
                    float mask = smoothstep(cut, cut + 0.015, n) * smoothstep(0.02, 0.14, d.y);
                    float shade = smoothstep(cut + 0.07, cut + 0.085, Cloud(p + float2(0.05, 0.08)));
                    c = lerp(c, lerp(_CloudShade.rgb, _CloudColor.rgb, shade), mask * 0.9);
                }
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
