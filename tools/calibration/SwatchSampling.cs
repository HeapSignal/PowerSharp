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
}

/// <summary>What happens to a component of exactly n + 0.5.</summary>
internal enum CandidateTie
{
    /// <summary>It becomes n + 1.</summary>
    Up,

    /// <summary>It becomes n.</summary>
    Down,

    /// <summary>It becomes the even one.</summary>
    Even,
}

/// <summary>The difference of a swatch from one candidate: ours minus the picture, for each channel.</summary>
internal sealed record SwatchError(Swatch Swatch, CandidateSpace Space, CandidateTie Tie, (byte R, byte G, byte B) Sampled, (byte R, byte G, byte B) Resolved)
{
    public (int R, int G, int B) Difference => (Resolved.R - Sampled.R, Resolved.G - Sampled.G, Resolved.B - Sampled.B);

    public int Largest => Math.Max(Math.Abs(Difference.R), Math.Max(Math.Abs(Difference.G), Math.Abs(Difference.B)));
}

/// <summary>
/// Compares the swatches of a calibration deck in PowerPoint's picture with every candidate space and tie rule (T04.09.02, TR-CORE-005). The arithmetic of the transforms that have
/// more than one candidate is written here from chapter 04 section 6.8, so that it does not depend on the decisions that the library made.
/// </summary>
internal static class SwatchSampling
{
    // Float arithmetic of the library and double arithmetic here differ by less; a component that near to n + 0.5 is a tie.
    private const double TieWidth = 2e-5;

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
            foreach ((CandidateSpace space, double[] color) in Candidates(swatch.Color))
            {
                foreach (CandidateTie tie in Enum.GetValues<CandidateTie>())
                {
                    errors.Add(new SwatchError(swatch, space, tie, sampled, (Quantize(color[0], tie), Quantize(color[1], tie), Quantize(color[2], tie))));
                }
            }
        }

        return errors;
    }

    /// <summary>Writes a line for each swatch and candidate.</summary>
    public static string ToCsv(IEnumerable<SwatchError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var csv = new StringBuilder("swatch,base,transforms,space,tie,sampled,resolved,red,green,blue\n");
        foreach (SwatchError error in errors)
        {
            string transforms = string.Join(' ', error.Swatch.Color.Transforms.Select(static t => t.HasValue ? string.Create(CultureInfo.InvariantCulture, $"{t.ElementName}={t.Value}") : t.ElementName));
            string color = error.Swatch.Color.Kind == ColorKind.Srgb ? Hex((error.Swatch.Color.Srgb.R, error.Swatch.Color.Srgb.G, error.Swatch.Color.Srgb.B)) : error.Swatch.Color.Kind.ToString();
            _ = csv.Append(CultureInfo.InvariantCulture, $"{error.Swatch.Name},{color},{transforms},{error.Space},{error.Tie},{Hex(error.Sampled)},{Hex(error.Resolved)},{error.Difference.R},{error.Difference.G},{error.Difference.B}\n");
        }

        return csv.ToString();
    }

    /// <summary>Lists the largest error and the number of swatches that are off by more than one, for every kind of transform and candidate.</summary>
    public static string Summary(IEnumerable<SwatchError> errors)
    {
        var summary = new StringBuilder("transform | space | tie | swatches | equal | off by more than 1 | largest error\n");
        foreach (IGrouping<(ColorTransformKind Kind, CandidateSpace Space, CandidateTie Tie), SwatchError> group in errors
            .Where(static error => error.Swatch.Color.Transforms.Count == 1)
            .GroupBy(static error => (error.Swatch.Color.Transforms[0].Kind, error.Space, error.Tie))
            .OrderBy(static group => group.Key))
        {
            _ = summary.Append(
                CultureInfo.InvariantCulture,
                $"{group.First().Swatch.Color.Transforms[0].ElementName} | {group.Key.Space} | {group.Key.Tie} | {group.Count()} | {group.Count(static e => e.Largest == 0)} | {group.Count(static e => e.Largest > 1)} | {group.Max(static e => e.Largest)}\n");
        }

        return summary.ToString();
    }

    private static string Hex((byte R, byte G, byte B) color)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{color.R:X2}{color.G:X2}{color.B:X2}");
    }

    private static byte Quantize(double component, CandidateTie tie)
    {
        double scaled = Math.Clamp(component, 0, 1) * 255;
        double floor = Math.Floor(scaled);
        if (Math.Abs(scaled - floor - 0.5) > TieWidth)
        {
            return (byte)Math.Round(scaled);
        }

        return tie switch
        {
            CandidateTie.Up => (byte)(floor + 1),
            CandidateTie.Down => (byte)floor,
            _ => (byte)(floor % 2 == 0 ? floor : floor + 1),
        };
    }

    private static IEnumerable<(CandidateSpace Space, double[] Color)> Candidates(ColorSpec color)
    {
        if (color.Kind == ColorKind.Srgb && color.Transforms is [{ } transform] && Step(transform) is { } step)
        {
            double[] encoded = [color.Srgb.R / 255.0, color.Srgb.G / 255.0, color.Srgb.B / 255.0];
            yield return (CandidateSpace.Linear, [.. step([.. encoded.Select(SrgbTransfer.Decode)]).Select(static c => SrgbTransfer.Encode(Math.Clamp(c, 0, 1)))]);
            yield return (CandidateSpace.Encoded, step(encoded));
            yield break;
        }

        ColorF resolved = ColorResolver.Resolve(color, EmptyColors.Instance);
        yield return (CandidateSpace.Fixed, [resolved.R, resolved.G, resolved.B]);
    }

    // The transforms whose space FR-CORE-176 leaves open.
    private static Func<double[], double[]>? Step(ColorTransform transform)
    {
        double v = transform.Value / 100_000.0;
        return transform.Kind switch
        {
            ColorTransformKind.Tint => c => [.. c.Select(x => 1 - ((1 - x) * v))],
            ColorTransformKind.Shade => c => [.. c.Select(x => x * v)],
            ColorTransformKind.Inverse => static c => [.. c.Select(static x => 1 - x)],
            ColorTransformKind.Gray => static c => [.. Enumerable.Repeat((0.2126 * c[0]) + (0.7152 * c[1]) + (0.0722 * c[2]), 3)],
            >= ColorTransformKind.Red and <= ColorTransformKind.BlueModulation => c =>
            {
                int index = transform.Kind - ColorTransformKind.Red;
                double[] result = [.. c];
                result[index / 3] = (index % 3) switch { 0 => v, 1 => c[index / 3] + v, _ => c[index / 3] * v };
                return result;
            }
            ,
            _ => null,
        };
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
