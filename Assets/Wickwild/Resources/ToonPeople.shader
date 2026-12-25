Shader "Wickwild/Toon People"
{
    // People, moved by the graphics card: every pose of every animation lies in one picture, three pixels for each bone.
    // The mesh knows what is skin, hair and cloth, and every person brings their own colours for that.
    Properties
    {
        _LightTint ("Light Tint", Color) = (1,0.97,0.88,1)
        _ShadowTint ("Shadow Tint", Color) = (0.42,0.42,0.72,1)
        _OutlineColor ("Outline Color", Color) = (0.16,0.11,0.27,1)
        _BandSoftness ("Band Softness", Range(0.005,0.3)) = 0.05
    }
    HLSLINCLUDE
    #pragma target 3.5
    #include "Assets/Wickwild/Shaders/ToonCommon.hlsl"
    Texture2D<float4> _WickPoses;
    float4 _Colours[7];  // by kind; 0 is not used
    float4 _ClipA, _ClipB; // first frame, frames, frames a second (below zero: only once), start
    float4 _Change;      // when the change from A to B began, how long it takes
    float4 _Shape;       // size of the head, turn of the head, nod, white of a blow until

    struct Attributes
    {
        float4 positionOS : POSITION;
        float3 normalOS : NORMAL;
        half4 color : COLOR;        // a: kind / 8
        float3 corner : TEXCOORD0;
        float4 bones : TEXCOORD1;   // two bones and the share of the first
    };

    int FrameOf(float4 clip)
    {
        float f = max(0, (_Time.y - clip.w) * abs(clip.z));
        f = clip.z > 0 ? fmod(f, clip.y) : min(f, clip.y - 1);
        return (int)(clip.x + f);
    }
    float3x4 Bone(int bone, int frame)
    {
        return float3x4(_WickPoses.Load(int3(bone * 3, frame, 0)), _WickPoses.Load(int3(bone * 3 + 1, frame, 0)), _WickPoses.Load(int3(bone * 3 + 2, frame, 0)));
    }
    float3x4 Pose(int2 b, float share, int frame)
    {
        float3x4 m = Bone(b.x, frame);
        if (share < 0.99) m = m * share + Bone(b.y, frame) * (1 - share);
        return m;
    }
    void Move(Attributes v, out float3 place, out float3 n, out float3 corner)
    {
        int2 b = (int2)(v.bones.xy * 255 + 0.5);
        float3x4 m = Pose(b, v.bones.z, FrameOf(_ClipB));
        float k = saturate((_Time.y - _Change.x) / max(_Change.y, 0.001));
        if (k < 1) m = lerp(Pose(b, v.bones.z, FrameOf(_ClipA)), m, k * k * (3 - 2 * k));
        place = mul(m, float4(v.positionOS.xyz, 1));
        n = mul((float3x3)m, v.normalOS);
        corner = mul((float3x3)m, v.corner);
        if (b.x == 14 && v.bones.z > 0.5)
        {
            // The head turns to what it looks at. Children have larger ones.
            float3 neck = mul(m, float4(0, 1.22, 0, 1));
            float s, c, t, d;
            sincos(_Shape.y, s, c);
            sincos(_Shape.z, t, d);
            float3x3 turn = mul(float3x3(c, 0, s, 0, 1, 0, -s, 0, c), float3x3(1, 0, 0, 0, d, -t, 0, t, d));
            place = neck + mul(turn, place - neck) * _Shape.x;
            n = mul(turn, n);
            corner = mul(turn, corner);
        }
    }
    half3 Straight(half3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
    ENDHLSL
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+6" }
        Pass
        {
            Name "People"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; float4 shadowCoord : TEXCOORD3; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p, n, c;
                Move(v, p, n, c);
                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(n);
                int kind = (int)(v.color.a * 8 + 0.5);
                half3 tone = kind == 0 ? v.color.rgb : saturate(_Colours[kind].rgb * v.color.rgb * 1.7);
                o.color = half4(Straight(tone), ComputeFogFactor(o.positionCS.z));
                o.shadowCoord = VertexShadowCoord(o.positionWS);
                return o;
            }
            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                half3 n = normalize(i.normalWS) * (front ? 1 : -1);
                Light sun = GetMainLight();
                half shadow = smoothstep(0.2, 0.7, SunShadow(i.shadowCoord, i.positionWS));
                half lit = ToonBand(saturate(dot(n, sun.direction)) * shadow, _BandSoftness), dark = _WickNight.a;
                half3 light = lerp(_ShadowTint.rgb * (1 - _WickNight.rgb) * (0.92 + 0.12 * n.y), _LightTint.rgb * sun.color, lit);
                light += LampLight(i.positionWS, n) * (1.2 + 1.0 * dark) * lerp(1, half3(1.05, 0.86, 0.66), dark);
                half rim = pow(1 - saturate(dot(n, GetWorldSpaceNormalizeViewDir(i.positionWS))), 4);
                light += smoothstep(0.35, 0.45, rim) * 0.22 * (0.3 + 0.7 * lit) * (1 - 0.7 * dark);
                half3 color = i.color.rgb * light;
                if (_Time.y < _Shape.w) color = half3(1, 0.95, 0.82);
                return half4(MixFog(color, i.color.a), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "InkOutline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p, n, c;
                Move(v, p, n, c);
                float3 ws = TransformObjectToWorld(p);
                float far = distance(ws, _WorldSpaceCameraPos);
                ws += TransformObjectToWorldDir(c + 1e-4) * 0.017 * clamp(far * 0.12, 0.35, 1.6) * saturate((34 - far) * 0.1);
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
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(Attributes v) : SV_POSITION
            {
                float3 p, n, c;
                Move(v, p, n, c);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(p), TransformObjectToWorldNormal(n), _LightDirection)));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct Varyings { float4 positionCS : SV_POSITION; float3 n : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p, n, c;
                Move(v, p, n, c);
                o.positionCS = TransformObjectToHClip(p);
                o.n = TransformObjectToWorldNormal(n);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
