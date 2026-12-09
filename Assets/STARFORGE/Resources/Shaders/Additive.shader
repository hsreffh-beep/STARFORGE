// Additive sprite shader for lamp halos, screens and fire glow.
Shader "Starforge/Additive"
{
    Properties { _MainTex ("Sprite", 2D) = "white" {} [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off
        Cull Off
        Blend SrcAlpha One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 _RendererColor;   // a sprite renderer's colour where the engine passes it this way (newer Unity), else white
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _RendererColor;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv) * i.color;
                float2 q = i.uv - 0.5;
                float radial = saturate(1.0 - length(q) * 1.35);
                float breathe = 0.975 + 0.025 * sin(_Time.y * 1.65 + q.y * 5.0);
                float shimmer = 0.985 + 0.015 * sin(_Time.y * 3.1 + q.x * 11.0 + q.y * 7.0);
                c.rgb *= breathe * shimmer;
                c.a *= lerp(0.96, 1.0, radial);
                return c;
            }
            ENDCG
        }
    }
}
