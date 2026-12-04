// Screen-space independent material detail for the station's pixel-art atlases.
// The shader never invents new silhouettes: it layers restrained pixel-scale wear, panel bevels, dirt and lamp glints
// over the source art, keeping the crisp SS13/SS14-style sprite edges intact.
Shader "Starforge/SurfaceDetail"
{
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
        _Mode ("0 floor, 1 structure", Float) = 0
        _Detail ("Detail amount", Range(0, 2)) = 1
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
            float _Mode, _Detail;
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
                float2 f = frac(p), cell = floor(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash(cell), b = hash(cell + float2(1, 0));
                float c = hash(cell + float2(0, 1)), d = hash(cell + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            float3 Light (float2 w)
            {
                float2 uv = saturate(w / max(_SF_MapSize.xy, float2(1, 1)));
                return tex2D(_SF_LightMap, uv).rgb;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv) * i.color;
                if (c.a <= 0.002) return c;
                float2 w = i.world;
                float2 artPixel = floor(w * 32.0);
                float2 p = artPixel / 32.0;
                float lum = dot(c.rgb, float3(0.299, 0.587, 0.114));
                float sat = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
                float fine = hash(artPixel + 13.7);
                float grain = vnoise(p * 8.0 + 3.1) * 0.65 + vnoise(p * 2.1 + 19.4) * 0.35;

                if (_Mode > 1.5)
                {
                    // Natural ground: no tile seams; broad patches of lighter and darker ground, a fine grain on the art's
                    // own pixel grid, and on snow and ice a glitter that comes and goes (lit pixels catching the light).
                    float patchN = vnoise(w * 0.09 + 41.0) * 0.6 + vnoise(w * 0.27 + 7.0) * 0.4;
                    c.rgb *= lerp(0.93, 1.06, patchN) * lerp(0.985, 1.015, fine);
                    float icy = smoothstep(0.62, 0.86, lum) * (1.0 - smoothstep(0.10, 0.30, sat));
                    float tw = step(0.9965, hash(artPixel + floor(_Time.y * 1.7 + hash(artPixel) * 7.0)));
                    float3 l = Light(w);
                    c.rgb += icy * tw * (0.35 + 0.4 * saturate(dot(l, float3(0.33, 0.33, 0.33))));
                    c.rgb = lerp(c.rgb, c.rgb * float3(0.94, 0.97, 1.05), icy * 0.35);
                    return c;
                }
                if (_Mode < 0.5)
                {
                    // Floors: tile-edge shading, scuffed walk paths, patches of dust and soft lamp reflection.
                    float2 f = frac(w);
                    float edge = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
                    float seam = 1.0 - smoothstep(0.012, 0.055, edge);
                    float dust = smoothstep(0.60, 0.91, vnoise(w * 0.37 + 17.0));
                    float scuff = smoothstep(0.84, 0.97, hash(floor(float2(w.x * 3.0, w.y * 19.0))));
                    c.rgb *= lerp(0.972, 1.025, grain) * (1.0 - dust * 0.075 * _Detail);
                    c.rgb *= 1.0 - seam * 0.075 * _Detail;
                    c.rgb = lerp(c.rgb, c.rgb * float3(0.82, 0.86, 0.92), dust * 0.25 * _Detail);
                    c.rgb *= 1.0 - scuff * 0.035 * _Detail;
                    float polish = smoothstep(0.32, 0.78, lum) * (1.0 - dust * 0.74);
                    float3 lightHere = Light(w);
                    float3 reflected = Light(w + float2(0.0, 0.72));
                    float3 spec = max(reflected * 2.0 - 1.0, 0.0);
                    float sheen = dot(max(reflected - lightHere, 0.0), float3(0.299, 0.587, 0.114));
                    c.rgb += spec * polish * (0.65 + 0.35 * grain) * (0.15 + sheen * 0.38) * _Detail;
                    c.rgb += spec * polish * seam * 0.025 * _Detail;
                }
                else
                {
                    // Structures: brushed-metal streaks, edge catches, recessed-panel shade and fine surface wear.
                    float metal = smoothstep(0.34, 0.78, lum) * (1.0 - smoothstep(0.10, 0.34, sat));
                    float brushed = pow(saturate(0.5 + 0.5 * sin(w.y * 37.0 + vnoise(float2(w.x * 2.0, w.y * 0.7)) * 5.0)), 18.0);
                    float scratch = step(0.992, hash(floor(float2(w.x * 5.0, w.y * 27.0)) + 4.0));
                    float panelX = abs(frac(w.x * 0.5) - 0.5);
                    float panelY = abs(frac(w.y * 0.5) - 0.5);
                    float panelEdge = 1.0 - smoothstep(0.008, 0.035, min(panelX, panelY));
                    float3 l = Light(w);
                    float glint = 0.8 + 0.2 * vnoise(p * 6.0 + _Time.y * 0.12);
                    float3 spec = max(l * 2.0 - 1.0, 0.0);
                    c.rgb *= 0.985 + (grain - 0.5) * 0.045 * _Detail;
                    c.rgb += spec * metal * glint * 0.12 * _Detail;
                    c.rgb += metal * brushed * 0.025 * _Detail;
                    c.rgb += metal * scratch * 0.11 * _Detail;
                    c.rgb *= 1.0 - panelEdge * 0.055 * _Detail;
                    // A narrow cool rim lifts bright steel edges without changing alpha or sprite silhouette.
                    c.rgb += float3(0.025, 0.045, 0.065) * metal * (1.0 - panelEdge) * _Detail;
                }
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
