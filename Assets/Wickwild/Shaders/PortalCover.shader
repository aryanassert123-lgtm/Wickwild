Shader "Wickwild/Portal Cover"
{
    // Squares of paint close over the whole picture in a spiral, and open again.
    Properties
    {
        [HideInInspector] _MainTex ("Unused", 2D) = "white" {}
        _BandA ("Band A", Color) = (0.16,0.72,0.70,1)
        _BandB ("Band B", Color) = (0.30,0.20,0.56,1)
        _EdgeColor ("Edge", Color) = (1,0.80,0.42,1)
        _Cover ("Cover", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BandA, _BandB, _EdgeColor;
                float _Cover;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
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
                float2 p = (i.uv - 0.5) * float2(_ScreenParams.x / _ScreenParams.y, 1) * 26;
                float2 cell = floor(p) + 0.5;
                float r = length(cell) / 27, a = atan2(cell.y, cell.x);
                float arms = 0.5 + 0.5 * sin(a * 3 + r * 9 - _Time.y * 2.5);
                float edge = r + 0.10 * arms + 0.07 * Hash(cell);  // closes from the outside in
                float over = edge - (1 - _Cover) * 1.2 + 0.02;
                clip(over);
                half2 inside = abs(p - cell);
                clip(saturate(over * 9) * 0.5 + 0.02 - max(inside.x, inside.y)); // each square grows into place
                half3 c = lerp(_BandB.rgb * (0.75 + 0.35 * Hash(cell + 3.3)), _BandA.rgb, step(0.72, arms) * 0.7);
                c = lerp(_EdgeColor.rgb, c, smoothstep(0.03, 0.10, over));
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
