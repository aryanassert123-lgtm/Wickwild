Shader "Wickwild/Toon Arrival"
{
    // Pieces of light that spiral in and become Wick.
    Properties
    {
        _FarColor ("Color Far Out", Color) = (0.25,0.95,0.85,1)
        _NearColor ("Color Close In", Color) = (1,0.82,0.42,1)
        _Age ("Age", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _FarColor, _NearColor;
                float _Age;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 path : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float t = saturate((_Age - v.path.z * 0.6) / 0.62);   // 0 far out, 1 arrived
                float left = (1 - t) * (1 - t);
                float a = v.path.x + left * 5.0 + _Age * 1.5;
                float3 centre = float3(cos(a), 0, sin(a)) * (0.22 + v.path.w * left);
                centre.y = v.path.y + left * (1.1 - v.path.y) * 0.8 + 0.5 * sin(t * 3.14159) * left;
                float size = smoothstep(0.0, 0.15, t) * (1 - smoothstep(0.86, 1.0, t)) * 1.5;
                float3 ws = TransformObjectToWorld(centre);
                size *= smoothstep(0.5, 1.4, distance(ws, _WorldSpaceCameraPos)); // never right in front of the eye
                float s = sin(a * 2), c = cos(a * 2);
                float3 q = v.positionOS.xyz, n = v.normalOS;
                q.xz = float2(c * q.x - s * q.z, s * q.x + c * q.z);
                n.xz = float2(c * n.x - s * n.z, s * n.x + c * n.z);
                o.positionCS = TransformWorldToHClip(ws + q * size);
                o.color = lerp(_FarColor.rgb, _NearColor.rgb, smoothstep(0.25, 0.8, t)) * (0.86 + 0.2 * step(0.3, n.y + n.x * 0.4));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(i.color, 1); }
            ENDHLSL
        }
    }
}
