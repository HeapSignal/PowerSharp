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
    /// <summary>The values were computed with integers of any size by another program from the definition of xorshift32, after the 8 numbers that are left out.</summary>
    [TestMethod]
    public void Generator_GivesTheSameNumbersEverywhere()
    {
        uint[] expected =
        [
            3120216979, 1067267639, 2989017562, 3379058227, 3060050788, 1108305632, 1958019241, 1084823001,
            542285520, 43795860, 3489566947, 2713533522, 3235419753, 2427335427, 2399237348, 2452169066,
        ];
        var noise = new SketchNoise(42);

        Assert.AreSequenceEqual(expected, Enumerable.Range(0, 16).Select(_ => noise.Next()));
    }

    [TestMethod]
    public void NumbersBetweenTwoOthers_FillTheRange()
    {
        var noise = new SketchNoise(42);

        float[] values = [.. Enumerable.Range(0, 1000).Select(_ => noise.Next(-2, 6))];

        Assert.IsTrue(values.All(static value => value is >= -2 and <= 6));
        Assert.IsLessThan(-1.9f, values.Min());
        Assert.IsGreaterThan(5.9f, values.Max());
        Assert.AreEqual(2, values.Average(), 0.3);
    }
}
