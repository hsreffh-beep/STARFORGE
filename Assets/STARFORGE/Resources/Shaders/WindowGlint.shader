// Cold, restrained reflections on glass: two drifting highlights and a soft vertical edge catch.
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
                float2 uv = i.uv;
                float t = _Time.y;
                float diagonal = uv.x + (1.0 - uv.y) * 0.8;
                float drift = sin(t * 0.32 + i.w.x * 0.4) * 0.08;
                float bandA = exp(-abs(frac((diagonal + drift) * 0.5) - 0.42) * 72.0);
                float bandB = exp(-abs(frac((diagonal * 0.72 - t * 0.025) * 0.5) - 0.51) * 110.0) * 0.55;
                float edge = pow(saturate(1.0 - abs(uv.x * 2.0 - 1.0)), 5.0);
                float shimmer = 0.85 + 0.15 * sin(t * 1.4 + uv.y * 13.0 + uv.x * 7.0);
                float s = (bandA * 0.045 + bandB * 0.026 + edge * 0.012) * shimmer;
                return fixed4(s * 0.58, s * 0.82, s, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
