// Soft edge for the visibility mask. The CPU line-of-sight caster provides the feathered radial falloff;
// this pass deliberately does not blur neighboring tiles, so hidden rooms remain fully black behind walls.
Shader "Starforge/FogSoft"
{
    Properties
    {
        _MainTex ("Visibility mask", 2D) = "black" {}
        _FogColor ("Fog colour", Color) = (0, 0, 0, 1)
        _Spread ("Edge softness", Float) = 1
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
            fixed4 _FogColor;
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
                float a = tex2D(_MainTex, i.uv).a;
                // Only a tiny curve to keep the CPU-authored gradient smooth; fully hidden tiles stay opaque.
                a = saturate(a * max(0.01, _Spread));
                return fixed4(_FogColor.rgb, a * _FogColor.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
