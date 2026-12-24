Shader "Wickwild/Toon Far"
{
    // Distant land in big, simple steps. Leaves out every piece of ground that is already there in full detail.
    Properties
    {
        _LightTint ("Light Tint", Color) = (1,0.97,0.88,1)
        _ShadowTint ("Shadow Tint", Color) = (0.42,0.42,0.72,1)
        _InsideColor ("Inside of the Ground", Color) = (0.2,0.16,0.42,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LightTint, _ShadowTint, _InsideColor;
            CBUFFER_END
            half4 _WickNight; // set by DayNight
            TEXTURE2D(_WickNear); SAMPLER(sampler_WickNear);     // 1 where the real blocks are; one pixel per 32 blocks
            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 place : TEXCOORD0; half4 colorFog : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = v.normalOS;
                o.positionCS = TransformWorldToHClip(p);
                o.place.xy = (p.xz - n.xz * 0.5) / 2048.0;
                o.place.zw = abs(n.y) > 0.5 ? p.xz * 0.044 : float2(p.x + p.z, p.y) * 0.044;
                Light sun = GetMainLight();
                half x = saturate(dot(n, sun.direction));
                half lit = smoothstep(0.04, 0.09, x) * 0.62 + smoothstep(0.42, 0.47, x) * 0.38;
                o.colorFog.rgb = v.color.rgb * lerp(_ShadowTint.rgb * (1 - _WickNight.rgb) * (0.88 + 0.12 * n.y), _LightTint.rgb * sun.color, lit);
                o.colorFog.a = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                clip(0.5 - SAMPLE_TEXTURE2D_LOD(_WickNear, sampler_WickNear, i.place.xy, 0).r);
                half tone = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, i.place.zw).r;
                half3 c = front ? i.colorFog.rgb * (0.93 + 0.12 * smoothstep(0.47, 0.53, tone)) : _InsideColor.rgb * (1 - 0.6 * _WickNight.rgb);
                return half4(MixFog(c, i.colorFog.a), 1);
            }
            ENDHLSL
        }
    }
}
