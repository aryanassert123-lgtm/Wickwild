Shader "Wickwild/Toon Spirit"
{
    // An animal made of flame: bright inside, licking tongues of block fire round it, dark eyes that stay.
    Properties
    {
        [NoScaleOffset] _BaseMap ("Colours", 2D) = "white" {}
        _Fade ("Gone", Range(0,1)) = 0
    }
    HLSLINCLUDE
    #pragma target 3.0
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    CBUFFER_START(UnityPerMaterial)
        float _Fade;
    CBUFFER_END
    TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);
    TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; };
    float Cells(float2 p) { return SAMPLE_TEXTURE2D_LOD(_WickNoise, sampler_WickNoise, (floor(p) + 0.5) / 29.0, 0).r; }
    float Lick(float3 ws) { return Cells(float2((ws.x + ws.z) * 9, ws.y * 9 - floor(_Time.y * 22) * 0.8)); }
    ENDHLSL
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest+20" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(v.positionOS.xyz);
                o.n = TransformObjectToWorldNormal(v.normalOS);
                float lick = Lick(o.ws);
                o.ws += o.n * (0.03 + 0.05 * lick) + float3(0, 0.16 * lick * saturate(o.n.y + 0.45), 0);
                o.positionCS = TransformWorldToHClip(o.ws);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float n = Lick(i.ws);
                clip(n - _Fade * 1.05 + 0.01 - 0.22 * step(0.5, _Fade));
                return half4(n > 0.5 ? half3(1, 0.36, 0.06) : half3(0.80, 0.09, 0.06), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(v.positionOS.xyz);
                o.n = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.ws);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float n = Lick(i.ws);
                clip(n - _Fade * 1.05 + 0.01);
                half3 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                if (dot(paint, 1) < 0.35) return half4(0.09, 0.02, 0.05, 1);
                float f = dot(normalize(i.n), GetWorldSpaceNormalizeViewDir(i.ws)) + saturate(i.n.y) * 0.25;
                float v = f * 0.85 + (n - 0.5) * 0.55;
                return half4(v > 0.66 ? half3(1, 0.94, 0.66) : v > 0.36 ? half3(1, 0.68, 0.16) : half3(1, 0.36, 0.06), 1);
            }
            ENDHLSL
        }
    }
}
