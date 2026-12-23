Shader "Wickwild/Toon Updraft"
{
    // Rising painted streaks. Solid little shapes moved here on the graphics chip: no blending, hardly any pixels.
    Properties
    {
        _LowColor ("Color at the Bottom", Color) = (1,0.72,0.36,1)
        _HighColor ("Color at the Top", Color) = (1,0.97,0.85,1)
        _Speed ("Rise Speed (blocks per second)", Float) = 3.4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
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
                half4 _LowColor;
                half4 _HighColor;
                float _Speed;
            CBUFFER_END

            // normalOS holds the sideways offset; uv is start, blocks along the streak, speed, column height.
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 colorFog : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float height = v.uv.w;
                float t = frac(v.uv.x + _Time.y * _Speed * v.uv.z / height);
                float3 centre = v.positionOS.xyz + float3(0, t * height, 0);
                float size = smoothstep(0.0, 0.08, t) * smoothstep(1.0, 0.72, t);
                size *= smoothstep(3.0, 8.0, distance(TransformObjectToWorld(centre), _WorldSpaceCameraPos)); // never in the way up close
                float3 p = centre + (v.normalOS + float3(0, v.uv.y, 0)) * size;
                o.positionCS = TransformObjectToHClip(p);
                o.colorFog = half4(lerp(_LowColor.rgb, _HighColor.rgb, t), ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                return half4(MixFog(i.colorFog.rgb, i.colorFog.a), 1);
            }
            ENDHLSL
        }
    }
}
