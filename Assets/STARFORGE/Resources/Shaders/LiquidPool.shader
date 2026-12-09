// Liquid on the floor (FloorLiquidView): the vertex colour is the mix and its depth (alpha); swells and caustic lines
// drift over it on the art's 32-pixel grid, so a flooded corridor ripples instead of lying flat.
Shader "Starforge/LiquidPool"
{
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
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 w : TEXCOORD0; float4 color : COLOR; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.w = mul(unity_ObjectToWorld, v.vertex).xy;
                o.color = v.color;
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
                float2 w = (floor(i.w * 32.0) + 0.5) / 32.0;
                float a = noise(w * 1.8 + float2(t * 0.4, t * 0.25));
                float b = noise(w * 2.3 - float2(t * 0.3, -t * 0.35));
                float caustic = step(0.88, pow(saturate(1.0 - abs(a - b) * 4.0), 3.0));
                float swell = floor((sin(dot(w, float2(0.6, 0.8)) * 3.0 - t * 1.4) * 0.5 + 0.5) * 3.0) / 3.0;
                fixed4 c = i.color;
                c.rgb = c.rgb * (0.85 + swell * 0.2) + caustic * 0.25;
                c.a = saturate(c.a + caustic * 0.1);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
