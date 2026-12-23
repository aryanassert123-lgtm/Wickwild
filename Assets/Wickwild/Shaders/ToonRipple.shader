Shader "Wickwild/Toon Ripple"
{
    // Flat foam rings on the water. The particle's alpha is its remaining life, which thins the ring. Cut-out, not blended.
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

            half4 Frag(Varyings i) : SV_Target
            {
                half2 p = i.uvFog.xy;
                half wave = 0.86 + 0.05 * sin(atan2(p.y, p.x) * 5);
                clip(0.13 * i.color.a - abs(length(p) - wave));
                return half4(MixFog(i.color.rgb, i.uvFog.z), 1);
            }
            ENDHLSL
        }
    }
}
