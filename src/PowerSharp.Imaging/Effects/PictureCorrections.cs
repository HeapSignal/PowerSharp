// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Effects;

/// <summary>
/// The picture corrections that Office stores beside a picture and bakes into it: brightness and contrast, saturation, color temperature, and sharpness (spec 10 FR-FMT-170).
/// </summary>
/// <remarks>
/// <para>
/// No standard says what the numbers of the file do to a pixel. The formulas are the PowerSharp team's own, fitted to pictures that PowerPoint 16.0 build 20729 for Windows corrected;
/// <c>docs/research/picture-corrections.md</c> has the measurements and how far the formulas are from them. Every method leaves its argument alone and returns a new
/// <see cref="PixelFormat.Rgba32"/> image with the size, resolution, profile and metadata of the source, which the caller disposes. The pixels are taken as sRGB, and the alpha never changes. A value
/// that means no change gives the pixels of the source.
/// </para>
/// <para>The arithmetic is scalar and uses only the basic operations of IEEE 754 and <see cref="DeterministicMath"/>, so that the result has the same bytes on every machine (FR-FMT-172).</para>
/// </remarks>
public static class PictureCorrections
{
    /// <summary>The color temperature in kelvin that changes nothing.</summary>
    public const int NeutralTemperature = 6500;

    /// <summary>The lowest color temperature of the file format.</summary>
    public const int MinTemperature = 1500;

    /// <summary>The highest color temperature of the file format.</summary>
    public const int MaxTemperature = 11500;

    // The curve of the brightness. It is a line through black up to the knee, and nearly a line from there to the end; Knee is where the knee of a very small change is. Fitted to the changes of -1, -0.5
    // and 0.5; those of -0.2 and 0.2 and the color temperatures follow from them.
    private const double Knee = 0.372;
    private const double KneeRise = 0.578;
    private const double BrightSlope = 0.5848;
    private const double BrightBend = 0.0723;
    private const double DarkSlope = 0.6735;
    private const double DarkBend = 0.0554;
    private const double DarkestSlope = 0.0317;

    // A change of the lightness in a neighborhood that is smaller than this (5 percent of the range) is sharpened less, in proportion.
    private const double SharpenThreshold = 12.75;

    /// <summary>Changes the brightness and the contrast. The brightness comes first, which is an assumption where both change.</summary>
    /// <param name="source">The picture.</param>
    /// <param name="brightness">The change of the brightness, from -1 (nearly black) to 1 (white).</param>
    /// <param name="contrast">The change of the contrast, from -1 (a flat gray) to 1 (only the darkest and the lightest values).</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its range.</exception>
    public static RasterImage AdjustBrightnessContrast(RasterImage source, double brightness, double contrast)
    {
        Require(brightness, -1, 1, nameof(brightness));
        Require(contrast, -1, 1, nameof(contrast));
        byte[] table = new byte[256];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = ToByte(255 * Contrast(Brighten(i / 255.0, brightness), contrast));
        }

        return Map(source, (ref byte r, ref byte g, ref byte b) =>
        {
            r = table[r];
            g = table[g];
            b = table[b];
        });
    }

    /// <summary>Changes the saturation of the HSL model; hue and lightness stay. Below 1 the saturation is multiplied, above 1 it is raised to the power of one over the value.</summary>
    /// <param name="source">The picture.</param>
    /// <param name="saturation">The saturation: 0 gives grays, 1 changes nothing, and 4 is the most.</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="saturation"/> is not from 0 to 4.</exception>
    public static RasterImage AdjustSaturation(RasterImage source, double saturation)
    {
        Require(saturation, 0, 4, nameof(saturation));

        // The factors of the pairs of greatest and least channel that occur; no factor is 0.
        double[] factors = saturation > 1 ? new double[65536] : [];
        return Map(source, (ref byte r, ref byte g, ref byte b) =>
        {
            int most = Math.Max(r, Math.Max(g, b));
            int least = Math.Min(r, Math.Min(g, b));
            if (most == least)
            {
                return;
            }

            double factor = saturation;
            if (saturation > 1)
            {
                ref double known = ref factors[(most << 8) | least];
                if (known == 0)
                {
                    known = DeterministicMath.Pow((most - least) / (double)(255 - Math.Abs(most + least - 255)), (1 / saturation) - 1);
                }

                factor = known;
            }

            double lightness = (most + least) / 2.0;
            r = ToByte(lightness + ((r - lightness) * factor));
            g = ToByte(lightness + ((g - lightness) * factor));
            b = ToByte(lightness + ((b - lightness) * factor));
        });
    }

    /// <summary>
    /// Changes the color temperature: the picture becomes what it would be had its light, of the given temperature, been the neutral one. A temperature below <see cref="NeutralTemperature"/> makes it
    /// bluer, one above makes it more orange.
    /// </summary>
    /// <param name="source">The picture.</param>
    /// <param name="kelvin">The temperature of the light in kelvin, from <see cref="MinTemperature"/> to <see cref="MaxTemperature"/>.</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kelvin"/> is outside its range.</exception>
    public static RasterImage AdjustTemperature(RasterImage source, int kelvin)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(kelvin, MinTemperature);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(kelvin, MaxTemperature);

        // Each channel is brightened or darkened alone, by the share that the light of the temperature has in it. The exponents are measured.
        (double red, double green, double blue) = GetWhite(kelvin);
        (double neutralRed, double neutralGreen, double neutralBlue) = GetWhite(NeutralTemperature);
        byte[] reds = GetTable(neutralRed / red, 0.68);
        byte[] greens = GetTable(neutralGreen / green, 0.7);
        byte[] blues = GetTable(neutralBlue / blue, 0.6);
        return Map(source, (ref byte r, ref byte g, ref byte b) =>
        {
            r = reds[r];
            g = greens[g];
            b = blues[b];
        });

        static byte[] GetTable(double gain, double exponent)
        {
            double brightness = FindBrightness(DeterministicMath.Pow(gain, exponent));
            byte[] table = new byte[256];
            for (int i = 0; i < table.Length; i++)
            {
                table[i] = ToByte(255 * Brighten(i / 255.0, brightness));
            }

            return table;
        }
    }

    /// <summary>
    /// Sharpens or softens the picture. A negative amount gives the picture under a Gaussian blur. A positive one adds up to three times the difference of the luma to the blurred luma to all channels, so
    /// that the hues stay. The blur grows with the amount and does not depend on the size of the picture.
    /// </summary>
    /// <param name="source">The picture.</param>
    /// <param name="amount">The amount, from -1 (the softest) to 1.</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is not from -1 to 1.</exception>
    public static RasterImage SharpenSoften(RasterImage source, double amount)
    {
        Require(amount, -1, 1, nameof(amount));
        RasterImage result = Map(source, static (ref byte _, ref byte _, ref byte _) => { });
        if (amount == 0 || result.Width == 0)
        {
            return result;
        }

        try
        {
            Filter(result, amount);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    private delegate void PixelFunction(ref byte r, ref byte g, ref byte b);

    private static RasterImage Map(RasterImage source, PixelFunction function)
    {
        ArgumentNullException.ThrowIfNull(source);
        RasterImage result = PixelConverter.Convert(source, PixelFormat.Rgba32);
        for (int y = 0; y < result.Height; y++)
        {
            Span<byte> row = result.GetRowSpan(y);
            for (int i = 0; i < 4 * result.Width; i += 4)
            {
                function(ref row[i], ref row[i + 1], ref row[i + 2]);
            }
        }

        return result;
    }

    // The brightness curve for a value from 0 to 1.
    private static double Brighten(double value, double brightness)
    {
        if (brightness == 0)
        {
            return value;
        }

        double kneeX;
        double slope;
        double endX = 1;
        double endY = 1;
        double bend;
        if (brightness > 0)
        {
            // All that is above 1 - brightness becomes white.
            endX = 1 - brightness;
            if (value >= endX)
            {
                return 1;
            }

            kneeX = Knee * endX;
            slope = 1 / (endX * (1 - (BrightSlope * brightness)));
            bend = BrightBend * brightness;
        }
        else
        {
            // White becomes 1 - dark, but the darkest picture is not quite black.
            double dark = -brightness;
            kneeX = Knee + ((1 - Knee) * dark * (KneeRise + ((1 - KneeRise) * dark)));
            slope = GetDarkSlope(dark);
            endY = Math.Max(1 - dark, slope);
            bend = -DarkBend * dark * (1 - dark);
        }

        if (value <= kneeX)
        {
            return slope * value;
        }

        double kneeY = slope * kneeX;
        double part = (value - kneeX) / (endX - kneeX);
        return kneeY + ((endY - kneeY) * part) + (bend * part * (1 - part));
    }

    private static double GetDarkSlope(double dark)
    {
        return DarkestSlope + ((1 - DarkestSlope) * (1 - dark) / (1 + (DarkSlope * dark)));
    }

    // The brightness whose curve has a slope at black: the inverse of the two formulas for the slope.
    private static double FindBrightness(double slope)
    {
        if (slope > 1)
        {
            double sum = 1 + BrightSlope;
            return (sum - Math.Sqrt((sum * sum) - (4 * BrightSlope * (1 - (1 / slope))))) / (2 * BrightSlope);
        }

        double share = Math.Max(slope - DarkestSlope, 0) / (1 - DarkestSlope);
        return -(1 - share) / (1 + (DarkSlope * share));
    }

    // The contrast curve for a value from 0 to 1. Less contrast is the inverse of more.
    private static double Contrast(double value, double contrast)
    {
        switch (contrast)
        {
            case 0:
                return value;
            case 1:
                return value < 0.5 ? 0 : 1;
            case -1:
                return value < 0.5 ? 127 / 255.0 : 128 / 255.0;
            case > 0:
                return AddContrast(value, contrast);
        }

        double low = 0;
        double high = 1;
        for (int i = 0; i < 50; i++)
        {
            double middle = (low + high) / 2;
            if (AddContrast(middle, -contrast) < value)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return high;
    }

    // A logistic curve through black, the middle and white, mixed with the value itself for a contrast below 0.5. How steep it is between 0.5 and 1 is an assumption.
    private static double AddContrast(double value, double contrast)
    {
        double steepness = contrast <= 0.5 ? 6.2 + (4.4 * contrast) : 4.2 / (1 - contrast);
        double least = Logistic(-steepness / 2);
        double curve = (Logistic(steepness * (value - 0.5)) - least) / (1 - (2 * least));
        return value + (Math.Min(2 * contrast, 1) * (curve - value));
    }

    private static double Logistic(double value)
    {
        return 1 / (1 + DeterministicMath.Exp(-value));
    }

    // Softens or sharpens in place. The blur is that of the premultiplied colors, so that the color of transparent pixels has no part in it; beyond the edges the pixels of the edge go on.
    private static void Filter(RasterImage image, double amount)
    {
        int width = image.Width;
        int height = image.Height;
        double[] weights = GetWeights(Math.Abs(amount));
        int radius = weights.Length - 1;

        // The rows of the source that the present one needs, already blurred along the row; row y is at y modulo their number.
        double[][] blurred = new double[(2 * radius) + 1][];
        for (int i = 0; i < blurred.Length; i++)
        {
            blurred[i] = new double[4 * width];
        }

        int next = 0;
        Span<double> sums = stackalloc double[4];
        for (int y = 0; y < height; y++)
        {
            for (; next <= Math.Min(y + radius, height - 1); next++)
            {
                BlurRow(image.GetRowSpan(next), blurred[next % blurred.Length], width, weights);
            }

            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < 4 * width; i += 4)
            {
                if (row[i + 3] == 0)
                {
                    continue;
                }

                sums.Clear();
                for (int offset = -radius; offset <= radius; offset++)
                {
                    double[] other = blurred[Math.Clamp(y + offset, 0, height - 1) % blurred.Length];
                    double weight = weights[Math.Abs(offset)];
                    sums[0] += weight * other[i];
                    sums[1] += weight * other[i + 1];
                    sums[2] += weight * other[i + 2];
                    sums[3] += weight * other[i + 3];
                }

                if (amount < 0)
                {
                    row[i] = ToByte(sums[0] / sums[3]);
                    row[i + 1] = ToByte(sums[1] / sums[3]);
                    row[i + 2] = ToByte(sums[2] / sums[3]);
                    continue;
                }

                double difference = Luma(row[i], row[i + 1], row[i + 2]) - (Luma(sums[0], sums[1], sums[2]) / sums[3]);
                double change = 3 * amount * difference * Math.Min(Math.Abs(difference) / SharpenThreshold, 1);
                row[i] = ToByte(row[i] + change);
                row[i + 1] = ToByte(row[i + 1] + change);
                row[i + 2] = ToByte(row[i + 2] + change);
            }
        }
    }

    private static double Luma(double r, double g, double b)
    {
        return (0.299 * r) + (0.587 * g) + (0.114 * b);
    }

    // The weights of a Gaussian in the middle and at each distance from it. Its deviation in pixels is measured: 0.38, 0.72 and 1.34 for amounts of 0.2, 0.5 and 1.
    private static double[] GetWeights(double amount)
    {
        double deviation = 0.1675 + (1.034 * amount) + (0.141 * amount * amount);
        double[] weights = new double[(int)Math.Ceiling(3 * deviation) + 1];
        double sum = 0;
        for (int i = 0; i < weights.Length; i++)
        {
            weights[i] = DeterministicMath.Exp(-(i * i) / (2 * deviation * deviation));
            sum += i == 0 ? weights[i] : 2 * weights[i];
        }

        for (int i = 0; i < weights.Length; i++)
        {
            weights[i] /= sum;
        }

        return weights;
    }

    private static void BlurRow(ReadOnlySpan<byte> row, double[] target, int width, double[] weights)
    {
        int radius = weights.Length - 1;
        for (int x = 0; x < width; x++)
        {
            double r = 0;
            double g = 0;
            double b = 0;
            double a = 0;
            for (int offset = -radius; offset <= radius; offset++)
            {
                int at = 4 * Math.Clamp(x + offset, 0, width - 1);
                double weight = weights[Math.Abs(offset)] * row[at + 3];
                r += weight * row[at];
                g += weight * row[at + 1];
                b += weight * row[at + 2];
                a += weight;
            }

            target[4 * x] = r;
            target[(4 * x) + 1] = g;
            target[(4 * x) + 2] = b;
            target[(4 * x) + 3] = a;
        }
    }

    // The color of a black body in linear sRGB (IEC 61966-2-1), with the luminance 1: M. Krystek, "An algorithm to calculate correlated colour temperature", Color Research and Application 10 (1985), for
    // 1,000 to 15,000 K. Blue is not positive for the lowest temperatures, where the smallest share stands for it.
    private static (double R, double G, double B) GetWhite(double t)
    {
        double u = (0.860117757 + (1.54118254e-4 * t) + (1.28641212e-7 * t * t)) / (1 + (8.42420235e-4 * t) + (7.08145163e-7 * t * t));
        double v = (0.317398726 + (4.22806245e-5 * t) + (4.20481691e-8 * t * t)) / (1 - (2.89741816e-5 * t) + (1.61456053e-7 * t * t));
        double scale = (2 * u) - (8 * v) + 4;
        double x = 3 * u / scale;
        double y = 2 * v / scale;
        double bigX = x / y;
        double bigZ = (1 - x - y) / y;
        return (
            (3.2406 * bigX) - 1.5372 - (0.4986 * bigZ),
            (-0.9689 * bigX) + 1.8758 + (0.0415 * bigZ),
            Math.Max((0.0557 * bigX) - 0.204 + (1.057 * bigZ), 0.001));
    }

    // Half a step goes up, as in PowerPoint.
    private static byte ToByte(double value)
    {
        return (byte)Math.Clamp(Math.Floor(value + 0.5), 0, 255);
    }

    private static void Require(double value, double least, double most, string name)
    {
        if (!(value >= least && value <= most))
        {
            throw new ArgumentOutOfRangeException(name, value, FormattableString.Invariant($"The value must be from {least} to {most}."));
        }
    }
}
