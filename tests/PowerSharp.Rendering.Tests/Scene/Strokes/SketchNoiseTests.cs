// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>The random numbers of sketched lines (T24.23.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-107")]
public sealed class SketchNoiseTests
{
    /// <summary>The 10,000th number of the seed 5489 is the one that the C++ standard gives for <c>std::mt19937</c> ([rand.predef]).</summary>
    [TestMethod]
    public void Generator_IsMersenneTwister()
    {
        var noise = new SketchNoise(5489);

        uint last = 0;
        for (int i = 0; i < 10_000; i++)
        {
            last = noise.Next();
        }

        Assert.AreEqual(4123659995u, last);
        Assert.AreEqual(1791095845u, new SketchNoise(1).Next());
    }

    [TestMethod]
    public void Remainders_FillTheRange()
    {
        var noise = new SketchNoise(42);

        double[] values = [.. Enumerable.Range(0, 1000).Select(_ => noise.Next(750.25))];

        Assert.IsTrue(values.All(static value => value is >= 0 and < 750.25));
        Assert.IsLessThan(10, values.Min());
        Assert.IsGreaterThan(740, values.Max());
        Assert.AreEqual(375, values.Average(), 30);
    }
}
