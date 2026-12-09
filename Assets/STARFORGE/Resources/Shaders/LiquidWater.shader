// Water that is alive, on the art's own 32-pixel grid (no smooth gradients): a body that darkens away from the shore,
// swells of light and shade rolling across it, caustic lines drifting over the shallows, glints that flash and go,
// and a line of surf that breaks against every shore and draws back (the shores come from _Shore: one texel a tile,
// 1 water, 0 land, read smoothed). Drawn under the light map, so lamps and the day light it like everything else.
Shader "Starforge/LiquidWater"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.2, 0.47, 0.72, 0.3)
        _Shore ("Shore mask", 2D) = "white" {}
        _MapSize ("Map size", Vector) = (1, 1, 0, 0)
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
            fixed4 _Tint;
            sampler2D _Shore;
            float4 _MapSize;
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
            float Wet (float2 w)
            {
                if (_MapSize.x < 2.0) return 1.0;
                return tex2D(_Shore, w / _MapSize.xy).r;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 px = floor(i.w * 32.0);
                float2 w = (px + 0.5) / 32.0;                      // one value per art pixel: crisp, like the sprites
                // how far into the water (0 at the shore line, 1 a tile or more out), from the smoothed water mask
                float wet = Wet(w);
                float deep = saturate(Wet(w + float2(0.9, 0)) * Wet(w - float2(0.9, 0)) * Wet(w + float2(0, 0.9)) * Wet(w - float2(0, 0.9)));
                float d = saturate((wet - 0.5) * 2.0);
                // swells: long bands of light and shade rolling slowly across, posterised to a few flat steps
                float swell = sin(dot(w, float2(0.55, 0.83)) * 2.4 - t * 0.9 + noise(w * 0.35 + t * 0.05) * 3.0);
                float swell2 = sin(dot(w, float2(-0.7, 0.4)) * 3.7 - t * 1.3 + noise(w * 0.6 - t * 0.07) * 2.0);
                float band = floor((swell * 0.6 + swell2 * 0.4) * 2.5 + 0.5) / 2.5;
                // caustic lines, strongest in the shallows
                float a = noise(w * 1.6 + float2(t * 0.35, t * 0.21));
                float b = noise(w * 2.1 - float2(t * 0.27, -t * 0.31));
                float caustic = step(0.86, pow(saturate(1.0 - abs(a - b) * 4.0), 3.0));
                // glints: single pixels that flash for a moment
                float glint = step(0.9975, hash(px + floor(t * 3.0 + hash(px) * 11.0)));
                fixed4 c = _Tint;
                c.rgb = lerp(c.rgb * 1.25 + float3(0.04, 0.1, 0.08), c.rgb * 0.62, deep);   // shallows light and green, deep water dark
                c.rgb += band * 0.045;
                c.rgb += float3(0.5, 0.78, 0.9) * caustic * (0.22 + 0.3 * (1.0 - deep));
                c.rgb += glint * 0.55;
                c.a = saturate(_Tint.a + deep * 0.28 + caustic * 0.12 + glint * 0.5);
                // surf: a line that runs up the shore and draws back, broken up, never a ruled line
                float s1 = frac(t * 0.22 + noise(w * 0.8) * 0.5);
                float edge = abs(d - (0.08 + s1 * 0.5));
                float surf = step(edge, 0.045) * (1.0 - s1) * (1.0 - deep);
                float rim = step(d, 0.12) * (1.0 - deep);
                float foam = saturate(surf * 0.85 + rim * (0.55 + 0.25 * sin(t * 2.0 + w.x * 3.0)));
                foam *= step(0.35, noise(w * 6.0 + t * 0.4));
                c.rgb = lerp(c.rgb, float3(0.9, 0.96, 1.0), foam * 0.85);
                c.a = max(c.a, foam * 0.8);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
