// Molten rock that moves: a slow flowing crust of dark red with brighter orange-yellow seams that open and close.
// Drawn additively above the light map, so lava glows in the dark by itself (it is a light source, not lit).
Shader "Starforge/LiquidLava"
{
    Properties { _Strength ("Strength", Float) = 0.3 }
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
                // domain-warped flow: the crust drifts and folds slowly
                float2 p = i.w * 0.55;
                float2 warp = float2(fbm(p + float2(0.0, t * 0.05)), fbm(p + float2(5.2, -t * 0.04)));
                float n = fbm(p * 1.4 + warp * 1.8 + float2(t * 0.03, -t * 0.02));
                float seams = 1.0 - abs(n * 2.0 - 1.0);            // bright lines where the crust parts
                seams = pow(saturate(seams), 6.0);
                float pulse = 0.85 + 0.15 * sin(t * 0.9 + n * 6.28);
                float3 crust = float3(0.38, 0.05, 0.01) * (0.6 + 0.6 * n);
                float3 hot = lerp(float3(1.0, 0.36, 0.05), float3(1.0, 0.85, 0.35), seams);
                float3 c = crust + hot * seams * pulse * 1.3;
                return fixed4(c * _Strength, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
