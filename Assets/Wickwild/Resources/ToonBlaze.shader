Shader "Wickwild/Toon Blaze"
{
    // Fire made of little blocks: hard steps from cream over gold and orange to ember red, eaten away by coarse noise.
    // uv.z says what is drawn: 0 a swept trail, 1 plain colour, 2 a ball of fire, 3 a wall of fire, 4 soft glow.
    Properties
    {
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth Test", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off
            ZTest [_ZTest]
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            half Cells(float2 p) { return SAMPLE_TEXTURE2D_LOD(_WickNoise, sampler_WickNoise, (floor(p) + 0.5) / 29.0, 0).r; }
            half4 Fire(half v)
            {
                if (v < 0.05) return 0;
                half3 c = v > 0.62 ? half3(1, 0.93, 0.66) : v > 0.40 ? half3(1, 0.62, 0.13) : v > 0.20 ? half3(0.98, 0.25, 0.045) : half3(0.46, 0.035, 0.07);
                return half4(c * 1.08, 1);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y, seed = i.uv.w;
                int kind = (int)(i.uv.z + 0.5);
                if (kind == 1) return half4(i.color.rgb * i.color.a, i.color.a);
                if (kind == 4) return half4(i.color.rgb * i.color.a, i.color.a * 0.15);
                if (kind == 2)
                {
                    float2 p = i.uv.xy, q = floor(p * 9) / 9 + 0.055;
                    half n = Cells(float2(p.x * 9 + seed * 31, p.y * 9 - floor(t * 24) * 0.9)) ;
                    float r = length(float2(q.x, q.y * (q.y > 0 ? 0.74 : 1.1)));
                    return Fire((1 - r) * 1.35 - n * 0.55 * smoothstep(0.1, 0.8, r)) * i.color.a;
                }
                if (kind == 3)
                {
                    half n = Cells(float2(i.uv.x * 34 + seed * 13, i.uv.y * 9 - floor(t * 22)));
                    float y = floor(i.uv.y * 9) / 9;
                    return Fire((1 - y) * 1.05 * i.color.a - n * 0.62 * (0.35 + y) - (1 - i.color.a) * 0.25);
                }
                // The trail: solid where the lantern just was, falling to pieces behind it.
                float age = i.uv.x, across = i.uv.y;
                half n = Cells(float2(age * 15 + seed * 7 - floor(t * 20) * 0.35, across * 8));
                float a = floor(across * 8) / 8 + 0.06;
                half v = smoothstep(-0.05, 0.72, a) * (1 - age) * 1.28 - n * (0.16 + 0.75 * age) + smoothstep(0.93, 0.95, across) * (0.55 - age);
                return Fire(v * i.color.a);
            }
            ENDHLSL
        }
    }
}
