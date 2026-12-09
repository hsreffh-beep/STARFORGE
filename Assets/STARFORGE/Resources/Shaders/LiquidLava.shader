// Molten rock that moves: a slow flowing crust of dark red with brighter orange-yellow seams that open and close.
// Drawn additively above the light map, so lava glows in the dark by itself (it is a light source, not lit).
Shader "Starforge/LiquidLava"
{
    Properties
    {
        _Strength ("Strength", Float) = 0.3
        _LavaMask ("Lava mask", 2D) = "white" {}
        _MapSize ("Map size", Vector) = (1, 1, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off
        Cull Off
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Strength;
            sampler2D _LavaMask;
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
            float hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }
            float fbm (float2 p)
            {
                float v = 0.0, a = 0.5;
                for (int k = 0; k < 4; k++) { v += a * noise(p); p = p * 2.03 + float2(1.7, 9.2); a *= 0.5; }
                return v;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 px = floor(i.w * 32.0);
                float2 w = (px + 0.5) / 32.0;   // one value per art pixel, like the sprites
                // the lava's own extent (one texel a tile, read smoothed): the glow dies away in a ragged pixel line at
                // the shore instead of stopping at the square edge of the tile, and the crust cools darker there
                float m = _MapSize.x > 1.5 ? tex2D(_LavaMask, w / _MapSize.xy).r : 1.0;
                float edgeN = hash(px * 0.37) * 0.12 + noise(w * 3.0) * 0.18;
                float inside = smoothstep(0.42, 0.62, m - 0.12 + edgeN);
                if (inside <= 0.001) return fixed4(0, 0, 0, 1);
                // domain-warped flow: the crust drifts and folds slowly
                float2 p = w * 0.55;
                float2 warp = float2(fbm(p + float2(0.0, t * 0.05)), fbm(p + float2(5.2, -t * 0.04)));
                float n = fbm(p * 1.4 + warp * 1.8 + float2(t * 0.03, -t * 0.02));
                float seams = 1.0 - abs(n * 2.0 - 1.0);            // bright lines where the crust parts
                seams = pow(saturate(seams), 6.0);
                float pulse = 0.85 + 0.15 * sin(t * 0.9 + n * 6.28);
                float3 crust = float3(0.38, 0.05, 0.01) * (0.6 + 0.6 * n);
                float3 hot = lerp(float3(1.0, 0.36, 0.05), float3(1.0, 0.85, 0.35), seams);
                float3 c = crust + hot * seams * pulse * 1.3;
                float rim = 1.0 - smoothstep(0.62, 0.95, m);
                c *= lerp(1.0, 0.55, rim);
                c += float3(0.6, 0.12, 0.02) * rim * inside * 0.35;   // a hot glowing lip where it meets rock
                return fixed4(c * _Strength * inside, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
