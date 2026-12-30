// Realism pass. It only sees the finished picture, so lighting depth is estimated from brightness.
cbuffer Settings : register(b0)
{
    float2 Texel; float Strength; float Bloom;
    float Depth; float Warmth; float Sharpness; float Colour;
    float Split; float Time; float2 Unused;
};
Texture2D Picture : register(t0);
Texture2D Near : register(t1);   // rgb: highlights, a: local brightness
Texture2D Wide : register(t2);   // rgb: spread highlights, a: surrounding brightness
SamplerState Smooth : register(s0);

struct Pixel { float4 pos : SV_Position; float2 uv : TEXCOORD0; };

Pixel Fill(uint id : SV_VertexID)
{
    Pixel p;
    p.uv = float2((id << 1) & 2, id & 2);
    p.pos = float4(p.uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return p;
}

float3 ToLight(float3 c) { return c <= 0.04045 ? c / 12.92 : pow((max(c, 0) + 0.055) / 1.055, 2.4); }
float3 ToScreen(float3 c) { return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 0), 1 / 2.4) - 0.055; }
float Bright(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

float4 First(Pixel p) : SV_Target
{
    float4 sum = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 corner = float2(i & 1 ? 1 : -1, i & 2 ? 1 : -1);
        float3 c = ToLight(Picture.Sample(Smooth, p.uv + corner * Texel).rgb);
        float light = Bright(c);
        sum += float4(c * smoothstep(0.55, 1.0, light), light);
    }
    return sum / 4;
}

float4 Shrink(Pixel p) : SV_Target
{
    float4 c = Picture.Sample(Smooth, p.uv) * 4;
    c += Picture.Sample(Smooth, p.uv + Texel * float2(-1, -1));
    c += Picture.Sample(Smooth, p.uv + Texel * float2(1, -1));
    c += Picture.Sample(Smooth, p.uv + Texel * float2(-1, 1));
    c += Picture.Sample(Smooth, p.uv + Texel * float2(1, 1));
    return c / 8;
}

float4 Grow(Pixel p) : SV_Target   // Picture: coarser level, Near: this level
{
    float4 c = Picture.Sample(Smooth, p.uv) * 4;
    c += 2 * (Picture.Sample(Smooth, p.uv + Texel * float2(-1, 0)) + Picture.Sample(Smooth, p.uv + Texel * float2(1, 0))
            + Picture.Sample(Smooth, p.uv + Texel * float2(0, -1)) + Picture.Sample(Smooth, p.uv + Texel * float2(0, 1)));
    c += Picture.Sample(Smooth, p.uv + Texel * float2(-1, -1)) + Picture.Sample(Smooth, p.uv + Texel * float2(1, -1))
       + Picture.Sample(Smooth, p.uv + Texel * float2(-1, 1)) + Picture.Sample(Smooth, p.uv + Texel * float2(1, 1));
    c /= 16;
    float4 fine = Near.Sample(Smooth, p.uv);
    return float4(lerp(fine.rgb, c.rgb, 0.62), lerp(fine.a, c.a, 0.8));
}

// Smooths jagged edges by blending along them (a compact FXAA).
float3 SmoothEdges(float2 uv, float3 plain)
{
    float a = Bright(Picture.Sample(Smooth, uv + Texel * float2(-1, -1)).rgb), b = Bright(Picture.Sample(Smooth, uv + Texel * float2(1, -1)).rgb);
    float c = Bright(Picture.Sample(Smooth, uv + Texel * float2(-1, 1)).rgb), d = Bright(Picture.Sample(Smooth, uv + Texel * float2(1, 1)).rgb);
    float m = Bright(plain), low = min(m, min(min(a, b), min(c, d))), high = max(m, max(max(a, b), max(c, d)));
    if (high - low < max(0.05, high * 0.12)) return plain;
    if (m >= high || m <= low) return plain;   // a lone dot or thin line, not a jagged edge
    float2 along = float2(-((a + b) - (c + d)), (a + c) - (b + d));
    float least = 1 / (min(abs(along.x), abs(along.y)) + max((a + b + c + d) * 0.03, 0.008));
    along = clamp(along * least, -6, 6) * Texel;
    float3 near = 0.5 * (Picture.Sample(Smooth, uv - along / 6).rgb + Picture.Sample(Smooth, uv + along / 6).rgb);
    float3 far = near * 0.5 + 0.25 * (Picture.Sample(Smooth, uv - along * 0.5).rgb + Picture.Sample(Smooth, uv + along * 0.5).rgb);
    float light = Bright(far);
    return light < low || light > high ? near : far;
}

float3 RollOff(float3 c) { return min(c, 0.6) + 0.4 * (1 - exp(-max(c - 0.6, 0) / 0.4)); }

float3 Realism(float2 uv, float3 plain)
{
    plain = SmoothEdges(uv, plain);
    // Sharpen less where contrast is already high, so text and edges don't ring.
    float3 n = Picture.Sample(Smooth, uv + Texel * float2(0, -1)).rgb, s = Picture.Sample(Smooth, uv + Texel * float2(0, 1)).rgb;
    float3 e = Picture.Sample(Smooth, uv + Texel * float2(1, 0)).rgb, w = Picture.Sample(Smooth, uv + Texel * float2(-1, 0)).rgb;
    float3 low = min(plain, min(min(n, s), min(e, w))), high = max(plain, max(max(n, s), max(e, w)));
    float3 room = sqrt(saturate(min(low, 1 - high) / max(high, 0.001)));
    float3 weight = -room * lerp(0, 0.2, Sharpness);
    float3 c = saturate((plain + (n + s + e + w) * weight) / (1 + 4 * weight));

    c = ToLight(c);
    float light = Bright(c);
    float4 near = Near.Sample(Smooth, uv), wide = Wide.Sample(Smooth, uv);

    // Shape: lift what stands out from its surroundings and darken the creases beside bright surfaces.
    float shape = clamp(pow(max(0, (light + 0.04) / (wide.a + 0.04)), 0.6 * Depth), 0.55, 1.4);
    float crease = saturate((near.a - light) / (near.a + 0.05));
    c *= shape * (1 - 0.6 * Depth * crease);

    // Light spilling from bright surfaces.
    c += (near.rgb * 0.3 + wide.rgb * 1.1) * Bloom * 0.85 * float3(1.05, 1, 0.92);

    // Plastic-bright colours are the least realistic, so they calm down first.
    float top = max(c.r, max(c.g, c.b)), bottom = min(c.r, min(c.g, c.b));
    float vivid = (top - bottom) / max(top, 0.0001);
    float amount = lerp(0.62, 1.34, Colour) * (1 - 0.2 * vivid * vivid);
    c = max(lerp(Bright(c).xxx, c, amount), 0);

    // Cool shadows, sunlit highlights.
    float sun = smoothstep(0.02, 0.6, Bright(c));
    float3 tint = lerp(float3(0.80, 0.97, 1.20), float3(1.12, 1.02, 0.86), sun);
    c *= lerp(1, tint, Warmth * 0.9);

    // Film-like contrast around mid grey, then a soft roll-off instead of clipped whites.
    c = 0.18 * pow(max(0, c * 1.12 / 0.18), 1.26);
    // Rolling off only by the brightest channel keeps the hue, so an amber lamp doesn't turn lemon.
    float peak = max(max(c.r, max(c.g, c.b)), 0.0001);
    float3 kept = c * RollOff(peak.xxx) / peak;
    c = lerp(RollOff(c), kept, 0.6);

    float2 away = uv - 0.5;
    c *= 1 - 0.34 * dot(away, away);
    c = ToScreen(saturate(c));
    float grain = frac(sin(dot(uv / Texel + frac(Time) * 61.7, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
    return saturate(c + grain * 0.014);
}

float4 Finish(Pixel p) : SV_Target
{
    float3 plain = Picture.Sample(Smooth, p.uv).rgb;
    if (p.uv.x < Split || Strength <= 0) return float4(plain, 1);
    return float4(lerp(plain, Realism(p.uv, plain), Strength), 1);
}
