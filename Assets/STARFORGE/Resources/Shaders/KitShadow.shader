// STARFORGE: the floor shadow of a machine's 3D kit. Depth-tested against itself so overlapping triangles darken once.
Shader "Starforge/KitShadow"
{
    Properties { _Shade ("Shade", Float) = 0.4 }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite On
        ZTest Less
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Shade;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); return o; }
            fixed4 frag (v2f i) : SV_Target { return fixed4(0.0, 0.01, 0.03, _Shade); }
            ENDCG
        }
    }
}
