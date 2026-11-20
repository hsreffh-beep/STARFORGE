// Multiplies the scene by a light map (2x modulate: 0.5 in the map = unchanged, 1.0 = twice as bright).
// The map (2 x 2 texels a tile) is read with a cubic B-spline (four bilinear taps): no texel steps or diamond edges,
// light falls off in soft round gradients; a touch of noise breaks the 8-bit banding in the dark.
Shader "Starforge/LightOverlay"
{
    Properties { _MainTex ("Light map", 2D) = "gray" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off
        Cull Off
        Blend DstColor SrcColor
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;   // 1/w, 1/h, w, h
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }

            // cubic B-spline weights, folded into 2 x 2 bilinear samples (GPU Gems 2, ch. 20)
            float4 SampleBSpline (float2 uv)
            {
                float2 size = _MainTex_TexelSize.zw;
                float2 st = uv * size - 0.5;
                float2 i = floor(st);
                float2 f = st - i;
                float2 f2 = f * f, f3 = f2 * f;
                float2 w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0;
                float2 w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
                float2 w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0;
                float2 w3 = f3 / 6.0;
                float2 g0 = w0 + w1, g1 = w2 + w3;
                float2 h0 = (w1 / g0) - 1.0 + i + 0.5;
                float2 h1 = (w3 / g1) + 1.0 + i + 0.5;
                float2 inv = _MainTex_TexelSize.xy;
                float4 t00 = tex2D(_MainTex, float2(h0.x, h0.y) * inv);
                float4 t10 = tex2D(_MainTex, float2(h1.x, h0.y) * inv);
                float4 t01 = tex2D(_MainTex, float2(h0.x, h1.y) * inv);
                float4 t11 = tex2D(_MainTex, float2(h1.x, h1.y) * inv);
                return g0.y * (g0.x * t00 + g1.x * t10) + g1.y * (g0.x * t01 + g1.x * t11);
            }

            float Noise (float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            fixed4 frag (v2f i) : SV_Target
            {
                float4 c = SampleBSpline(i.uv);
                c.rgb += (Noise(floor(i.uv * _MainTex_TexelSize.zw * 16.0)) - 0.5) / 255.0;   // dither (from the uv: d3d9 has no pixel position here)
                return c;
            }
            ENDCG
        }
    }
}
