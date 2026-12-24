Shader "Wickwild/Toon Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.45,0.9,0.86,0.62)
        _DeepColor ("Deep", Color) = (0.2,0.42,0.75,0.88)
        _FoamColor ("Foam", Color) = (0.95,1,0.97,1)
        _FoamWidth ("Shore Foam Width", Range(0,1)) = 0.28
        _RippleScale ("Ripple Scale", Range(0.1,3)) = 0.75
        _RippleSpeed ("Ripple Speed", Range(0,2)) = 0.55
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "ToonWater"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off // the surface is also seen from below

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _FoamColor;
                float _FoamWidth, _RippleScale, _RippleSpeed;
            CBUFFER_END
            TEXTURE2D(_WickNoise); SAMPLER(sampler_WickNoise);

            // BlockWorld stores depth and shore edges in the mesh, so no depth texture is needed.
            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv0   : TEXCOORD0; // xy cell uv, w depth 0..1
                float4 shore : TEXCOORD1; // land beside: -x +x -z +z
                float3 normalOS : NORMAL;
                float3 flow  : TEXCOORD2; // where the water runs; straight down on the sides of a fall
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 net   : TEXCOORD0;
                float4 cell  : TEXCOORD1; // xy cell uv, z depth, w fog
                nointerpolation half4 shore : TEXCOORD2;
                half4  foam  : TEXCOORD3; // width, running, falling, seen from below
                half   fade  : TEXCOORD4;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                bool falls = v.flow.y < -0.5;
                bool runs = !falls && dot(v.flow, v.flow) > 0.1;
                float wave = sin(_Time.y * 1.3 + ws.x * 0.6 + ws.z * 0.4) * 0.03;
                ws.y += falls ? wave * v.uv0.y * step(0.7, frac(ws.y)) : wave;
                o.positionCS = TransformWorldToHClip(ws);
                float2 p = ws.xz * _RippleScale / 6;
                float t = _Time.y * _RippleSpeed;
                o.net = float4(p + t * float2(0.02, 0.012), p * 0.8 + 0.4 - t * float2(0.014, 0.02));
                if (falls || runs)
                {
                    // Stretch the pattern along the current and carry it with the water.
                    float2 across_along = falls
                        ? float2(abs(v.normalOS.x) > 0.5 ? ws.z : ws.x, -ws.y)
                        : float2(dot(ws.xz, float2(-v.flow.z, v.flow.x)), dot(ws.xz, v.flow.xz));
                    float2 q = across_along * float2(0.2, falls ? 0.05 : 0.075);
                    q.y -= frac(_Time.y * (falls ? 0.3 : 0.17));
                    o.net = float4(q, q * float2(0.7, 1) + 0.4);
                }
                o.fade = saturate((ws.y - 1) / 6);
                o.cell = float4(v.uv0.xy, v.uv0.w, ComputeFogFactor(o.positionCS.z));
                o.foam.yzw = half3(runs || falls, falls, _WorldSpaceCameraPos.y < ws.y && !falls);
                o.shore.rgba = v.shore;
                o.foam.x = _FoamWidth * (0.55 + 0.15 * sin(_Time.y * 1.6 + (ws.x + ws.z) * 2));
                return o;
            }

            half4 _WickNight; // set by DayNight

            half4 Frag(Varyings i) : SV_Target
            {
                half4 color = lerp(_ShallowColor, _DeepColor, floor(i.cell.z * 4 + 0.5) * 0.25);

                // A second pattern bends the net, which makes the lines drift like water.
                half bend = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, i.net.zw).r - 0.5;
                half net = SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, i.net.xy + bend * 0.06).b;
                color = lerp(color, _FoamColor, (1 - smoothstep(0.03, 0.08 + 0.06 * i.foam.y, net)) * (0.22 + 0.3 * i.foam.y));
                color.rgb = lerp(color.rgb, _FoamColor.rgb, 0.22 * i.foam.z);
                // From below, the surface is a bright ceiling.
                color = lerp(color, half4(lerp(_ShallowColor.rgb, _FoamColor.rgb, 0.25 + 0.5 * step(net, 0.09)), 0.8), i.foam.w);

                half4 gap = half4(i.cell.x, 1 - i.cell.x, i.cell.y, 1 - i.cell.y) + (1 - i.shore) * 4;
                half shore = min(min(gap.x, gap.y), min(gap.z, gap.w));
                color = lerp(color, _FoamColor, step(shore, i.foam.x) * 0.85 * (1 - i.foam.z));

                color.a *= i.fade; // water that leaves the island turns to mist
                color.rgb *= 1 - _WickNight.rgb * 0.9;
                color.rgb = MixFog(color.rgb, i.cell.w);
                return color;
            }
            ENDHLSL
        }
    }
}
