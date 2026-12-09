// Screen post-processing for the station camera: bright-pass and blur for bloom, then one composite pass with
// bloom, colour grading (contrast, saturation, cool shadows / warm highlights), chromatic fringe at the edges,
// vignette and fine animated grain. Pixel art stays crisp: the scene itself is sampled point-filtered.
Shader "Starforge/PostFX"
{
    Properties
    {
        _MainTex ("Screen", 2D) = "white" {}
        _BloomTex ("Bloom", 2D) = "black" {}
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _BloomTex;
    float4 _MainTex_TexelSize;
    float _Threshold, _BloomAmount, _Contrast, _Saturation, _Vignette, _Fringe, _Grain, _Time2, _Relief, _Cavity, _Step;
    float4 _Shadows, _Highlights, _NightTint, _NightLift, _VigColor;
    float _Exposure, _NightAmount;
    float2 _BlurDir;

    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    v2f vert (appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }

    float3 BloomSample(float2 uv)
    {
        float3 c = tex2D(_MainTex, uv).rgb;
        float peak = max(c.r, max(c.g, c.b));
        const float knee = 0.18;
        float soft = clamp(peak - _Threshold + knee, 0.0, 2.0 * knee);
        float excess = max(peak - _Threshold, soft * soft / (4.0 * knee));
        return c * (excess / max(peak, 0.0001));
    }

    // 0: bright pass (soft knee)
    fixed4 fragBright (v2f i) : SV_Target
    {
        // Cover the four quadrants of each quarter-resolution bloom texel so one-pixel LEDs
        // still contribute as the camera moves across the art grid.
        float2 d = _MainTex_TexelSize.xy;
        float3 sum = BloomSample(i.uv + d * float2(-1, -1)) + BloomSample(i.uv + d * float2(1, -1))
                   + BloomSample(i.uv + d * float2(-1, 1)) + BloomSample(i.uv + d * float2(1, 1));
        return fixed4(sum * 0.25, 1);
    }

    // 1: 9-tap gaussian along _BlurDir
    fixed4 fragBlur (v2f i) : SV_Target
    {
        float2 d = _BlurDir * _MainTex_TexelSize.xy;
        float3 s = tex2D(_MainTex, i.uv).rgb * 0.227;
        s += (tex2D(_MainTex, i.uv + d * 1.385).rgb + tex2D(_MainTex, i.uv - d * 1.385).rgb) * 0.316;
        s += (tex2D(_MainTex, i.uv + d * 3.231).rgb + tex2D(_MainTex, i.uv - d * 3.231).rgb) * 0.070;
        return fixed4(s, 1);
    }

    float hash (float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

    // 2: composite
    fixed4 fragComposite (v2f i) : SV_Target
    {
        float2 uv = i.uv;
        float2 cen = uv - 0.5;
        float edge = dot(cen, cen);
        float2 f = cen * edge * _Fringe;
        float3 c = tex2D(_MainTex, uv).rgb;
        if (_Fringe > 0.0)
        {
            c.r = tex2D(_MainTex, uv - f).r;
            c.b = tex2D(_MainTex, uv + f).b;
        }
        // depth: a bevel on the pixel art from the luminance slope, lit from the top left, and the seams and crevices
        // (darker than their surroundings) shaded a little deeper
        float2 px = _MainTex_TexelSize.xy * _Step;
        float3 W3 = float3(0.299, 0.587, 0.114);
        float lL = dot(tex2D(_MainTex, uv - float2(px.x, 0)).rgb, W3), lR = dot(tex2D(_MainTex, uv + float2(px.x, 0)).rgb, W3);
        float lD = dot(tex2D(_MainTex, uv - float2(0, px.y)).rgb, W3), lU = dot(tex2D(_MainTex, uv + float2(0, px.y)).rgb, W3);
        float l0 = dot(c, W3);
        float2 slope = float2(lR - lL, lU - lD);
        float bevel = clamp(dot(slope, float2(-0.7071, 0.7071)) * _Relief, -0.18, 0.18);
        float around = (lL + lR + lD + lU) * 0.25;
        float cavity = saturate((around - l0) * _Cavity);
        c *= (1.0 + bevel) * (1.0 - cavity * 0.5);
        c *= _Exposure;
        float3 bloom = tex2D(_BloomTex, uv).rgb;
        c += bloom * _BloomAmount;
        // filmic shoulder: highlights roll off softly instead of clipping to white (lit white tables, glass, chrome)
        float peak = max(c.r, max(c.g, c.b));
        float over = max(peak - 0.68, 0.0);
        float rolled = min(peak, 0.68) + 0.35 * (1.0 - exp(-over / 0.35));
        c *= rolled / max(peak, 0.0001);

        float lum = dot(c, float3(0.2126, 0.7152, 0.0722));
        c = lerp(lum.xxx, c, _Saturation);
        c = (c - 0.5) * _Contrast + 0.5;
        // the dark of space: shadows sink into a deep blue night, lit places keep their warm lamps
        float t = saturate(lum);
        float shadowW = (1.0 - t) * (1.0 - t);
        c = lerp(c, c * _NightTint.rgb + _NightLift.rgb, saturate(shadowW * _NightAmount));
        c += _Shadows.rgb * (1.0 - t) * (1.0 - t) + _Highlights.rgb * t * t;
        // a little haze around the lamps
        c += bloom * bloom * 0.18 * _BloomAmount * float3(1.0, 0.82, 0.6);

        float vig = _Vignette * smoothstep(0.12, 0.8, edge * 1.6);
        c *= lerp(float3(1, 1, 1), _VigColor.rgb, vig);
        float grain = hash(floor(uv * _MainTex_TexelSize.zw) + _Time2) - 0.5;
        c += grain * _Grain * smoothstep(0.015, 0.22, lum);
        return fixed4(saturate(c), 1);
    }
    ENDCG

    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBright
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBlur
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragComposite
            ENDCG }
    }
    Fallback Off
}
