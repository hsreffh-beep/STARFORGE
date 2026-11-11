// Slow, low-contrast convection for pressure/atmosphere overlays. It preserves the source mask and adds only subtle
// moving cyan wisps so the gas layer feels alive without looking like a noisy particle effect.
Shader "Starforge/Atmosphere"
{
    Properties { _MainTex ("Atmosphere mask", 2D) = "black" {} }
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
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 uv = i.uv;
                float waveA = sin(uv.x * 31.0 + uv.y * 13.0 + t * 0.75);
                float waveB = cos(uv.y * 27.0 - uv.x * 17.0 - t * 0.58);
                float2 drift = float2(waveA, waveB) * 0.0017;
                fixed4 c = tex2D(_MainTex, uv + drift) * i.color;
                if (c.a < 0.003) return c;
                float flow = 0.5 + 0.25 * waveA + 0.25 * waveB;
                float eddy = sin((uv.x * 9.0 - uv.y * 6.0) + t * 0.42) * 0.5 + 0.5;
                c.rgb = lerp(c.rgb, float3(0.20, 0.72, 0.92), saturate((flow * 0.10 + eddy * 0.035)));
                c.rgb += float3(0.012, 0.032, 0.045) * flow;
                c.a *= 0.87 + 0.10 * flow;
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
