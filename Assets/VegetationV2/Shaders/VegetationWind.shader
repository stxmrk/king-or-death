// URP (проверь в своей версии: шейдер написан по стандартному шаблону URP, в Unity не запускался).
Shader "KingOrDeath/VegetationWind"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo (RGB) Alpha (A)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _AOStrength ("Vertex AO", Range(0,1)) = 1
        _WindDir ("Wind Direction (xz)", Vector) = (0.94, 0, 0.33, 0)
        _WindStrength ("Wind Strength", Range(0,3)) = 1
        _WindSpeed ("Wind Speed", Range(0,4)) = 1
        _FlutterStrength ("Leaf Flutter", Range(0,3)) = 1
        _Ambient ("Ambient Boost", Range(0,1)) = 0.2
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; half4 _BaseColor; half _Cutoff; half _AOStrength; half _WindStrength; half _WindSpeed; half _Ambient; float4 _WindDir; half _FlutterStrength;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        float4 _VegPush[8]; float _VegPushCount;
        float _KODWindTime; float _KODWindPreview;
        float3 WindOffset(float3 pws, float3 nws, half4 col)
        {
            float t = lerp(_Time.y, _KODWindTime, _KODWindPreview) * _WindSpeed;
            float2 D = normalize(_WindDir.xz + 1e-5);
            float ph = dot(pws.xz, D);
            float gust = 0.6 * sin(t * 0.9 + ph * 0.12) + 0.4 * sin(t * 1.7 + ph * 0.31 + 1.3);
            float sway = (gust * 0.6 + 0.5) * col.a * _WindStrength;
            float3 off = float3(D.x * sway * 0.18, -abs(sway) * 0.04, D.y * sway * 0.18);
            off += nws * sin(t * 6.5 + col.g * 6.2832 + pws.x * 1.7) * col.b * _FlutterStrength * 0.025;
            for (int i = 0; i < 8; i++)
            {
                if (i >= (int)_VegPushCount) break;
                float2 d = pws.xz - _VegPush[i].xz; float dist = length(d);
                float f = saturate(1.0 - dist / max(_VegPush[i].w, 0.01));
                off.xz += (d / max(dist, 1e-3)) * f * f * col.a * 0.6;
                off.y -= f * f * col.a * 0.15;
            }
            return off;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; half ao : TEXCOORD3; };
            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 pws = TransformObjectToWorld(i.positionOS.xyz);
                float3 nws0 = TransformObjectToWorldNormal(i.normalOS);
                pws += WindOffset(pws, nws0, i.color);
                o.positionWS = pws; o.positionCS = TransformWorldToHClip(pws);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.ao = lerp(1.0h, i.color.r, _AOStrength);
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                clip(tex.a - _Cutoff);
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                Light l = GetMainLight(sc);
                half3 n = normalize(i.normalWS);
                half3 diffuse = l.color * (saturate(dot(n, l.direction)) * l.shadowAttenuation);
                half3 amb = SampleSH(n) + _Ambient;
                return half4(tex.rgb * (diffuse + amb) * i.ao, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertS
            #pragma fragment fragS
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V vertS (A i)
            {
                V o;
                float3 pws = TransformObjectToWorld(i.positionOS.xyz);
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
                pws += WindOffset(pws, nws, i.color);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - pws);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(pws, nws, ld));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE * cs.w);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE * cs.w);
                #endif
                o.positionCS = cs; o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }
            half4 fragS (V i) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertD
            #pragma fragment fragD
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V vertD (A i) { V o; float3 pws = TransformObjectToWorld(i.positionOS.xyz); pws += WindOffset(pws, TransformObjectToWorldNormal(i.normalOS), i.color); o.positionCS = TransformWorldToHClip(pws); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); return o; }
            half4 fragD (V i) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff); return 0; }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Unlit"
}
