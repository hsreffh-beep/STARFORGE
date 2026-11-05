// STARFORGE: a cold glint across window glass (View/WallDepth.cs), added on top, drifting slowly.
Shader "Starforge/WindowGlint"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 w : TEXCOORD1; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.w = v.vertex.xy; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float d = i.uv.x + (1.0 - i.uv.y) * 0.8 + sin(_Time.y * 0.3 + i.w.x * 0.4) * 0.1;
                float s = smoothstep(0.07, 0.0, abs(frac(d * 0.5) - 0.42)) * 0.11 + smoothstep(0.03, 0.0, abs(frac(d * 0.5) - 0.52)) * 0.06;
                return fixed4(s * 0.6, s * 0.85, s, 1.0);
            }
            ENDCG
        }
    }
}
