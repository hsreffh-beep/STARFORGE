// The gas inside a pipe: a soft stream with brighter pulses running along it at the gas's own speed (uv2.x, tiles a second).
// Vertex colour carries the mixture's colour and density; uv.x is the distance along the run, uv.y the position across it.
Shader "Starforge/PipeGas"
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
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                o.uv2 = v.uv2;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float across = abs(i.uv.y * 2.0 - 1.0);
                float core = 1.0 - smoothstep(0.35, 1.0, across);              // soft edges: a round stream in a round pipe
                float t = _Time.y * i.uv2.x;
                float s = i.uv.x * 2.2 - t + i.uv2.y * 6.28;
                float pulse = pow(0.5 + 0.5 * sin(s * 6.2832 / 1.6), 3.0);      // a bright packet every 0.73 tiles
                float turb = 0.5 + 0.5 * sin(i.uv.x * 11.0 + t * 1.7 + across * 3.0);
                fixed4 c = i.color;
                c.rgb = c.rgb * (0.85 + 0.6 * pulse);
                c.a = saturate(c.a * core * (0.7 + 0.5 * pulse + 0.1 * turb));
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
