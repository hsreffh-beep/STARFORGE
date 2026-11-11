// Beveled wall caps. uv2.x is an open-side bit mask (1 N, 2 S, 4 E, 8 W); uv2.y seeds per-tile wear.
Shader "Starforge/WallRelief"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off
        Blend DstColor SrcColor
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 m : TEXCOORD1; float2 w : TEXCOORD2; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.m = v.uv2; o.w = v.vertex.xy; return o; }
            float bit (float m, float b) { return step(0.5, fmod(floor(m / b), 2.0)); }
            float hash (float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            fixed4 frag (v2f i) : SV_Target
            {
                float m = i.m.x;
                float x = i.uv.x, y = i.uv.y;
                float north = 1.0 - smoothstep(0.0, 0.16, y);
                float west = 1.0 - smoothstep(0.0, 0.14, x);
                float south = 1.0 - smoothstep(0.0, 0.22, 1.0 - y);
                float east = 1.0 - smoothstep(0.0, 0.18, 1.0 - x);
                float v = 0.5;
                v += bit(m, 1.0) * north * 0.22;
                v += bit(m, 8.0) * west * 0.16;
                v -= bit(m, 2.0) * south * 0.20;
                v -= bit(m, 4.0) * east * 0.18;
                // Fine plate seams, only a shade, to give wide wall runs a little readable depth.
                float seamX = 1.0 - smoothstep(0.006, 0.022, abs(frac(x * 4.0) - 0.5));
                float seamY = 1.0 - smoothstep(0.006, 0.022, abs(frac(y * 4.0) - 0.5));
                v -= max(seamX, seamY) * 0.018;
                float n = hash(floor(i.w * 32.0) + i.m.y);
                v *= 0.985 + n * 0.03;
                float3 c = float3(v, v, v);
                c = lerp(c, c * float3(0.88, 0.94, 1.08), step(v, 0.5));
                return fixed4(c, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
