// Standing water that is alive: a faint blue body with caustic light lines drifting over it and small surface
// ripples. Drawn under the light map, so the pool is lit by the room's lamps like everything else.
Shader "Starforge/LiquidWater"
{
    Properties { _Tint ("Tint", Color) = (0.25, 0.55, 0.8, 0.22) }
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
            fixed4 _Tint;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float2 w : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.w = mul(unity_ObjectToWorld, v.vertex).xy;
                return o;
            }
            float hash (float2 p) { return frac(sin(dot(p, float2(41.3, 289.1))) * 43758.5453); }
            float noise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 p = i.w * 1.6;
                // two layers of noise moving against each other: their thin crossings are the caustic lines
                float a = noise(p + float2(t * 0.35, t * 0.21));
                float b = noise(p * 1.3 - float2(t * 0.27, -t * 0.31));
                float caustic = pow(saturate(1.0 - abs(a - b) * 4.0), 5.0);
                float ripple = sin((i.w.x + i.w.y) * 5.0 + t * 1.6 + a * 4.0) * 0.5 + 0.5;
                fixed4 c = _Tint;
                c.rgb += float3(0.55, 0.8, 0.95) * caustic * 0.55 + 0.04 * ripple;
                c.a = saturate(_Tint.a + caustic * 0.22 + ripple * 0.03);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
