// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Emf;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>The pixels of a picture as a device-independent bitmap (FR-SVG-126).</summary>
[TestClass]
public sealed class EmfPictureTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Bits_AreBlueGreenRedFromTheBottom_AtEveryWidth(bool isOpaque)
    {
        for (int width = 1; width <= 21; width++)
        {
            const int Height = 2;
            using var image = RasterImage.Create(width, Height, PixelFormat.Rgba32Premultiplied);
            for (int y = 0; y < Height; y++)
            {
                Span<byte> row = image.GetRowSpan(y);
                for (int x = 0; x < width; x++)
                {
                    row[4 * x] = (byte)((3 * x) + (70 * y));
                    row[(4 * x) + 1] = (byte)((3 * x) + 1 + (70 * y));
                    row[(4 * x) + 2] = (byte)((3 * x) + 2 + (70 * y));
                    row[(4 * x) + 3] = isOpaque ? byte.MaxValue : (byte)200;
                }
            }

            var picture = EmfPicture.From(image);
            Assert.AreEqual(isOpaque, picture.IsOpaque);

            // The buffer held other bytes before.
            var data = new EmfBuffer();
            data.Append(picture.BitsLength).Fill(0xEE);
            data.Clear();
            picture.WriteBits(data);

            int pixel = isOpaque ? 3 : 4;
            int stride = ((width * pixel) + 3) / 4 * 4;
            byte[] expected = new byte[stride * Height];
            for (int y = 0; y < Height; y++)
            {
                ReadOnlySpan<byte> row = image.GetRowSpan(y);
                for (int x = 0; x < width; x++)
                {
                    int at = (stride * (Height - 1 - y)) + (pixel * x);
                    expected[at] = row[(4 * x) + 2];
                    expected[at + 1] = row[(4 * x) + 1];
                    expected[at + 2] = row[4 * x];
                    if (!isOpaque)
                    {
                        expected[at + 3] = row[(4 * x) + 3];
                    }
                }
            }

            Assert.AreEqual(Convert.ToHexString(expected), Convert.ToHexString(data.Written), $"Width {width}");
        }
    }
}
