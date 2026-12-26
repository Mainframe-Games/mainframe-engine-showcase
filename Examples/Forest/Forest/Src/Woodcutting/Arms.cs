using System.Numerics;
using MainframeEngine;

namespace Forest;

/// <summary>
/// The two arms that hold the axe: work gloves with their fingers round the haft, and flannel sleeves. Made in code like the <see cref="AxeModel"/>, and drawn with the same shader
/// (<c>custom0.w</c>: 2 to 2.9 is leather, the fraction says how open the place is to the light; 3 is cloth).
/// </summary>
internal static class ArmModel
{
    /// <summary>From the middle of the grip to the wrist, along the hand's +Z.</summary>
    public const float ToWrist = 0.088f;

    public const float Forearm = 0.27f, UpperArm = 0.30f;

    // Finger by finger from the index down: how high on the haft, and how far it sits from it.
    private static readonly (float Y, float Out, float Thick)[] s_fingers = [(0.035f, 0f, 0.0122f), (0.0118f, 0.002f, 0.0128f), (-0.0118f, 0.0015f, 0.0124f), (-0.0345f, -0.002f, 0.0110f)];

    /// <summary>A right or a left glove closed round a haft along +Y; the thumb is on the axe head's side, the wrist towards +Z.</summary>
    public static ArrayMesh Glove(bool left, Material material)
    {
        var side = left ? -1f : 1f;
        return SolidMesher.Build(p => Hand(new Vector3(p.X * side, p.Y, p.Z)), new Vector3(-0.065f, -0.062f, -0.062f), new Vector3(0.065f, 0.068f, 0.142f), 0.0026f, 2f, material);
    }

    /// <summary>A sleeve along +Z from the wrist or the elbow.</summary>
    public static ArrayMesh Sleeve(bool upper, Material material)
    {
        const int around = 28;
        var rows = upper ? 56 : 30;
        // The upper one goes on past the shoulder, out of the view, for there is no body to join it to.
        var (length, from, to) = upper ? (UpperArm + 0.40f, 0.058f, 0.092f) : (Forearm, 0.044f, 0.058f);
        var mesh = new ArrayMesh();
        var (positions, normals, uvs, places, indices) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<Vector4>(), new List<int>());
        for (var row = 0; row <= rows; row++)
            for (var step = 0; step <= around; step++)
            {
                var (at, angle) = (row / (float)rows, step * MathF.Tau / around);
                var p = Cloth(at, angle);
                positions.Add(p);
                var (before, behind) = (MathF.Max(at - 0.004f, 0f), MathF.Min(at + 0.004f, 1f));
                normals.Add(row == 0 || row == rows ? new Vector3(0f, 0f, row == 0 ? -1f : 1f) : Vector3.Normalize(Vector3.Cross(Cloth(at, angle + 0.02f) - Cloth(at, angle - 0.02f), Cloth(behind, angle) - Cloth(before, angle))));
                uvs.Add(new Vector2(step / (float)around, at));
                places.Add(new Vector4(angle * 0.05f, at * length + (upper ? 0.27f : 0f), 0f, 3f));
                if (row == rows || step == around)
                    continue;
                var a = row * (around + 1) + step;
                indices.AddRange([a, a + around + 1, a + 1, a + 1, a + around + 1, a + around + 2]);
            }

        // The faces have to look the way the normals do.
        var middle = rows / 2 * around * 6;
        var face = Vector3.Cross(positions[indices[middle + 1]] - positions[indices[middle]], positions[indices[middle + 2]] - positions[indices[middle]]);
        if (Vector3.Dot(face, normals[indices[middle]]) < 0f)
            for (var i = 0; i < indices.Count; i += 3)
                (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        mesh.AddSurface(new MeshSurface([.. positions], [.. normals], [.. uvs], [.. indices], material) { Custom0 = [.. places] });
        return mesh;

        // Folds run round the arm at a slant, deeper towards the elbow, and the cuff has a hem; both ends close.
        Vector3 Cloth(float at, float angle)
        {
            var z = at * length + (upper ? 0f : -0.014f);
            var fold = MathF.Sin(z * 95f + MathF.Sin(angle + 1f) * 2.1f + (upper ? 2f : 0f)) * MathF.Sin(z * 37f + angle) * (upper ? 0.0045f : float.Lerp(0.0012f, 0.0050f, at));
            var hem = upper ? 0f : 0.004f * MathF.Exp(-MathF.Pow((z - 0.012f) / 0.012f, 4f));
            var radius = float.Lerp(from, to, MathF.Sqrt(Math.Clamp(at, 0f, 1f))) + fold + hem;
            var close = MathF.Sqrt(Math.Clamp(1f - MathF.Pow(Math.Abs(at * 2f - 1f), upper && at > 0.5f ? 7f : 24f), 0f, 1f)); // the shoulder is round
            var (sin, cos) = MathF.SinCos(angle);
            return new Vector3(cos * radius * close, sin * radius * 0.94f * close, z);
        }
    }

    // How far a point is outside a right hand.
    private static float Hand(Vector3 p)
    {
        var palm = float.MaxValue;
        var fingers = float.MaxValue;
        foreach (var (y, away, thick) in s_fingers)
        {
            var knuckle = new Vector3(0.0335f, y, -0.010f);
            var second = new Vector3(0.007f, y * 0.98f, -0.0375f - away);
            var third = new Vector3(-0.0265f, y * 0.96f, -0.0185f - away * 0.5f);
            var tip = new Vector3(-0.0275f, y * 0.94f, 0.006f);
            palm = Join(palm, Limb(p, new Vector3(0.017f, y * 0.62f, 0.074f), knuckle, 0.0165f, thick + 0.002f), 0.012f);
            var finger = Join(Limb(p, knuckle, second, thick + 0.001f, thick), Join(Limb(p, second, third, thick, thick * 0.95f), Limb(p, third, tip, thick * 0.95f, thick * 0.86f), 0.003f), 0.003f);
            fingers = Join(fingers, finger, 0.0018f);
        }

        // The balls of the thumb and of the hand, and the thumb across the first two fingers.
        palm = Join(palm, Limb(p, new Vector3(0.012f, 0.012f, 0.066f), new Vector3(0.004f, 0.036f, 0.038f), 0.0185f, 0.0165f), 0.012f);
        palm = Join(palm, Limb(p, new Vector3(0.012f, -0.014f, 0.066f), new Vector3(0.014f, -0.030f, 0.030f), 0.0175f, 0.0135f), 0.012f);
        var thumb = Join(Limb(p, new Vector3(0.002f, 0.040f, 0.036f), new Vector3(-0.026f, 0.049f, 0.016f), 0.0150f, 0.0128f),
            Limb(p, new Vector3(-0.026f, 0.049f, 0.016f), new Vector3(-0.0385f, 0.037f, -0.012f), 0.0128f, 0.0108f), 0.004f);
        var hand = Join(Join(palm, fingers, 0.004f), thumb, 0.005f);

        // The cuff goes into the sleeve; the strap at the wrist draws it in.
        hand = Join(hand, Limb(p, new Vector3(0.012f, 0f, 0.074f), new Vector3(0.008f, 0f, 0.106f), 0.0270f, 0.0265f), 0.014f);
        return hand + 0.0016f * MathF.Exp(-MathF.Pow((p.Z - 0.087f) / 0.0035f, 2f));
    }

    private static float Limb(Vector3 p, Vector3 a, Vector3 b, float ra, float rb)
    {
        var (along, to) = (b - a, p - a);
        var t = Math.Clamp(Vector3.Dot(to, along) / along.LengthSquared(), 0f, 1f);
        return (to - along * t).Length() - float.Lerp(ra, rb, t);
    }

    // Two solids that flow into each other.
    private static float Join(float a, float b, float soft)
    {
        if (a == float.MaxValue || b == float.MaxValue)
            return MathF.Min(a, b);
        var h = MathF.Max(soft - MathF.Abs(a - b), 0f) / soft;
        return MathF.Min(a, b) - h * h * soft * 0.25f;
    }
}

/// <summary>Turns a distance function into a smooth mesh (surface nets).</summary>
internal static class SolidMesher
{
    /// <summary>The surface where <paramref name="distance"/> is 0, between two corners. <c>custom0</c>: the place, and <paramref name="kind"/> plus how open it is (0 to 0.9).</summary>
    public static ArrayMesh Build(Func<Vector3, float> distance, Vector3 from, Vector3 to, float cell, float kind, Material material)
    {
        var size = (to - from) / cell;
        var (nx, ny, nz) = ((int)size.X + 2, (int)size.Y + 2, (int)size.Z + 2);
        var values = new float[nx * ny * nz];
        Parallel.For(0, nz, z =>
        {
            for (var y = 0; y < ny; y++)
                for (var x = 0; x < nx; x++)
                    values[Index(x, y, z)] = distance(from + new Vector3(x, y, z) * cell);
        });

        var ids = new int[values.Length];
        var (positions, normals, uvs, places, indices) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<Vector4>(), new List<int>());
        for (var z = 0; z + 1 < nz; z++)
            for (var y = 0; y + 1 < ny; y++)
                for (var x = 0; x + 1 < nx; x++)
                {
                    var (sum, crossings) = (Vector3.Zero, 0);
                    for (var corner = 0; corner < 8; corner++)
                        for (var axis = 0; axis < 3; axis++)
                        {
                            if ((corner >> axis & 1) != 0)
                                continue;
                            var other = corner | 1 << axis;
                            var (a, b) = (At(x, y, z, corner), At(x, y, z, other));
                            if (a < 0f == b < 0f)
                                continue;
                            sum += Vector3.Lerp(Corner(corner), Corner(other), a / (a - b));
                            crossings++;
                        }

                    if (crossings == 0)
                        continue;
                    var p = from + (new Vector3(x, y, z) + sum / crossings) * cell;
                    var step = cell * 0.5f;
                    var normal = Vector3.Normalize(new Vector3(distance(p + Vector3.UnitX * step) - distance(p - Vector3.UnitX * step), distance(p + Vector3.UnitY * step) - distance(p - Vector3.UnitY * step),
                        distance(p + Vector3.UnitZ * step) - distance(p - Vector3.UnitZ * step)));
                    ids[Index(x, y, z)] = positions.Count;
                    positions.Add(p);
                    normals.Add(normal);
                    uvs.Add(new Vector2(p.X, p.Y));
                    places.Add(new Vector4(p, kind + 0.9f * Math.Clamp(distance(p + normal * 0.008f) / 0.008f, 0f, 1f)));
                }

        for (var z = 1; z + 1 < nz; z++)
            for (var y = 1; y + 1 < ny; y++)
                for (var x = 1; x + 1 < nx; x++)
                {
                    var inside = values[Index(x, y, z)] < 0f;
                    if (inside != values[Index(x + 1, y, z)] < 0f)
                        Quad(ids[Index(x, y - 1, z - 1)], ids[Index(x, y, z - 1)], ids[Index(x, y, z)], ids[Index(x, y - 1, z)]);
                    if (inside != values[Index(x, y + 1, z)] < 0f)
                        Quad(ids[Index(x - 1, y, z - 1)], ids[Index(x, y, z - 1)], ids[Index(x, y, z)], ids[Index(x - 1, y, z)]);
                    if (inside != values[Index(x, y, z + 1)] < 0f)
                        Quad(ids[Index(x - 1, y - 1, z)], ids[Index(x, y - 1, z)], ids[Index(x, y, z)], ids[Index(x - 1, y, z)]);
                }

        var mesh = new ArrayMesh();
        mesh.AddSurface(new MeshSurface([.. positions], [.. normals], [.. uvs], [.. indices], material) { Custom0 = [.. places] });
        return mesh;

        int Index(int x, int y, int z) => (z * ny + y) * nx + x;
        float At(int x, int y, int z, int corner) => values[Index(x + (corner & 1), y + (corner >> 1 & 1), z + (corner >> 2))];
        static Vector3 Corner(int corner) => new(corner & 1, corner >> 1 & 1, corner >> 2);

        void Quad(int a, int b, int c, int d)
        {
            if (Vector3.Dot(Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]), normals[a] + normals[c]) < 0f)
                (b, d) = (d, b);
            indices.AddRange([a, b, c, a, c, d]);
        }
    }
}
