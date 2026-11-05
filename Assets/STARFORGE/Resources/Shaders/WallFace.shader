// STARFORGE: the front face of a wall, window or doorway (View/WallDepth.cs). uv.y 0 = top edge, 1 = the foot;
// uv2.x: 1 wall, 2 window, 3 doorway. The colour is the wall's own (vertex colour).
Shader "Starforge/WallFace"
{
    Properties { _MainTex ("Pattern", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float kind : TEXCOORD1; fixed4 col : COLOR; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.kind = v.uv2.x; o.col = v.color; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float y = i.uv.y;
                float pat = tex2D(_MainTex, i.uv).r;
                // lift dark wall colours so the plates read, keep their hue
                float3 tint = i.col.rgb;
                float tl = max(max(tint.r, tint.g), tint.b);
                tint = tint * (0.62 / max(0.2, tl)) * 0.5 + tint * 0.5 + 0.06;
                float k = i.kind;
                float isWin = step(1.5, k) * step(k, 2.5);
                float isDoor = step(2.5, k);
                // light from above: a bright lip, then the plates darkening and turning blue toward the floor
                float shade = lerp(1.0, 0.42, smoothstep(0.08, 1.0, y));
                float lip = smoothstep(0.14, 0.0, y) * 0.9;
                float3 c = tint * (0.45 + 0.75 * pat) * shade + lip * (tint + 0.12);
                c = lerp(c, c * float3(0.55, 0.66, 1.0), smoothstep(0.3, 1.0, y) * 0.7);
                // doorway: a dark recess between two frame posts
                float post = step(i.uv.x, 0.12) + step(0.88, i.uv.x);
                c = lerp(c, lerp(float3(0.03, 0.04, 0.07), c * 1.1, post), isDoor * step(0.18, y));
                // window: dark frame, glass that shows the dark beyond with a cold sheen
                float frame = step(y, 0.16) + step(0.86, y) + step(i.uv.x, 0.06) + step(0.94, i.uv.x);
                float3 glass = float3(0.12, 0.2, 0.3) + smoothstep(0.5, 0.0, abs(i.uv.x - y * 0.6 - 0.25)) * 0.18;
                c = lerp(c, lerp(glass, c * 0.6, saturate(frame)), isWin);
                // a soft contact shadow at the foot
                c *= 1.0 - smoothstep(0.82, 1.0, y) * 0.35;
                return fixed4(c, 1.0);
            }
            ENDCG
        }
    }
}
