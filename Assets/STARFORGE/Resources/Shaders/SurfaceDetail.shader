// Station surfaces with a little life in them.
// Floors (_Mode 0): soft wear and scuffs at two scales, large faint grime patches, darker seams between tiles, and
// polished light tiles that mirror the lamps above them (the light map sampled a bit to the north, where the lamps hang).
// Structures (_Mode 1): bright, unsaturated pixels (steel, chrome, glass) catch a glint where a lamp lights them,
// and the lower part of each sprite sits a touch darker (contact shade).
// The light map is the renderer's own (_SF_LightMap, 0.5 = unlit neutral); off, it is flat grey and nothing glints.
Shader "Starforge/SurfaceDetail"
{
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
        _Mode ("0 floor, 1 structure", Float) = 0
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
            sampler2D _MainTex;
            sampler2D _SF_LightMap;
            float4 _SF_MapSize;
            float _Mode;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float2 world : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.world = mul(unity_ObjectToWorld, v.vertex).xy;
                return o;
            }

            float hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash(i), b = hash(i + float2(1, 0)), c = hash(i + float2(0, 1)), d = hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float3 Light (float2 w)
            {
                float2 uv = w / max(_SF_MapSize.xy, float2(1, 1));
                return tex2D(_SF_LightMap, uv).rgb;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv) * i.color;
                if (c.a <= 0.002) return c;
                float2 w = i.world;
                float lum = dot(c.rgb, float3(0.299, 0.587, 0.114));
                // art pixels: noise steps on the 32 px grid so it reads as part of the pixel art, not a smear
                float2 px = floor(w * 32.0) / 32.0;
                if (_Mode < 0.5)
                {
                    float n = vnoise(px * 9.0) * 0.6 + vnoise(px * 2.3 + 5.1) * 0.4;
                    float grime = smoothstep(0.58, 0.95, vnoise(w * 0.33 + 17.0));
                    c.rgb *= lerp(0.955, 1.035, n) * (1.0 - grime * 0.1);
                    c.rgb = lerp(c.rgb, c.rgb * float3(0.93, 0.9, 0.82), grime * 0.45);
                    float2 f = frac(w);
                    float e = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
                    c.rgb *= lerp(0.9, 1.0, smoothstep(0.0, 0.04, e));
                    // polished tiles mirror the lamps: light from a little to the north, streaked a bit by the wear
                    float shine = smoothstep(0.4, 0.82, lum) * (1.0 - grime * 0.6);
                    float3 L = Light(w + float2(0.0, 0.55));
                    float3 spec = max(L * 2.0 - 1.05, 0.0);
                    c.rgb += spec * shine * (0.6 + 0.4 * n) * 0.16;
                }
                else
                {
                    float sat = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
                    float metal = smoothstep(0.42, 0.85, lum) * (1.0 - smoothstep(0.08, 0.28, sat));
                    float3 L = Light(w);
                    float glint = 0.75 + 0.25 * vnoise(px * 6.0 + _Time.y * 0.15);
                    c.rgb += max(L * 2.0 - 1.0, 0.0) * metal * glint * 0.14;
                    float fy = frac(w.y);
                    c.rgb *= lerp(0.95, 1.0, smoothstep(0.0, 0.18, fy));   // contact shade at the foot of the sprite's tile
                }
                return c;
            }
            ENDCG
        }
    }
}
