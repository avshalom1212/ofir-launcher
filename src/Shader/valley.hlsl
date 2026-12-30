// A small blocky winter valley, lit as flatly as a default game, to preview the realism pass on.
cbuffer View : register(b0) { float2 Size; float Time; float Lean; };
struct Pixel { float4 pos : SV_Position; float2 uv : TEXCOORD0; };

static const float3 Sun = normalize(float3(-0.62, 0.40, 0.36));

float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float Box(float3 p, float3 b) { float3 q = abs(p) - b; return length(max(q, 0)) + min(max(q.x, max(q.y, q.z)), 0); }
float2 Closer(float2 a, float2 b) { return a.x < b.x ? a : b; }

float2 Pine(float3 p, float size)
{
    p /= size;
    float2 d = float2(Box(p - float3(0, 0.35, 0), float3(0.13, 0.4, 0.13)), 2);
    d = Closer(d, float2(Box(p - float3(0, 1.0, 0), float3(0.85, 0.26, 0.85)), 3));
    d = Closer(d, float2(Box(p - float3(0, 1.32, 0), float3(0.80, 0.06, 0.80)), 1));
    d = Closer(d, float2(Box(p - float3(0, 1.62, 0), float3(0.60, 0.25, 0.60)), 3));
    d = Closer(d, float2(Box(p - float3(0, 1.93, 0), float3(0.55, 0.06, 0.55)), 1));
    d = Closer(d, float2(Box(p - float3(0, 2.22, 0), float3(0.34, 0.24, 0.34)), 3));
    d = Closer(d, float2(Box(p - float3(0, 2.52, 0), float3(0.29, 0.07, 0.29)), 1));
    d.x *= size;
    return d;
}

float2 Cabin(float3 p)
{
    float2 d = float2(Box(p - float3(0, 0.9, 0), float3(1.5, 0.9, 1.15)), 4);
    [unroll] for (int i = 0; i < 4; i++)
    {
        d = Closer(d, float2(Box(p - float3(0, 1.93 + i * 0.26, 0), float3(1.72, 0.13, 1.36 - i * 0.34)), 5));
        d = Closer(d, float2(Box(p - float3(0, 2.09 + i * 0.26, 0), float3(1.76, 0.05, 1.40 - i * 0.34)), 1));
    }
    d = Closer(d, float2(Box(p - float3(0.9, 2.75, 0.3), float3(0.2, 0.55, 0.2)), 6));
    d = Closer(d, float2(Box(p - float3(-0.55, 1.0, -1.16), float3(0.34, 0.32, 0.03)), 7));
    d = Closer(d, float2(Box(p - float3(0.65, 0.62, -1.16), float3(0.32, 0.62, 0.03)), 2));
    d = Closer(d, float2(Box(p - float3(-1.51, 1.0, 0), float3(0.03, 0.32, 0.4)), 7));
    return d;
}

float2 Figure(float3 p)
{
    float2 d = float2(Box(p - float3(0, 0.85, 0), float3(0.22, 0.24, 0.12)), 8);
    d = Closer(d, float2(Box(p - float3(0, 1.25, 0), float3(0.14, 0.14, 0.14)), 9));
    d = Closer(d, float2(Box(p - float3(0.33, 0.85, 0), float3(0.10, 0.24, 0.12)), 9));
    d = Closer(d, float2(Box(p - float3(-0.33, 0.85, 0), float3(0.10, 0.24, 0.12)), 9));
    d = Closer(d, float2(Box(p - float3(0, 0.36, 0), float3(0.22, 0.25, 0.12)), 10));
    return d;
}

float Ground(float2 p)
{
    float h = sin(p.x * 0.23 + 1.2) * 0.5 + cos(p.y * 0.19) * 0.45;
    float hills = smoothstep(8, 32, p.y) * (4.2 + 2.6 * sin(p.x * 0.15 + 2)) + smoothstep(9, 24, abs(p.x)) * 2.4;
    float lake = smoothstep(4.6, 2.6, length((p - float2(-3.4, 3.2)) * float2(0.62, 1)));
    return h * smoothstep(5, 14, length(p)) + hills - lake * 0.42;
}

float2 World(float3 p)
{
    float ground = p.y - Ground(p.xz);
    float2 d = float2(ground * 0.7, 1);
    d = Closer(d, float2(Box(p - float3(-3.4, -0.62, 3.2), float3(6, 0.4, 3.6)), 11));
    d = Closer(d, Cabin(p - float3(3.6, 0, 4.4)));
    d = Closer(d, Figure(p - float3(0.75, 0, -0.95)));
    float2 cell = floor(p.xz / 4.2);
    float2 centre = (cell + 0.5) * 4.2 + (float2(Hash(cell), Hash(cell + 7.7)) - 0.5);
    float clear = min(length(centre - float2(3.6, 5.4)) - 4.4, length((centre - float2(-3.4, 3.2)) * float2(0.7, 1)) - 4.4);
    clear = min(clear, centre.y - 1.5);
    float2 behind = centre - float2(-0.6, -6.4);   // nothing may seem to grow out of the cabin's roof
    clear = min(clear, abs(behind.x * 0.932 - behind.y * 0.3625) - 0.2 * length(behind));
    if (Hash(cell + 3.1) > 0.36 && clear > 0)
        d = Closer(d, Pine(p - float3(centre.x, Ground(centre), centre.y), 0.95 + Hash(cell + 1.3) * 0.75));
    // Never step far past the edge of a cell, or the ray would land inside the next cell's tree.
    float2 edge = 2.1 - abs(p.xz - (cell + 0.5) * 4.2);
    d.x = min(d.x, min(edge.x, edge.y) + 0.08);
    return d;
}

float3 Paint(float id, float3 p, float3 n)
{
    if (id < 1.5) return float3(0.91, 0.94, 0.97);
    if (id < 2.5) return float3(0.33, 0.21, 0.15);
    if (id < 3.5) return float3(0.10, 0.36, 0.24);
    if (id < 4.5) return float3(0.70, 0.20, 0.14) * (frac(p.y * 3.4) < 0.12 && abs(n.y) < 0.5 ? 0.72 : 1);
    if (id < 5.5) return float3(0.30, 0.20, 0.18);
    if (id < 6.5) return float3(0.42, 0.40, 0.42);
    if (id < 7.5) return float3(1.0, 0.80, 0.36);
    if (id < 8.5) return float3(0.10, 0.42, 0.78);
    if (id < 9.5) return float3(0.96, 0.79, 0.28);
    if (id < 10.5) return float3(0.28, 0.50, 0.20);
    return float3(0.44, 0.66, 0.80);
}

float3 Sky(float3 ray)
{
    float up = saturate(ray.y * 1.9 + 0.12);
    float3 c = lerp(float3(0.95, 0.78, 0.63), float3(0.35, 0.57, 0.78), pow(up, 0.6));
    return c + float3(1, 0.82, 0.55) * pow(saturate(dot(ray, Sun)), 90) * 0.7;
}

float2 March(float3 from, float3 ray, int steps, float far)
{
    float t = 0.05; float id = 0;
    [loop] for (int i = 0; i < steps; i++)
    {
        float2 d = World(from + ray * t);
        if (d.x < 0.0012 * t + 0.0006) { id = d.y; break; }
        t += d.x * 0.92;
        if (t > far) break;
    }
    return float2(t, id);
}

float3 Shade(float3 from, float3 ray, bool mirror, out float far)
{
    float2 hit = March(from, ray, mirror ? 80 : 160, 60);
    far = hit.x;
    if (hit.y < 0.5) { far = 60; return Sky(ray); }
    float3 p = from + ray * hit.x;
    float2 e = float2(0.004, 0);
    float3 n = normalize(float3(World(p + e.xyy).x - World(p - e.xyy).x, World(p + e.yxy).x - World(p - e.yxy).x, World(p + e.yyx).x - World(p - e.yyx).x));
    float3 c = Paint(hit.y, p, n);
    if (hit.y < 7.5 && hit.y > 6.5) return c;
    float shadow = 1;
    if (!mirror) shadow = March(p + n * 0.07, Sun, 60, 14).y > 0.5 ? 0 : 1;
    float light = 0.52 + 0.12 * n.y + 0.50 * saturate(dot(n, Sun)) * shadow;
    c = c * light * lerp(float3(0.92, 0.97, 1.06), float3(1.05, 1.0, 0.94), shadow);
    c += float3(1.0, 0.62, 0.22) * 0.35 / (1 + 2.2 * dot(p - float3(2.9, 0.9, 2.9), p - float3(2.9, 0.9, 2.9)));
    return lerp(c, float3(0.78, 0.77, 0.78), 1 - exp(-pow(max(0, hit.x * 0.026), 1.7)));
}

float4 Valley(Pixel p) : SV_Target
{
    float2 screen = (p.uv - 0.5) * float2(Size.x / Size.y, -1);
    screen.x -= 0.20;   // the panel covers the left side, so the view sits to the right
    float swing = Lean * 0.16 + sin(Time * 0.13) * 0.05;
    float3 eye = float3(-0.6 + swing * 9, 2.05 + sin(Time * 0.21) * 0.06, -6.4);
    float3 ahead = normalize(float3(1.1, 1.15, 4) - eye), side = normalize(cross(float3(0, 1, 0), ahead)), up = cross(ahead, side);
    float3 ray = normalize(ahead * 1.25 + side * screen.x + up * screen.y);

    float far;
    float3 c = Shade(eye, ray, false, far);
    float3 spot = eye + ray * far;
    if (far < 59 && spot.y < -0.19 && spot.y > -0.25 && ray.y < 0)
    {
        float unused;
        c = lerp(c, Shade(spot + float3(0, 0.03, 0), reflect(ray, float3(0, 1, 0)), true, unused), 0.45);
    }

    [unroll] for (int layer = 0; layer < 4; layer++)
    {
        float scale = 7 + layer * 7;
        float2 g = float2(p.uv.x * Size.x / Size.y, p.uv.y) * scale;
        g += float2(Time * 0.22 + Lean * (4 - layer) * 0.35, -Time * (1.15 - layer * 0.12));
        float2 cell = floor(g);
        float2 at = float2(Hash(cell + layer * 19.1), Hash(cell + layer * 7.3 + 4)) * 0.7 + 0.15;
        at.x += sin(Time * 0.8 + Hash(cell) * 6.3) * 0.12;
        float size = 0.05 + 0.05 * Hash(cell + 2.2);
        float flake = smoothstep(size, size * 0.45, length(frac(g) - at));
        c = lerp(c, 1, flake * (0.85 - layer * 0.15) * step(0.35, Hash(cell + 9.4)));
    }
    return float4(saturate(c), 1);
}
