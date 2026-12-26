using System.Numerics;
using MainframeEngine;
using MainframeEngine.Trees;

namespace Forest.Tests;

/// <summary>The voxel trunk, the meshes made of it and what decides where a tree falls (docs/design/forest.md#woodcutting), without a world.</summary>
public sealed class WoodcuttingTests
{
    private static readonly Lazy<TreeSpecies[]> s_species = new(() => ForestVegetation.CreateTreeSpecies(clusters: true));

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(6)]
    public void AWholeTrunkIsWhereTheTreesBarkWas(int species)
    {
        var tree = Ready(species);
        var wood = tree.Wood;
        var mesh = WoodMesher.Mesh(wood, 0, wood.Height);
        Assert.NotNull(mesh.Bark);
        Assert.InRange(mesh.Bark.Indices.Length / 3, 1000, 200_000);
        foreach (var at in mesh.Bark.Positions)
        {
            var depth = wood.Shape.DepthAt(wood.Shape.LayerAt(at.Y), new Vector2(at.X, at.Z));
            Assert.InRange(MathF.Abs(depth), 0f, wood.Cell * 0.6f);
        }

        // Nothing but its two ends could be bare wood, and those are open.
        Assert.True(mesh.Wood is null || mesh.Wood.Indices.Length < mesh.Bark.Indices.Length / 50, $"{mesh.Wood?.Indices.Length} of bare wood");
        AssertFacesOut(mesh.Bark);
    }

    [Fact]
    public void SlabsMeetWithoutAGap()
    {
        var wood = Ready(0).Wood;
        wood.Cut(Blow(wood, Vector3.UnitX, 1f, 0));
        var whole = Triangles(WoodMesher.Mesh(wood, 0, wood.Height));
        var parts = 0;
        for (var from = 0; from < wood.Height; from += 16)
            parts += Triangles(WoodMesher.Mesh(wood, from, from + 16));
        Assert.Equal(whole, parts);

        static int Triangles(WoodMesher.Result mesh) => ((mesh.Bark?.Indices.Length ?? 0) + (mesh.Wood?.Indices.Length ?? 0)) / 3;
    }

    [Fact]
    public void ABlowTakesOutWhatFliesAway()
    {
        var wood = Ready(0).Wood;
        var before = Volume(wood);
        var blow = Blow(wood, Vector3.UnitX, 1f, 0);
        var piece = wood.Cut(blow);
        var gone = before - Volume(wood);
        Assert.InRange(gone, 1e-4f, 2e-3f); // a fistful to two
        Assert.InRange(piece.Volume, gone * 0.6f, gone * 1.4f);
        var mesh = WoodMesher.Mesh(piece, Vector3.Zero, piece.Wood);
        Assert.NotNull(mesh.Bark); // the outside of the chip
        Assert.NotNull(mesh.Wood);
        AssertFacesOut(mesh.Wood);
        Assert.True(wood.DepthAt(blow.Point + blow.Direction * 0.04f) <= 0f);
        Assert.True(wood.DepthAt(blow.Point + blow.Direction * 0.14f) > 0f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(70f)]
    [InlineData(200f)]
    [InlineData(310f)]
    public void ATreeFallsTowardsItsNotch(float degrees)
    {
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(degrees));
        var side = new Vector3(cos, 0f, sin);
        var (footing, blows, share) = Fell(Ready(0), (_, _) => side);
        Assert.InRange(blows, 5, 80);
        Assert.InRange(share, 0.02f, 0.5f); // it goes before the last of the wood is cut
        Assert.True(Vector2.Dot(footing.Falls, new Vector2(cos, sin)) > 0.8f, $"notch {side}, falls {footing.Falls}");
    }

    [Fact]
    public void ABackCutSendsItOverTheHinge()
    {
        // A notch past the middle, so that the weight hangs over it, then the rest from behind.
        var (footing, _, _) = Fell(Ready(0), static (blow, share) => share > 0.42f ? Vector3.UnitZ : -Vector3.UnitZ);
        Assert.True(footing.Falls.Y > 0.7f, $"falls {footing.Falls}");
    }

    [Fact]
    public void AWholeTreeStands()
    {
        foreach (var species in (int[])[0, 1, 2, 3, 4, 5, 6])
            Assert.True(Ready(species) is var tree && tree.Balance.Weigh(tree.Wood).Load < 0.2f);
    }

    [Fact]
    public void ATreeThatFallsLeavesAStumpAndALog()
    {
        var tree = Ready(0);
        var (footing, _, _) = Fell(tree, static (_, _) => Vector3.UnitX);
        var before = Volume(tree.Wood);
        var (stump, log) = tree.Wood.Split(footing.Layer, footing.Falls, 3);
        Assert.InRange(Volume(stump) + Volume(log), before * 0.93f, before * 1.01f);
        Assert.True(stump.Sections[0].Area > 0f && stump.Sections[^1].Area == 0f);
        Assert.True(log.Sections[0].Area == 0f && log.Sections[^1].Area > 0f);
        Assert.InRange(tree.Wood.NotchAngle(footing.Layer, footing.Hinge, footing.Falls), 0.02f, MathF.PI / 2f);
        Assert.True(tree.LogShape(tree.Wood.HeightOf(footing.Layer), Vector3.Zero).Shapes.Length > 5);
    }

    [Fact]
    public void TheRestOfTheTreeKeepsItsBranchesAndLeaves()
    {
        var tree = Ready(0);
        Assert.Equal(3, tree.Levels.Length);
        Assert.NotEmpty(tree.Branches);
        foreach (var level in tree.Levels)
        {
            Assert.NotNull(level.Leaves);
            var bark = level.Bark.Surfaces[0];
            foreach (var index in bark.Indices)
                if (bark.Custom0[index].Y == 0f)
                    Assert.True(bark.Positions[index].Y * tree.Place.Scale > TrunkVoxels.Top - 0.1f);
        }
    }

    internal static TreeCutaway Ready(int species, float scale = 0.8f) => TreeCutaway.Of(s_species.Value[species], new TreePlacement(new Vector3(3f, 0f, 5f), 0f, scale, species), 0.12f, 0.04f);

    // Chops at waist height from the side that `from` names until it breaks.
    private static (TreeFooting Footing, int Blows, float Share) Fell(TreeCutaway tree, Func<int, float, Vector3> from)
    {
        var (footing, share, blows) = (default(TreeFooting), 1f, 0);
        for (; blows < 400; blows++)
        {
            var side = from(blows, share);
            var before = Volume(tree.Wood);
            var cut = Blow(tree.Wood, side, 0.95f, blows);
            tree.Wood.Cut(cut);
            footing = tree.Balance.Weigh(tree.Wood, footing);
            share = 1f;
            for (var layer = 0; layer < tree.Wood.Height; layer++)
                share = MathF.Min(share, tree.Wood.Sections[layer].Area / tree.Wood.WholeAreaOf(layer));
            if (footing.Load >= 1f)
                break;
            Assert.True(Volume(tree.Wood) <= before);
        }

        return (footing, blows + 1, share);
    }

    // A blow from outside towards the middle, going a little to the left and right and up and down as a person's would.
    private static AxeCut Blow(TrunkVoxels wood, Vector3 side, float height, int number)
    {
        var across = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, side));
        var radius = wood.Shape.RadiusOf(wood.Shape.LayerAt(height));
        var middle = wood.Shape.CentreOf(wood.Shape.LayerAt(height));
        var from = new Vector3(middle.X, height + (number % 2 == 0 ? 0.03f : -0.01f), middle.Y) + side * (radius + 0.5f) + across * ((number / 2 % 5 - 2) * 0.35f * radius);
        var direction = Vector3.Normalize(-side - Vector3.UnitY * (number % 2 == 0 ? 0.6f : -0.05f));
        var hit = wood.RayCast(from, Vector3.Normalize(-side), 3f, out var at) ? at : from;
        return new AxeCut(hit, direction, across, 0.09f, 0.22f, 0.06f, number);
    }

    private static float Volume(TrunkVoxels wood)
    {
        var volume = 0f;
        foreach (var section in wood.Sections)
            volume += section.Area * wood.Cell;
        return volume;
    }

    private static void AssertFacesOut(MeshSurface surface)
    {
        var (right, wrong) = (0, 0);
        for (var i = 0; i < surface.Indices.Length; i += 3)
        {
            var (a, b, c) = (surface.Indices[i], surface.Indices[i + 1], surface.Indices[i + 2]);
            var face = Vector3.Cross(surface.Positions[b] - surface.Positions[a], surface.Positions[c] - surface.Positions[a]);
            if (Vector3.Dot(face, surface.Normals[a] + surface.Normals[b] + surface.Normals[c]) >= 0f)
                right++;
            else
                wrong++;
        }

        Assert.True(wrong < right * 0.05f, $"{wrong} of {right + wrong} triangles face in");
    }
}
