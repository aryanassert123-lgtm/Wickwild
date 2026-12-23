Shader "Wickwild/Toon Sky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.33,0.42,0.78,1)
        _MidColor ("Middle", Color) = (0.68,0.66,0.92,1)
        _HorizonColor ("Horizon", Color) = (1,0.82,0.74,1)
        _BelowColor ("Below", Color) = (0.62,0.58,0.84,1)
        _CloudColor ("Clouds", Color) = (1,0.95,0.93,1)
        _CloudShade ("Cloud Shade", Color) = (0.86,0.76,0.9,1)
        _SunColor ("Sun", Color) = (1,0.94,0.74,1)
        _CloudAmount ("Cloud Amount", Range(0,1)) = 0.48
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor, _MidColor, _HorizonColor, _BelowColor, _CloudColor, _CloudShade, _SunColor;
                float _CloudAmount;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.dir = positionOS.xyz;
                return o;
            }

            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);
            half Cloud(float2 p) { return SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, p / 8).g; }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 c = lerp(_HorizonColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.22, d.y));
                c = lerp(c, _TopColor.rgb, smoothstep(0.18, 0.75, d.y));
                c = lerp(c, _BelowColor.rgb, smoothstep(0.0, -0.35, d.y));

                // Sun: a crisp disc with two flat halos.
                float s = dot(d, GetMainLight().direction);
                c = lerp(c, _SunColor.rgb, step(0.972, s) * 0.18);
                c = lerp(c, _SunColor.rgb, step(0.986, s) * 0.3);
                c = lerp(c, _SunColor.rgb * 1.6, smoothstep(0.9948, 0.9952, s));

                // Flat, cut-paper clouds in two tones.
                if (d.y > 0.02)
                {
                    float2 p = d.xz / (d.y + 0.18) * 1.5 + _Time.y * float2(0.012, 0.004);
                    float n = Cloud(p), cut = 1 - _CloudAmount;
                    float mask = smoothstep(cut, cut + 0.015, n) * smoothstep(0.02, 0.14, d.y);
                    float shade = smoothstep(cut + 0.07, cut + 0.085, Cloud(p + float2(0.05, 0.08)));
                    c = lerp(c, lerp(_CloudShade.rgb, _CloudColor.rgb, shade), mask * 0.9);
                }
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
