Shader "Wickwild/Toon Town"
{
    // Houses, walls and tents. The colour sits in the corners of the mesh, so everything shares one material.
    // Alpha says what shines: 1 nothing, 0.75 windows at night, 0.5 lanterns at night, 0.25 fire, always.
    Properties
    {
        _LightTint ("Light Tint", Color) = (1,0.97,0.88,1)
        _ShadowTint ("Shadow Tint", Color) = (0.42,0.42,0.72,1)
        _OutlineColor ("Outline Color", Color) = (0.16,0.11,0.27,1)
        _BandSoftness ("Band Softness", Range(0.005,0.3)) = 0.05
    }
    HLSLINCLUDE
    #include "Assets/Wickwild/Shaders/ToonCommon.hlsl"
    half3 Straight(half3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
    ENDHLSL
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Pass
        {
            Name "Town"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2; // a: fog
                float4 shadowCoord : TEXCOORD3;
                nointerpolation half shine : TEXCOORD4;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = half4(Straight(v.color.rgb), ComputeFogFactor(o.positionCS.z));
                o.shadowCoord = VertexShadowCoord(o.positionWS);
                o.shine = v.color.a;
                return o;
            }
            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                half3 n = normalize(i.normalWS) * (front ? 1 : -1), albedo = i.color.rgb, glow = 0;
                // The same broad patches as on the blocks, so houses belong to the land they stand on.
                float2 plane = abs(n.y) > 0.6 ? i.positionWS.xz : float2(i.positionWS.x + i.positionWS.z, i.positionWS.y);
                albedo *= 0.94 + 0.10 * smoothstep(0.47, 0.53, SAMPLE_TEXTURE2D(_WickNoise, sampler_WickNoise, plane * 0.06).r);
                half dark = _WickNight.a;
                if (i.shine < 0.9)
                {
                    half3 warm = half3(1.0, 0.62, 0.22);
                    if (i.shine > 0.6)
                    {
                        // Not every window is lit.
                        half home = step(0.35, Hash21(floor(i.positionWS.xz / 3.0) + floor(i.positionWS.y / 3.0)));
                        glow = warm * 1.25 * dark * home;
                        albedo = lerp(albedo, warm, dark * home * 0.6);
                    }
                    else if (i.shine > 0.4) glow = half3(1.0, 0.78, 0.42) * (0.15 + 1.6 * dark);
                    else
                    {
                        float lick = Hash21(floor(float2(i.positionWS.x + i.positionWS.z, i.positionWS.y) * 7) + floor(_Time.y * 9));
                        glow = lerp(half3(1.0, 0.16, 0.02), half3(1.0, 0.50, 0.08), lick);
                    }
                }
                if (i.shine < 0.4) return half4(MixFog(glow, i.color.a), 1);
                Light sun = GetMainLight();
                half shadow = smoothstep(0.2, 0.7, SunShadow(i.shadowCoord, i.positionWS));
                half lit = ToonBand(saturate(dot(n, sun.direction)) * shadow, _BandSoftness);
                half shade = 1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    shade = lerp(0.65, 1.0, SampleAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)));
                #endif
                half3 light = lerp(_ShadowTint.rgb * (1 - _WickNight.rgb) * (0.88 + 0.12 * n.y), _LightTint.rgb * sun.color, lit) * shade;
                light += LampLight(i.positionWS, n) * (1.2 + 1.0 * dark) * lerp(1, half3(1.05, 0.86, 0.66), dark);
                return half4(MixFog(albedo * light + glow, i.color.a), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "InkOutline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            struct Attributes { float4 positionOS : POSITION; float3 corner : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float far = distance(ws, _WorldSpaceCameraPos);
                ws += TransformObjectToWorldDir(v.corner + 1e-4) * 0.026 * clamp(far * 0.12, 0.25, 2.0) * saturate((66 - far) * 0.06);
                o.positionCS = TransformWorldToHClip(ws);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(MixFog(_OutlineColor.rgb, i.fog), 1); }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 Vert(Attributes v) : SV_POSITION { return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS), _LightDirection))); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 n : TEXCOORD0; };
            Varyings Vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.n = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 Frag(Varyings i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
