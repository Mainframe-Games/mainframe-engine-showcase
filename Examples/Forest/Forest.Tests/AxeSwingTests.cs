using System.Numerics;
using MainframeEngine;

namespace Forest.Tests;

/// <summary>How the axe is swung (docs/design/forest.md#the-swing): what makes it a feller's swing, in numbers.</summary>
public sealed class AxeSwingTests
{
    private static readonly Vector3 s_cut = new(0f, -0.7f, -1.15f);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheBladeComesOverTheRightShoulderAndLandsInTheCut(bool down)
    {
        var hit = AxeSwing.Hit(s_cut, down);
        Assert.True(Vector3.Distance(hit.Edge, s_cut) < 0.01f, $"{hit.Edge}");
        var top = AxeSwing.Top(hit);
        Assert.True(top.Edge is { X: > 0.1f, Z: > 0f }, $"behind the right shoulder: {top.Edge}");
        Assert.True(!down || top.Edge.Y > -0.05f, $"and above it: {top.Edge}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheBladeLeadsAllTheWayDown(bool down)
    {
        var hit = AxeSwing.Hit(s_cut, down);
        var fastest = 0f;
        for (var t = 0.4f; t < 0.99f; t += 0.02f)
        {
            var (now, next) = (AxeSwing.Striking(hit, t), AxeSwing.Striking(hit, t + 0.02f));
            var way = next.Edge - now.Edge;
            Assert.True(Vector3.Dot(Vector3.Normalize(way), Vector3.Transform(-Vector3.UnitZ, now.Turn)) > 0.7f, $"at {t:0.00} the axe goes {way}");
            fastest = MathF.Max(fastest, way.Length() / (0.02f * AxeSwing.Strike));
        }

        Assert.InRange(fastest, 10f, 25f); // m/s, as fast as a man swings
    }

    [Fact]
    public void TheUpperHandSlidesFromTheHeadToTheOtherHand()
    {
        var hit = AxeSwing.Hit(s_cut, down: true);
        Assert.InRange(AxeModel.Edge.Y - AxeSwing.Top(hit).Slide, 0.1f, 0.25f);
        Assert.InRange(hit.Slide - AxeSwing.LowerHand, 0.08f, 0.12f); // glove at glove
        var before = float.MaxValue;
        for (var t = 0f; t <= 1f; t += 0.05f)
        {
            var slide = AxeSwing.Striking(hit, t).Slide;
            Assert.True(slide <= before);
            before = slide;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAxePassesBesideTheFaceNotThroughIt(bool down)
    {
        var hit = AxeSwing.Hit(s_cut, down);
        for (var t = 0f; t <= 1f; t += 0.05f)
        {
            var grasp = AxeSwing.Striking(hit, t);
            for (var height = AxeSwing.LowerHand; height < 0.65f; height += 0.05f)
                Assert.True(grasp.At(height).Length() > 0.17f, $"the haft at {t:0.00}, {height:0.00}: {grasp.At(height)}");
            var hand = grasp.At(grasp.Slide);
            Assert.True(hand.Z > 0.05f || hand.Length() > 0.27f, $"the hand at {t:0.00}: {hand}");
        }
    }

    [Fact]
    public void NothingJumpsBetweenThePartsOfASwing()
    {
        var hit = AxeSwing.Hit(s_cut, down: true);
        Same(AxeSwing.Carry, AxeSwing.Raising(AxeSwing.Carry, AxeSwing.Top(hit), 0f));
        Same(AxeSwing.Top(hit), AxeSwing.Raising(AxeSwing.Carry, AxeSwing.Top(hit), 1f));
        Same(hit, AxeSwing.Striking(hit, 1f));
        Same(hit, AxeSwing.Freeing(hit, 0f));

        static void Same(Grasp a, Grasp b)
        {
            Assert.True(Vector3.Distance(a.Edge, b.Edge) < 0.01f && Vector3.Distance(a.Hand, b.Hand) < 0.01f, $"{a} {b}");
            Assert.Equal(a.Slide, b.Slide, 3);
        }
    }

    [Fact]
    public void BothHandsStayOnTheHaftAndTheArmsKeepTheirLength()
    {
        var hit = AxeSwing.Hit(s_cut, down: true);
        var rolls = new Vector3[2];
        for (var t = 0f; t <= 1f; t += 0.05f)
        {
            var grasp = AxeSwing.Striking(hit, t);
            for (var arm = 0; arm < 2; arm++)
            {
                var bent = Arms.Reach(grasp, arm == 1, ref rolls[arm], 1f);
                Assert.True(Vector3.Distance(bent.Glove.Translation, grasp.At(arm == 1 ? AxeSwing.LowerHand : grasp.Slide)) < 1e-3f);
                Assert.InRange(Vector3.Distance(bent.Forearm.Translation, bent.UpperArm.Translation), ArmModel.Forearm - 0.01f, ArmModel.Forearm * 1.26f);
            }
        }
    }
}
