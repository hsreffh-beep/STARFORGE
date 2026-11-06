// STARFORGE: the soft shade a wall casts on the floor just south of it (View/WallDepth.cs). uv.y 0 = at the wall,
// 1 = where it has faded out. No drawn band: only a gradient of darkness with a touch of night blue.
Shader "Starforge/WallFace"
{
    Properties { _MainTex ("Unused", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float a = pow(1.0 - saturate(i.uv.y), 2.2) * 0.42;
                return fixed4(0.01, 0.02, 0.06, a);
            }
            ENDCG
        }
    }
}
