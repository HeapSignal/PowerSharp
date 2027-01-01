// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>Tests that the short way of <see cref="DeterministicMath.Pow"/> has the bits of the long one, which defines them (FR-CORE-110).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class QuickPowTests
{
    private static readonly double[] s_exponents = [2.2, 2.4, 1.0 / 2.2, 1.0 / 2.4, 1.0 / 3.0, 0.4, 0.5, 1.0, 2.0, 3.0, -1.0, -3.0, 16.0, -16.0, 0.0, -0.0, double.Epsilon];

    [TestMethod]
    public void Pow_RandomPairs_HasTheBitsOfTheGeneralWay()
    {
        var random = new Random(20270101);
        for (int i = 0; i < 400_000; i++)
        {
            double x = (i & 3) switch
            {
                0 => random.NextDouble(),
                1 => 1.0 + ((random.NextDouble() - 0.5) * 0.02),
                2 => random.NextDouble() * 1000.0,
                _ => BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue)),
            };
            AssertSame(x, (i & 4) == 0 ? s_exponents[i / 8 % s_exponents.Length] : (random.NextDouble() - 0.5) * 34.0);
        }
    }

    [TestMethod]
    public void Pow_ValuesAroundTheLimitsOfTheShortWay_HasTheBitsOfTheGeneralWay()
    {
        double[] values =
        [
            0.0, -0.0, 1.0, -1.0, double.Epsilon, 2.2250738585072014E-308, double.MaxValue, double.PositiveInfinity, double.NegativeInfinity, double.NaN, 0.705078125, 1.41015625, 2.0,
            Math.BitDecrement(1.0), Math.BitIncrement(1.0), Math.BitDecrement(0.705078125), Math.BitDecrement(1.41015625), Math.BitDecrement(2.0), 8886110.520507872, 1.1253517471925912E-07,
        ];
        foreach (double x in values)
        {
            foreach (double y in s_exponents)
            {
                AssertSame(x, y);
                AssertSame(x, Math.BitIncrement(y));
                AssertSame(x, Math.BitDecrement(y));
            }

            foreach (double y in values)
            {
                AssertSame(x, y);
            }
        }
    }

    private static void AssertSame(double x, double y)
    {
        ulong expected = BitConverter.DoubleToUInt64Bits(DeterministicMath.PowGeneral(x, y));
        if (BitConverter.DoubleToUInt64Bits(DeterministicMath.Pow(x, y)) != expected)
        {
            Assert.Fail($"{x:R} ^ {y:R} is {DeterministicMath.Pow(x, y):R}, not {DeterministicMath.PowGeneral(x, y):R}.");
        }
    }
}
