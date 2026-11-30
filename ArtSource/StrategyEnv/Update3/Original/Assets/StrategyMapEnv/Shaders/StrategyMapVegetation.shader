// Built-in Render Pipeline. Двусторонний cutout + «живая» анимация без костей:
// R = вертексное AO, G = фаза карточки, B = вес дрожания листвы, A = вес покачивания.
// Ветер идёт волнами по карте; юниты (VegetationPush) раздвигают кусты.
Shader "StrategyMap/Vegetation"
{
    Properties
    {
        _MainTex ("Albedo (RGB) Alpha (A)", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _AOStrength ("Vertex AO", Range(0,1)) = 1
        _WindDir ("Wind Direction (xz)", Vector) = (0.94, 0, 0.33, 0)
        _WindStrength ("Wind Strength", Range(0,3)) = 1
        _WindSpeed ("Wind Speed", Range(0,4)) = 1
        _FlutterStrength ("Leaf Flutter", Range(0,3)) = 1
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Lambert vertex:vert alphatest:_Cutoff addshadow fullforwardshadows
        sampler2D _MainTex; fixed4 _Tint; half _AOStrength, _WindStrength, _WindSpeed, _FlutterStrength; float4 _WindDir;
        uniform float4 _VegPush[8]; uniform float _VegPushCount;
        struct Input { float2 uv_MainTex; fixed4 color : COLOR; };
        void vert (inout appdata_full v)
        {
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 nw = UnityObjectToWorldNormal(v.normal);
            float t = _Time.y * _WindSpeed;
            float2 D = normalize(_WindDir.xz + 1e-5);
            float ph = dot(wp.xz, D);
            float gust = 0.6 * sin(t * 0.9 + ph * 0.12) + 0.4 * sin(t * 1.7 + ph * 0.31 + 1.3);
            float sway = (gust * 0.6 + 0.5) * v.color.a * _WindStrength;
            float3 off = float3(D.x * sway * 0.18, -abs(sway) * 0.04, D.y * sway * 0.18);
            off += nw * sin(t * 6.5 + v.color.g * 6.2832 + wp.x * 1.7) * v.color.b * _FlutterStrength * 0.025;
            for (int i = 0; i < 8; i++)
            {
                if (i >= (int)_VegPushCount) break;
                float2 d = wp.xz - _VegPush[i].xz; float dist = length(d);
                float f = saturate(1.0 - dist / max(_VegPush[i].w, 0.01));
                off.xz += (d / max(dist, 1e-3)) * f * f * v.color.a * 0.6;
                off.y -= f * f * v.color.a * 0.15;
            }
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, off);
        }
        void surf (Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Tint;
            o.Albedo = c.rgb * lerp(1, IN.color.r, _AOStrength);
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
