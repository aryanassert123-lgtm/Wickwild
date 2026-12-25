Shader "Wickwild/Toon Drop Glow"
{
    // The small bed of light a dropped item floats over: uv.z 0 is the ring on the ground, 1 the low veil that rises from it.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off
            Blend One One
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            half4 _DropTint; // a: strength
            float4 _DropLife;
            struct Attributes { float4 positionOS : POSITION; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }
            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y + _DropLife.y * 6.3;
                half power = _DropTint.a;
                if (i.uv.z < 0.5)
                {
                    float2 q = (floor(i.uv.xy * 13) + 0.5) / 13; // whole pixels, like everything made of light here
                    float r = length(q), turn = atan2(q.y, q.x) / 6.2832 + 0.5;
                    half ring = step(abs(r - 0.80), 0.075) * step(0.42, frac(turn * 6 + t * 0.22));
                    half pool = saturate(1 - length(i.uv.xy));
                    return half4(_DropTint.rgb * (ring * 0.55 + pool * pool * 0.42) * (0.85 + 0.15 * sin(t * 2.6)) * power, 0);
                }
                float column = floor(i.uv.x * 26), y = (floor(i.uv.y * 7) + 0.5) / 7;
                half high = 0.18 + 0.75 * Hash(float2(column, floor(t * 3.2 + Hash(float2(column, 3.7)) * 9)));
                half on = step(y, high) * (1 - y) * (1 - y);
                return half4(_DropTint.rgb * on * 0.34 * power, 0);
            }
            ENDHLSL
        }
    }
}
