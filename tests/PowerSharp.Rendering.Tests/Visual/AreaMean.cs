// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>Makes an opaque picture smaller: each pixel is the mean of the area that it covers, with the parts of the pixels at its edges. It is not the resampler of the library, which is under test.</summary>
internal static class AreaMean
{
    public static RgbaImage Apply(RgbaImage image, int width, int height)
    {
        if (image.Width == width && image.Height == height)
        {
            return image;
        }

        double[] across = new double[width * image.Height * 4];
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                foreach ((int from, double share) in Shares(x, image.Width, width))
                {
                    for (int channel = 0; channel < 4; channel++)
                    {
                        across[(((y * width) + x) * 4) + channel] += share * image.Pixels[(((y * image.Width) + from) * 4) + channel];
                    }
                }
            }
        }

        double[] result = new double[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            foreach ((int from, double share) in Shares(y, image.Height, height))
            {
                for (int i = 0; i < width * 4; i++)
                {
                    result[(y * width * 4) + i] += share * across[(from * width * 4) + i];
                }
            }
        }

        return new RgbaImage(width, height, [.. result.Select(static value => (byte)Math.Round(value))]);
    }

    // Counted in parts of 1 / target of a source pixel, so that the edges are exact.
    private static IEnumerable<(int From, double Share)> Shares(int index, int source, int target)
    {
        int start = index * source;
        int end = start + source;
        for (int from = start / target; from * target < end; from++)
        {
            yield return (from, (Math.Min(end, (from + 1) * target) - Math.Max(start, from * target)) / (double)source);
        }
    }
}
