// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>Tests that the tables behind the units of linear light (spec 04 section 6.10) change no bit of a color.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LinearUnitTableTests
{
    [TestMethod]
    public void Convert_AroundTheMiddleOfEveryTwoUnits_IsTheDefinition()
    {
        for (int unit = 0; unit < 100_000; unit++)
        {
            double middle = SrgbTransfer.Encode((unit + 0.5) / 100_000.0);
            AssertSame(middle);
            AssertSame(Math.BitDecrement(middle));
            AssertSame(Math.BitIncrement(middle));
            AssertSame(middle + 1e-9);
            AssertSame(middle - 1e-9);
        }
    }

    [TestMethod]
    public void Convert_BytesAndTheEndsOfTheRange_IsTheDefinition()
    {
        for (int i = 0; i < 256; i++)
        {
            double value = Quantization.ToUnit((byte)i);
            AssertSame(value);
            AssertSame(Math.BitIncrement(value));
            AssertSame(Math.BitDecrement(value));
        }

        foreach (double value in (double[])[-0.0, -1.0, 2.0, 0.04045, Math.BitIncrement(0.04045), double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            AssertSame(value);
        }
    }

    private static void AssertSame(double encoded)
    {
        ulong expected = BitConverter.DoubleToUInt64Bits(LinearUnitTable.Define(encoded));
        if (BitConverter.DoubleToUInt64Bits(LinearUnitTable.Convert(encoded)) != expected || BitConverter.DoubleToUInt64Bits(LinearUnitTable.ConvertByte(encoded)) != expected)
        {
            Assert.Fail($"{encoded:R} gives other bits than the definition.");
        }
    }
}
