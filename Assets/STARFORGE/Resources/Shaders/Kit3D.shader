// STARFORGE: a machine's 3D kit (View/Kits3D.cs), painted with its own BM sprite along SS13's oblique view and lit by
// the kit's normals: a key light from the upper left, a little sky from above, gloss on metal and glass, glowing screens.
Shader "Starforge/Kit3D"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Rect ("Sprite rect in the atlas", Vector) = (0, 0, 1, 1)
        _Body ("Body colour", Color) = (0.5, 0.5, 0.5, 1)
        _Mix ("Model materials over the sprite", Range(0, 1)) = 0.6
        _ClipX ("Clip to the frame (doors)", Float) = 0
        _ClipTop ("Top of the doorway", Float) = 10
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite On
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Rect;
            fixed4 _Body;
            float _Mix, _ClipX, _ClipTop;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float slot : TEXCOORD2; float phase : TEXCOORD3; float lx : TEXCOORD4; float ly : TEXCOORD5; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.n = v.normal;
                o.slot = v.uv2.x;
                o.lx = v.vertex.x;
                o.ly = v.vertex.y;
                float3 origin = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                o.phase = frac(sin(dot(origin.xy, float2(12.9898, 78.233))) * 43758.5453);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                // a door: leaves sliding past the frame go into the wall, they are not drawn over it
                if (_ClipX > 0.5 && (i.lx < 0.004 || i.lx > 0.996 || i.ly > _ClipTop)) discard;
                float2 uv = i.uv;
                float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                // nearest texel of the sprite (pixel art)
                fixed4 t = tex2D(_MainTex, _Rect.xy + saturate(uv) * _Rect.zw);
                float useTex = inside * step(0.4, t.a);
                // only the machine's own silhouette: where its sprite has no pixel the model is not drawn (no colour blobs)
                if (useTex < 0.5) discard;
                fixed3 spr = lerp(_Body.rgb * 0.85, t.rgb, useTex);
                float s = i.slot;
                // the kit's own surfaces in the machine's colours: body, darker trim, near-black, steel, tinted glass
                fixed3 body = _Body.rgb;
                fixed3 mat = body;
                mat = lerp(mat, body * 0.62, step(0.5, s) * step(s, 1.5));
                mat = lerp(mat, fixed3(0.1, 0.11, 0.13), step(1.5, s) * step(s, 2.5));
                mat = lerp(mat, lerp(fixed3(0.72, 0.75, 0.8), body, 0.25), step(2.5, s) * step(s, 3.5));
                mat = lerp(mat, lerp(fixed3(0.35, 0.6, 0.75), spr, 0.6), step(3.5, s) * step(s, 4.5));
                float mixAmt = _Mix * (1.0 - step(4.5, s));          // screens and lamps always show the sprite
                fixed3 alb = lerp(spr, mat, mixAmt);
                float3 n = normalize(i.n);
                float3 L = normalize(float3(-0.45, -0.55, 0.75));
                float3 V = normalize(float3(0.0, -0.55, 0.83));
                float dif = saturate(dot(n, L));
                float sky = saturate(n.z);
                float rim = pow(1.0 - saturate(dot(n, V)), 3.0) * 0.12;
                float light = 0.48 + 0.66 * dif + 0.1 * sky;
                // doors are faces in a wall: even light, no lit cap on top that would stand out from the wall line
                light = lerp(light, 0.92 + 0.12 * saturate(-n.y), _ClipX);
                float glass = step(3.5, s) * step(s, 4.5);
                float metal = step(2.5, s) * step(s, 3.5);
                float glow = step(4.5, s);
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(n, H)), lerp(18.0, 48.0, glass)) * (0.06 + 0.3 * metal + 0.55 * glass) * (1.0 - 0.7 * _ClipX);
                fixed3 col = alb * light + spec + rim * alb * (1.0 - _ClipX);
                // screens flicker a little and show a rolling scanline; lamps and buttons blink, each machine in its own beat
                float screen = step(4.5, s) * step(s, 5.5);
                float lamp = step(5.5, s);
                float scan = 0.9 + 0.1 * sin(uv.y * 90.0 - _Time.y * 5.0) + 0.12 * smoothstep(0.04, 0.0, abs(frac(uv.y - _Time.y * 0.18 - i.phase) - 0.5));
                float flick = 0.94 + 0.06 * sin(_Time.y * 23.0 + i.phase * 40.0) * sin(_Time.y * 3.1 + i.phase * 9.0);
                float blink = 0.55 + 0.6 * step(0.35, frac(_Time.y * (0.45 + i.phase * 0.6) + i.phase));
                float anim = lerp(1.0, scan * flick, screen) * lerp(1.0, blink, lamp);
                col = lerp(col, (alb * 1.35 + 0.04) * anim, glow);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
