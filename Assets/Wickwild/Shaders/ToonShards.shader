Shader "Wickwild/Toon Shards"
{
    // The little cubes a block turns into. All motion happens here in the vertex shader: pieces work loose while
    // the block is breaking, burst outwards when it gives in, then fly into the lantern as light.
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _Hit ("Hit (block space)", Vector) = (0.5,1,0.5,0)
        _Target ("Lantern (world)", Vector) = (0,0,0,0)
        _Progress ("Progress", Range(0,1)) = 0
        _Age ("Seconds Since The Burst (below 0: still whole)", Float) = -1
        _Life ("Life", Float) = 0.95
        _Amount ("Share Of Pieces", Range(0,1)) = 1
        _Force ("Force", Float) = 1
        _Scale ("Piece Scale", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "ToonLight.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Hit, _Target;
                float _Progress, _Age, _Life, _Amount, _Force, _Scale;
            CBUFFER_END

            struct Attributes
            {
                float3 corner : POSITION;   // of a cube of size 1
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 centre : TEXCOORD0;  // in object space; w is the size of the piece
                float3 middle : TEXCOORD1;  // of the whole block, so pieces fly away from it
            };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; half fog : TEXCOORD0; };

            float3 Spin(float3 v, float3 axis, float angle)
            {
                float s, c;
                sincos(angle, s, c);
                return v * c + cross(axis, v) * s + axis * dot(axis, v) * (1 - c);
            }

            half4 _WickNight; // set by DayNight
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 id = floor(v.centre.xyz * PIECES + 0.01);
                float h = Hash13(id + 1.3), h2 = Hash13(id + 5.1), h3 = Hash13(id + 11.9);
                float3 centre = TransformObjectToWorld(v.centre.xyz);
                float3 outward = TransformObjectToWorldDir(v.centre.xyz - v.middle + (float3(h, h2, h3) - 0.5) * 0.15);
                float3 axis = normalize(float3(h, h2, h3) - 0.5 + 0.001);
                float size = v.centre.w * _Scale, glow, angle;

                if (_Age < 0)
                {
                    // Working loose: lifts off, trembles, turns and shrinks toward the lantern.
                    float k = saturate((_Progress - LooseAt(id, _Hit.xyz)) / 0.3);
                    float3 toLantern = _Target.xyz - centre;
                    centre += outward * (0.10 + 0.22 * k) + toLantern * k * k * 0.45;
                    centre += sin(_Time.y * 31 + h * 40) * 0.012 * outward;
                    size *= step(0.001, k) * (1 - 0.65 * k);
                    angle = k * (2 + 4 * h);
                    glow = 0.05 + 0.65 * k * k;
                }
                else
                {
                    float t = _Age;
                    float3 speed = outward * (1.6 + 2.4 * h) * _Force + float3(0, 1.4 + 2.2 * h2, 0) * _Force;
                    float3 free = centre + speed * t + float3(0, -7, 0) * t * t;
                    // Each piece leaves for the lantern at its own moment, on a curve.
                    float start = _Life * (0.22 + 0.28 * h3), k = saturate((t - start) / (_Life * 0.48));
                    float3 swirl = cross(normalize(_Target.xyz - centre + 0.001), float3(0, 1, 0)) * sin(k * 3.14) * (h - 0.5) * 1.4;
                    centre = lerp(free, _Target.xyz, k * k * (3 - 2 * k) * _Target.w) + swirl * _Target.w;
                    size *= _Target.w > 0.5 ? 1 - 0.8 * k : saturate((_Life - t) / (_Life * 0.4));
                    size *= step(k * _Target.w, 0.995);
                    angle = t * (5 + 9 * h);
                    glow = saturate(1 - t * 9) * 0.6 + k * k;
                }
                size *= step(h2, _Amount);

                float3 n = Spin(TransformObjectToWorldNormal(v.normalOS), axis, angle);
                float3 ws = centre + Spin(TransformObjectToWorldDir(v.corner, false), axis, angle) * size;
                o.positionCS = TransformWorldToHClip(ws);

                Light sun = GetMainLight();
                half lit = dot(n, sun.direction) > 0.15 ? 1 : 0;
                half3 c = v.color.rgb * _Tint.rgb * lerp(half3(0.48, 0.46, 0.74) * (1 - _WickNight.rgb), sun.color, lit);
                o.color = half4(lerp(c, Heat(0.6 + 0.4 * saturate(glow)), smoothstep(0.35, 0.8, glow)), 1); // late, or gold turns teal into grey
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(MixFog(i.color.rgb, i.fog), 1); }
            ENDHLSL
        }
    }
}
