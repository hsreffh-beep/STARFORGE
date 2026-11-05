// STARFORGE: relief on wall tops (View/WallDepth.cs), multiplied in like the light map (0.5 = unchanged):
// light from the upper left lifts the north and west edges that face open floor, the south and east ones fall into shade.
// uv2.x: open sides (1 N, 2 S, 4 E, 8 W); uv2.y: a per-tile seed for grime.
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
                float x = i.uv.x, top = i.uv.y;           // uv.y 0 = north edge
                float v = 0.5;
                v += bit(m, 1.0) * smoothstep(0.16, 0.0, top) * 0.22;           // north edge, lit
                v += bit(m, 8.0) * smoothstep(0.14, 0.0, x) * 0.16;             // west edge, lit
                v -= bit(m, 2.0) * smoothstep(0.22, 0.0, 1.0 - top) * 0.2;      // south edge, in shade (the face continues it)
                v -= bit(m, 4.0) * smoothstep(0.18, 0.0, 1.0 - x) * 0.18;       // east edge, in shade
                float n = hash(floor(i.w * 8.0) + i.m.y);
                v *= 0.96 + n * 0.08;
                float3 c = float3(v, v, v);
                c = lerp(c, c * float3(0.9, 0.95, 1.08), step(v, 0.5));
                return fixed4(c, 1.0);
            }
            ENDCG
        }
    }
}
