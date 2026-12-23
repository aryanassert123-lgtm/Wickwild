Shader "Wickwild/Toon Unravel"
{
    // Drawn as a slightly bigger cube over the aimed block: a thin outline, glowing cracks that spread from the
    // lantern's light, and the bright holes left by loose pieces. Cut-out, so untouched parts cost no blending.
    Properties
    {
        _Progress ("Progress", Range(0,1)) = 0
        _Form ("Forming Light", Range(0,1)) = 0
        _Marks ("Outline Width", Range(0,1)) = 1
        _MarkColor ("Outline Color", Color) = (1,0.93,0.72,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _Hit ("Hit (block space)", Vector) = (0.5,1,0.5,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest+10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Offset -1, -1
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "ToonLight.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Hit;
                half4 _MarkColor;
                float _Progress, _Form, _Marks, _Cull;
            CBUFFER_END
            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 p : TEXCOORD0; half3 n : TEXCOORD1; half fog : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.p = v.positionOS.xyz + 0.5; // 0..1 across the block
                o.n = v.normalOS;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 an = abs(i.n);
                float2 uv = an.x > 0.5 ? i.p.zy : (an.y > 0.5 ? i.p.xz : i.p.xy);
                float2 grid = frac(uv * PIECES);
                half rim = max(abs(grid.x - 0.5), abs(grid.y - 0.5)); // 0 in the middle of a piece, 0.5 at its border
                float3 id = clamp(floor((i.p - i.n * 0.1) * PIECES), 0, PIECES - 1);
                float3 seed = floor(TransformObjectToWorld(float3(0,0,0)));

                half heat = -1;

                // Cracks: the lines of a crooked net, let through only as far as the light has crept.
                float2 q = uv * 0.42 + (seed.xy + seed.z) * 0.37 + an.xy * 0.21;
                half bend = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, q * 0.9).r - 0.5;
                half net = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, q + bend * 0.12).b;
                half reach = _Progress * 2.1 - distance(i.p, _Hit.xyz);
                half width = 0.13 * saturate(reach * 2.5) * step(0.001, _Progress);
                if (net < width) heat = 0.45 + 0.55 * (1 - net / max(width, 0.001));

                // Holes: white-hot when a piece leaves, cooling down to embers with a darker middle.
                float age = _Progress - LooseAt(id, _Hit.xyz);
                if (age > 0 && _Progress > 0.001)
                {
                    half cool = saturate(age * 3.2);
                    half flicker = 0.08 * sin(_Time.y * 17 + Hash13(id + 3) * 40);
                    heat = lerp(1.0, rim > 0.36 ? 0.72 : 0.22, cool) + flicker;
                }

                // A placed block: made of light at first, then the light leaves piece by piece.
                half stay = _Form * 1.15 - Hash13(id + 9.7);
                if (stay > 0) heat = max(heat, saturate((rim > 0.4 ? 0.55 : 0.95) + stay * 0.3));

                // One plain outline around the aimed block. It steps aside as soon as the cracks show.
                float2 edge = min(uv, 1 - uv);
                bool mark = _Marks > 0.5 && _Progress < 0.001 && min(edge.x, edge.y) < 0.028 * _Marks;

                clip((heat >= 0 || mark) ? 1 : -1);
                half3 c = heat >= 0 ? Heat(heat) : _MarkColor.rgb;
                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
