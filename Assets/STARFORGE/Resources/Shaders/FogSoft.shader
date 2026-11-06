// Fog of war: the per-tile visibility map drawn with a soft 9-tap blur, so the edge of what is seen is a gentle
// gradient rather than tile steps, and the dark is a deep space blue.
Shader "Starforge/FogSoft"
{
    Properties
    {
        _MainTex ("Visibility", 2D) = "white" {}
        _Color ("Dark", Color) = (0.008, 0.016, 0.047, 0.95)
        _Spread ("Blur in texels", Float) = 0.75
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            float _Spread;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float2 d = _MainTex_TexelSize.xy * _Spread;
                float a = tex2D(_MainTex, i.uv).a * 0.25;
                a += (tex2D(_MainTex, i.uv + float2(d.x, 0)).a + tex2D(_MainTex, i.uv - float2(d.x, 0)).a
                    + tex2D(_MainTex, i.uv + float2(0, d.y)).a + tex2D(_MainTex, i.uv - float2(0, d.y)).a) * 0.125;
                a += (tex2D(_MainTex, i.uv + d).a + tex2D(_MainTex, i.uv - d).a
                    + tex2D(_MainTex, i.uv + float2(d.x, -d.y)).a + tex2D(_MainTex, i.uv + float2(-d.x, d.y)).a) * 0.0625;
                a = smoothstep(0.0, 1.0, a);
                return fixed4(_Color.rgb, a * _Color.a);
            }
            ENDCG
        }
    }
}
