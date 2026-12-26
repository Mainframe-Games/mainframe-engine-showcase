import mainframe.spatial;
// The rock of the caves (Src/World/Land/PlaceModels.cs). custom0.x is how many metres into the hill a place is: the farther in, the less of the sky's light it gets.

[cull(Cull.Disabled)] // where the ground is cut open the rock is seen from its back
struct Material
{
    [color] float3 tint = float3(0.88, 0.88, 0.88);
    [color] Sampler2D albedo_map;
    [defaultTexture(DefaultTexture.Normal)] Sampler2D normal_map;
    float roughness = 0.82;
    float dark_after = 9.0;
    float light_left = 0.06;
};

struct Varyings
{
    float inside;
};

void vertex(inout SurfaceVertex v, Material m, out Varyings o)
{
    o.inside = v.custom0.x;
}

void fragment(inout SurfaceFragment s, Material m, Varyings i)
{
    s.albedo = m.albedo_map.Sample(s.uv).rgb * m.tint;
    s.normalMap = m.normal_map.Sample(s.uv).xyz;
    s.roughness = m.roughness;
    float deep = saturate(i.inside / m.dark_after);
    float light = (1.0 - deep) * (1.0 - deep);
    s.ao = lerp(m.light_left, 1.0, light);
}
