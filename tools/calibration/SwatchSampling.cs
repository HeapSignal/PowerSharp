// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Calibration;

/// <summary>A swatch of a calibration deck: its color and the middle of it in the picture.</summary>
/// <param name="Name">The name.</param>
/// <param name="Color">The color that the deck declares, with at most one transform to be compared in more than one space.</param>
/// <param name="X">The column of the middle, in pixels.</param>
/// <param name="Y">The row of the middle, in pixels.</param>
internal sealed record Swatch(string Name, ColorSpec Color, int X, int Y);

/// <summary>The spaces in which a transform can work.</summary>
internal enum CandidateSpace
{
    /// <summary>The space is given by the definition of the transform.</summary>
    Fixed,

    /// <summary>Linear light.</summary>
    Linear,

    /// <summary>The gamma-encoded components.</summary>
    Encoded,

    /// <summary>The color has another base than srgbClr or several transforms, and the library resolved it.</summary>
    Resolver,
}

/// <summary>How a result becomes 8 bits.</summary>
internal enum CandidateRounding
{
    /// <summary>To the nearest; exactly n + 0.5 becomes n + 1.</summary>
    TiesUp,

    /// <summary>To the nearest; exactly n + 0.5 becomes n.</summary>
    TiesDown,

    /// <summary>To the nearest; exactly n + 0.5 becomes the even one.</summary>
    TiesToEven,

    /// <summary>The base color and the result are first rounded to 1/100,000 of linear light, after which no component is n + 0.5.</summary>
    LinearUnits,
}

/// <summary>The difference of a swatch from one candidate: ours minus the picture, for each channel.</summary>
internal sealed record SwatchError(Swatch Swatch, CandidateSpace Space, CandidateRounding Rounding, (byte R, byte G, byte B) Sampled, (byte R, byte G, byte B) Resolved)
{
    public (int R, int G, int B) Difference => (Resolved.R - Sampled.R, Resolved.G - Sampled.G, Resolved.B - Sampled.B);

    public int Largest => Math.Max(Math.Abs(Difference.R), Math.Max(Math.Abs(Difference.G), Math.Abs(Difference.B)));
}

/// <summary>
/// Compares the swatches of a calibration deck in PowerPoint's picture with every candidate space and rounding (T04.09.02, TR-CORE-005). The arithmetic of a
/// single transform is written here from chapter 04 section 6.8, so that it does not depend on the decisions that the library made.
/// </summary>
internal static class SwatchSampling
{
    // Double arithmetic stays far below this; a component that near to n + 0.5 is a tie.
    private const double TieWidth = 1e-9;

    /// <summary>Gets the median of 3 x 3 pixels for each channel, so that a stray pixel does not count.</summary>
    public static (byte R, byte G, byte B) Sample(RgbaImage picture, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentOutOfRangeException.ThrowIfLessThan(x, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(y, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, picture.Width - 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, picture.Height - 1);
        byte[] red = new byte[9];
        byte[] green = new byte[9];
        byte[] blue = new byte[9];
        for (int i = 0; i < 9; i++)
        {
            (red[i], green[i], blue[i], _) = picture[x - 1 + (i % 3), y - 1 + (i / 3)];
        }

        Array.Sort(red);
        Array.Sort(green);
        Array.Sort(blue);
        return (red[4], green[4], blue[4]);
    }

    /// <summary>Compares every swatch with its candidates.</summary>
    public static IReadOnlyList<SwatchError> Compare(RgbaImage picture, IEnumerable<Swatch> swatches)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        var errors = new List<SwatchError>();
        foreach (Swatch swatch in swatches)
        {
            (byte R, byte G, byte B) sampled = Sample(picture, swatch.X, swatch.Y);
            foreach ((CandidateSpace space, CandidateRounding rounding, double[] color) in Candidates(swatch.Color))
            {
                errors.Add(new SwatchError(swatch, space, rounding, sampled, (Quantize(color[0], rounding), Quantize(color[1], rounding), Quantize(color[2], rounding))));
            }
        }

        return errors;
    }

    /// <summary>Writes a line for each swatch and candidate.</summary>
    public static string ToCsv(IEnumerable<SwatchError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var csv = new StringBuilder("swatch,base,transforms,space,rounding,sampled,resolved,red,green,blue\n");
        foreach (SwatchError error in errors)
        {
            string transforms = string.Join(' ', error.Swatch.Color.Transforms.Select(static t => t.HasValue ? string.Create(CultureInfo.InvariantCulture, $"{t.ElementName}={t.Value}") : t.ElementName));
            string color = error.Swatch.Color.Kind == ColorKind.Srgb ? Hex((error.Swatch.Color.Srgb.R, error.Swatch.Color.Srgb.G, error.Swatch.Color.Srgb.B)) : error.Swatch.Color.Kind.ToString();
            _ = csv.Append(CultureInfo.InvariantCulture, $"{error.Swatch.Name},{color},{transforms},{error.Space},{error.Rounding},{Hex(error.Sampled)},{Hex(error.Resolved)},{error.Difference.R},{error.Difference.G},{error.Difference.B}\n");
        }

        return csv.ToString();
    }

    /// <summary>Lists the largest error and the number of swatches that are off by more than one, for every kind of transform and candidate.</summary>
    public static string Summary(IEnumerable<SwatchError> errors)
    {
        var summary = new StringBuilder("transform | space | rounding | swatches | equal | off by more than 1 | largest error\n");
        foreach (IGrouping<(ColorTransformKind Kind, CandidateSpace Space, CandidateRounding Rounding), SwatchError> group in errors
            .Where(static error => error.Swatch.Color.Transforms.Count == 1)
            .GroupBy(static error => (error.Swatch.Color.Transforms[0].Kind, error.Space, error.Rounding))
            .OrderBy(static group => group.Key))
        {
            _ = summary.Append(
                CultureInfo.InvariantCulture,
                $"{group.First().Swatch.Color.Transforms[0].ElementName} | {group.Key.Space} | {group.Key.Rounding} | {group.Count()} | {group.Count(static e => e.Largest == 0)} | {group.Count(static e => e.Largest > 1)} | {group.Max(static e => e.Largest)}\n");
        }

        return summary.ToString();
    }

    private static string Hex((byte R, byte G, byte B) color)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{color.R:X2}{color.G:X2}{color.B:X2}");
    }

    private static byte Quantize(double component, CandidateRounding rounding)
    {
        double scaled = Math.Clamp(component, 0, 1) * 255;
        double floor = Math.Floor(scaled);
        if (Math.Abs(scaled - floor - 0.5) > TieWidth)
        {
            return (byte)Math.Round(scaled);
        }

        return rounding switch
        {
            CandidateRounding.TiesDown => (byte)floor,
            CandidateRounding.TiesToEven => (byte)(floor % 2 == 0 ? floor : floor + 1),
            _ => (byte)(floor + 1),
        };
    }

    private static IEnumerable<(CandidateSpace Space, CandidateRounding Rounding, double[] Color)> Candidates(ColorSpec color)
    {
        if (color.Kind != ColorKind.Srgb || color.Transforms is not [{ } transform] || Step(transform) is not { } step)
        {
            ColorF resolved = ColorResolver.Resolve(color, EmptyColors.Instance);
            yield return (CandidateSpace.Resolver, CandidateRounding.LinearUnits, [resolved.R, resolved.G, resolved.B]);
            yield break;
        }

        CandidateSpace[] spaces = transform.Kind is ColorTransformKind.Tint or ColorTransformKind.Shade or ColorTransformKind.Inverse or ColorTransformKind.Gray
            or (>= ColorTransformKind.Red and <= ColorTransformKind.BlueModulation)
            ? [CandidateSpace.Linear, CandidateSpace.Encoded]
            : [CandidateSpace.Fixed];
        foreach (CandidateSpace space in spaces)
        {
            foreach (CandidateRounding rounding in Enum.GetValues<CandidateRounding>())
            {
                double[] components = [color.Srgb.R / 255.0, color.Srgb.G / 255.0, color.Srgb.B / 255.0];
                if (rounding == CandidateRounding.LinearUnits)
                {
                    components = ToUnits(components);
                }

                double[] result = space == CandidateSpace.Linear ? [.. step([.. components.Select(SrgbTransfer.Decode)]).Select(SrgbTransfer.Encode)] : step(components);
                yield return (space, rounding, rounding == CandidateRounding.LinearUnits ? ToUnits(result) : result);
            }
        }
    }

    // Colors as PowerPoint keeps them: whole 1/100,000 of linear light, the unit of scrgbClr.
    private static double[] ToUnits(double[] encoded)
    {
        return [.. encoded.Select(static c => SrgbTransfer.Encode(Math.Round(SrgbTransfer.Decode(c) * 100_000) / 100_000))];
    }

    private static Func<double[], double[]>? Step(ColorTransform transform)
    {
        double v = transform.Value / 100_000.0;
        return transform.Kind switch
        {
            ColorTransformKind.Tint => c => [.. c.Select(x => 1 - ((1 - x) * v))],
            ColorTransformKind.Shade => c => [.. c.Select(x => x * v)],
            ColorTransformKind.Inverse => static c => [.. c.Select(static x => 1 - x)],
            ColorTransformKind.Complement => static c => [.. c.Select(x => c.Max() + c.Min() - x)],
            ColorTransformKind.Gamma => static c => [.. c.Select(SrgbTransfer.Encode)],
            ColorTransformKind.InverseGamma => static c => [.. c.Select(SrgbTransfer.Decode)],
            ColorTransformKind.Gray => static c => [.. Enumerable.Repeat((0.2126 * c[0]) + (0.7152 * c[1]) + (0.0722 * c[2]), 3)],
            >= ColorTransformKind.Red and <= ColorTransformKind.BlueModulation => c =>
            {
                int index = transform.Kind - ColorTransformKind.Red;
                double[] result = [.. c];
                result[index / 3] = Change(index % 3, c[index / 3], v);
                return result;
            }
            ,
            >= ColorTransformKind.Hue and <= ColorTransformKind.LuminanceModulation => c => ChangeHsl(transform, c),
            _ => null,
        };
    }

    // The three transforms of a family: set, offset and modulation.
    private static double Change(int operation, double value, double by)
    {
        return operation switch { 0 => by, 1 => value + by, _ => value * by };
    }

    private static double[] ChangeHsl(ColorTransform transform, double[] c)
    {
        int index = transform.Kind - ColorTransformKind.Hue;
        double v = transform.Value / 100_000.0;
        HslConversion.RgbToHsl(c[0], c[1], c[2], out double hue, out double saturation, out double luminance);
        bool isGray = saturation == 0;
        if (index < 3)
        {
            hue = Change(index, hue, index < 2 ? transform.Value / 60_000.0 : v);
        }
        else if (index < 6)
        {
            saturation = Change(index - 3, saturation, v);
        }
        else
        {
            luminance = Math.Clamp(Change(index - 6, luminance, v), 0, 1);
        }

        HslConversion.HslToRgb(hue, saturation, luminance, out double red, out double green, out double blue);

        // A gray that receives a saturation has the hue 0, but blue is not brought back into the circle (spec 04 section 6.8).
        return isGray && index >= 3 && saturation != 0 ? [red, green, (3 * green) - (2 * red)] : [red, green, blue];
    }

    private sealed class EmptyColors : IColorContext
    {
        public static EmptyColors Instance { get; } = new();

        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(ThemeColorName slot)
        {
            return null;
        }
    }
}
