import mainframe.spatial;
// The axe in the player's hands (Src/Woodcutting/AxeModel.cs). custom0.xyz is the place in the axe in metres (haft along y, edge towards −z), w is 0 for the haft and 1 for the head.
// The arms (Arms.cs) share it: w from 2 to 2.9 is a leather glove, its fraction how open the place is to the light; 3 is a sleeve, with x round the arm and y along it.

struct Material
{
    [color] float3 ash = float3(0.66, 0.46, 0.27);
    [color] float3 grime = float3(0.20, 0.12, 0.07);
    [color] float3 steel = float3(0.62, 0.62, 0.63);
    [color] float3 scale_colour = float3(0.10, 0.10, 0.11);
    [color] float3 rust = float3(0.32, 0.15, 0.07);
    [color] float3 leather = float3(0.74, 0.55, 0.33);
    [color] float3 flannel = float3(0.42, 0.055, 0.045);
    [color] float3 check = float3(0.035, 0.032, 0.035);
};

struct Varyings
{
    float3 place;
    float kind;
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
    o.kind = v.custom0.w;
}

void fragment(inout SurfaceFragment s, Material m, Varyings i)
{
    float3 p = i.place;
    if (i.kind < 0.5)
    {
        float2 wander = float2(noise3(p * float3(20.0, 5.0, 20.0)), noise3(p * float3(20.0, 5.0, 20.0) + 7.0)) * 0.01;
        float grain = noise3(float3((p.x + wander.x) * 520.0, p.y * 9.0, (p.z + wander.y) * 260.0));
        float bands = 0.5 + 0.5 * sin((p.z + wander.x * 1.6 + p.x * 0.4) * 900.0);
        float3 wood = m.ash * (0.72 + 0.34 * grain) * lerp(0.86, 1.05, bands);
        // Darker where hands have held it for years, and under the head.
        float held = smoothstep(0.16, -0.02, p.y) + 0.8 * smoothstep(0.11, 0.0, abs(p.y - 0.36)) * noise3(p * 30.0);
        held = saturate(held * (0.45 + 0.6 * noise3(p * float3(60.0, 22.0, 60.0))) + smoothstep(0.55, 0.59, p.y) * 0.5);
        s.albedo = lerp(wood, wood * m.grime * 3.0, held * 0.62);
        s.roughness = lerp(0.62, 0.42, held) + 0.1 * (grain - 0.5);
        return;
    }

    if (i.kind > 2.95)
    {
        // Flannel: a buffalo check with half-tone crossings, and a nap that catches the light.
        float across = step(0.5, frac(p.x / 0.0785));
        float along = step(0.5, frac(p.y / 0.072));
        float twill = 0.5 + 0.5 * sin((p.x + p.y) * 2600.0);
        float nap = noise3(float3(p.xy * 900.0, 0.0)) * 0.6 + noise3(float3(p.xy * 160.0, 4.0)) * 0.4;
        float dark = (across + along) * 0.5;
        s.albedo = lerp(m.flannel, m.check, dark * (0.86 + 0.14 * twill)) * (0.72 + 0.5 * nap);
        s.roughness = 0.95;
        return;
    }

    if (i.kind > 1.5)
    {
        // Work gloves: pale buckskin, creased, dark where it has rubbed on hafts.
        float open = saturate((i.kind - 2.0) / 0.9);
        float grain = noise3(p * 900.0) * 0.5 + noise3(p * 380.0) * 0.5;
        float crease = abs(noise3(p * float3(150.0, 260.0, 150.0)) - 0.5) * 2.0;
        float dirt = smoothstep(0.45, 0.85, noise3(p * 55.0) * 0.6 + noise3(p * 140.0) * 0.4 + smoothstep(0.012, -0.02, p.z) * 0.12);
        float3 hide = m.leather * (0.78 + 0.32 * grain) * lerp(0.72, 1.0, smoothstep(0.02, 0.16, crease));
        s.albedo = lerp(hide, hide * m.grime * 3.6, dirt * 0.6) * lerp(0.22, 1.0, smoothstep(0.15, 0.95, open));
        s.roughness = lerp(0.82, 0.6, dirt) + 0.1 * (grain - 0.5);
        return;
    }

    float up = p.y - 0.62;
    float arc = p.z - 0.017 * (up * up) / (0.06 * 0.06); // follows the edge's curve
    float brushed = noise3(float3(p.x * 30.0, p.y * 900.0, p.z * 14.0));
    float blotch = noise3(p * 45.0) * 0.6 + noise3(p * 130.0) * 0.4;
    float ground = smoothstep(-0.088, -0.094, arc + (noise3(p * float3(1.0, 60.0, 1.0)) - 0.5) * 0.004); // the bevel that a stone has polished
    float worn = saturate(smoothstep(0.48, 0.8, blotch + smoothstep(0.0, -0.09, arc) * 0.25));
    float rusty = smoothstep(0.62, 0.8, noise3(p * 70.0 + 3.0)) * (1.0 - ground) * smoothstep(-0.08, 0.02, arc);
    float metal = max(ground, worn * 0.55);
    float3 colour = lerp(m.scale_colour * (0.7 + 0.6 * blotch), m.steel * (0.86 + 0.2 * brushed), metal);
    s.albedo = lerp(colour, m.rust * (0.6 + 0.8 * blotch), rusty * 0.6);
    s.metallic = lerp(0.55, 1.0, metal) * (1.0 - rusty * 0.7);
    s.roughness = lerp(lerp(0.62, 0.42, worn), 0.24 + 0.14 * brushed, ground) + rusty * 0.25;
}
