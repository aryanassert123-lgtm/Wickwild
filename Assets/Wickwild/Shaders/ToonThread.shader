Shader "Wickwild/Toon Thread"
{
    // Three strands of light twisting between the block and the lantern, with sparks running along them.
    Properties
    {
        _From ("From (block)", Vector) = (0,0,0,0)
        _To ("To (lantern)", Vector) = (0,1,0,0)
        _Power ("Power", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest+20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ToonLight.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _From, _To;
                float _Power;
            CBUFFER_END

            struct Attributes { float3 strip : POSITION; }; // x along, y side -1..1, z strand 0..2
            struct Varyings { float4 positionCS : SV_POSITION; half3 uv : TEXCOORD0; };

            float3 Strand(float t, float strand, float3 a, float3 b)
            {
                float turn = t * 9 - _Time.y * 7 + strand * 2.094;
                float bulge = sin(t * 3.14159) * (0.10 + 0.05 * sin(_Time.y * 3 + strand));
                float3 p = lerp(_From.xyz, _To.xyz, t);
                p.y += sin(t * 3.14159) * 0.12;
                return p + (a * cos(turn) + b * sin(turn)) * bulge;
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 along = normalize(_To.xyz - _From.xyz + 0.0001);
                float3 a = normalize(cross(along, float3(0.13, 1, 0.07))), b = cross(along, a);
                float t = v.strip.x;
                float3 p = Strand(t, v.strip.z, a, b), ahead = Strand(t + 0.02, v.strip.z, a, b);
                float3 side = normalize(cross(ahead - p, _WorldSpaceCameraPos - p));
                p += side * v.strip.y * 0.022 * _Power * (0.5 + 0.9 * t);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.strip;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half run = frac(i.uv.x * 3.5 - _Time.y * 2.6 + i.uv.z * 0.37);
                clip(0.8 - abs(i.uv.y) * (0.75 + run * 0.6)); // sparks are fat in front and thin behind
                return half4(Heat(0.45 + 0.6 * (1 - run)), 1);
            }
            ENDHLSL
        }
    }
}
