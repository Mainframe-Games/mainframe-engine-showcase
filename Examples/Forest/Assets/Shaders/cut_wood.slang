import mainframe.spatial;
// Fresh wood where an axe went through a trunk (Src/Woodcutting/WoodMesher.cs). custom0 is the place in the trunk: xz from its middle, 1 at the bark; y the height in metres; w the
// trunk's radius in metres. The rings, the sapwood, the bark's edge and the fibres are all found from it, so a chip has the pattern of the hole that it came from.

struct Material
{
    [color] float3 sapwood = float3(0.76, 0.59, 0.39);
    [color] float3 heartwood = float3(0.58, 0.37, 0.21);
    [color] float3 bark = float3(0.33, 0.22, 0.15);
    float bark_thickness = 0.015;
    float ring_width = 0.0075;
};

struct Varyings
{
    float3 place;
    float radius;
    float3 normal;
};

float hash3(float3 p)
{
    p = frac(p * 0.3183099 + float3(0.1, 0.2, 0.3));
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float noise3(float3 p)
{
    float3 i = floor(p);
    float3 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), f.z),
        lerp(lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.z), f.y);
}

void vertex(inout SurfaceVertex v, Material m, out Varyings o)
{
    o.place = v.custom0.xyz;
    o.radius = v.custom0.w;
    o.normal = v.normal;
}

void fragment(inout SurfaceFragment s, Material m, Varyings i)
{
    float3 p = float3(i.place.x * i.radius, i.place.y, i.place.z * i.radius);
    float away = length(i.place.xz);
    float depth = (1.0 - away) * i.radius;
    float endGrain = smoothstep(0.35, 0.9, abs(normalize(i.normal).y));

    // Rings, a little uneven: pale early wood that darkens to a thin late line. They fade into their mean where a pixel holds more than one.
    float wobble = noise3(p * float3(9.0, 1.2, 9.0)) * 0.012 + noise3(p * float3(40.0, 3.0, 40.0)) * 0.003;
    float ring = (away * i.radius + wobble) / m.ring_width;
    float late = frac(ring);
    late = smoothstep(0.35, 0.95, late) * (1.0 - smoothstep(0.95, 1.0, late));
    float sharp = saturate(1.6 - fwidth(ring) * 2.2);
    late = lerp(0.3, late, sharp);
    // Good years and bad ones: bands of rings that still show from farther away.
    float years = noise3(float3(away * i.radius * 55.0 + wobble * 40.0, 0.5, 0.5));

    // Fibres run along the trunk.
    float width = length(fwidth(p));
    float fine = saturate(1.5 - width * 420.0);
    float fibre = noise3(p * float3(420.0, 9.0, 420.0));
    float coarse = noise3(p * float3(110.0, 5.0, 110.0));
    float grain = lerp(0.5, fibre, fine) * 0.55 + coarse * 0.45;

    float heart = smoothstep(0.62, 0.5, away + (noise3(p * 14.0) - 0.5) * 0.06);
    float3 colour = lerp(m.sapwood, m.heartwood, heart * 0.75);
    colour *= 1.0 - late * lerp(0.2, 0.42, endGrain);
    colour *= 0.8 + 0.34 * years;
    colour *= lerp(0.8 + 0.36 * grain, 0.92 + 0.14 * grain, endGrain);

    // Bark and the pale living layer under it.
    float rough = (noise3(p * float3(60.0, 14.0, 60.0)) - 0.5) * 0.008;
    float thickness = min(m.bark_thickness, i.radius * 0.12);
    float inBark = smoothstep(thickness + 0.0015, thickness - 0.0015, depth + rough);
    float bast = smoothstep(thickness + 0.007, thickness + 0.002, depth + rough) * (1.0 - inBark);
    colour = lerp(colour, m.sapwood * float3(1.05, 0.98, 0.8), bast * 0.6);
    colour = lerp(colour, m.bark * (0.45 + 1.1 * coarse), inBark);

    // The torn fibres catch the light: a height that only bends the normal.
    float height = (grain * lerp(1.0, 0.35, endGrain) + late * 0.25 * endGrain) * 0.0045 * (0.35 + 0.65 * fine);
    float3 dx = ddx(s.vertex);
    float3 dy = ddy(s.vertex);
    float3 r1 = cross(dy, s.normal);
    float3 r2 = cross(s.normal, dx);
    float det = dot(dx, r1);
    float3 slope = sign(det) * (ddx(height) * r1 + ddy(height) * r2);
    s.normal = normalize(max(abs(det), 1e-12) * s.normal - slope * 0.8);

    s.albedo = colour;
    s.roughness = lerp(0.72, 0.95, inBark);
    s.ao = lerp(1.0, 0.75 + 0.25 * grain, fine);
}
