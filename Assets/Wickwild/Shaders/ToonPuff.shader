Shader "Wickwild/Toon Puff"
{
    // Round, two-tone cartoon puffs. Cut-out instead of blended, which is cheap on small graphics chips.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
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

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; half3 uvFog : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uvFog = half3(v.uv * 2 - 1, ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 _WickNight; // set by DayNight

            half4 Frag(Varyings i) : SV_Target
            {
                half2 p = i.uvFog.xy;
                clip(1 - dot(p, p));
                half2 lit = p - half2(-0.22, 0.28);
                half3 c = i.color.rgb * (dot(lit, lit) < 0.72 ? 1.0 : 0.8) * (1 - _WickNight.rgb * 0.8);
                return half4(MixFog(c, i.uvFog.z), 1);
            }
            ENDHLSL
        }
    }
}
