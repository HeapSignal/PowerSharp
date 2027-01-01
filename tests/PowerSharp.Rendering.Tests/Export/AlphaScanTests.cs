// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Rendering.Tests.Export;

[TestClass]
public sealed class AlphaScanTests
{
    // Around the widths of the vectors, with the one pixel that differs at every place.
    [TestMethod]
    public void OnePixelDecides_AtEveryPlace()
    {
        for (int width = 0; width <= 40; width++)
        {
            byte[] opaque = new byte[4 * width];
            byte[] clear = new byte[4 * width];
            for (int i = 0; i < opaque.Length; i++)
            {
                opaque[i] = i % 4 == 3 ? byte.MaxValue : (byte)i;
                clear[i] = i % 4 == 3 ? (byte)0 : byte.MaxValue;
            }

            Assert.IsTrue(AlphaScan.IsOpaque(opaque));
            Assert.IsTrue(AlphaScan.IsTransparent(clear));
            for (int x = 0; x < width; x++)
            {
                opaque[(4 * x) + 3] = 254;
                clear[(4 * x) + 3] = 1;
                Assert.IsFalse(AlphaScan.IsOpaque(opaque), $"{x} of {width}");
                Assert.IsFalse(AlphaScan.IsTransparent(clear), $"{x} of {width}");
                opaque[(4 * x) + 3] = byte.MaxValue;
                clear[(4 * x) + 3] = 0;
            }
        }
    }
}
