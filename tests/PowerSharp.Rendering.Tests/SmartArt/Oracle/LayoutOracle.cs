// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>A shape of a drawing as the oracle compares it. Lengths are EMU, angles degrees and font sizes points.</summary>
/// <param name="Name">What the report calls it.</param>
/// <param name="Geometry">The token of its preset.</param>
/// <param name="FirstSize">The size of its first text of the first level, or <see langword="null"/>.</param>
/// <param name="BulletSize">The size of its first bulleted text, or <see langword="null"/>.</param>
/// <param name="Fill">The color of a solid fill, or <see langword="null"/> when the drawing does not say it.</param>
internal sealed record OracleShape(
    string Name, string Geometry, double X, double Y, double Width, double Height, double Rotation = 0, double? FirstSize = null, double? BulletSize = null, Rgb24? Fill = null)
{
    /// <summary>Gets the adjustments of a preset, or <see langword="null"/> when the drawing does not say them.</summary>
    public double[]? Adjustments { get; init; }

    /// <summary>Gets the path of a geometry of its own, or <see langword="null"/>: M, L and A with their numbers.</summary>
    public string? Path { get; init; }

    /// <summary>Gets the ends of the line with an arrowhead: head, tail or both.</summary>
    public string? Ends { get; init; }

    /// <summary>Gets the left, top, right and bottom edge of the room that the margins leave the text, or <see langword="null"/> without text.</summary>
    public double[]? TextRoom { get; init; }

    /// <summary>Gets the rotation of the text box.</summary>
    public double TextRotation { get; init; }
}

/// <summary>
/// Compares a diagram that PowerSharp laid out with the drawing that PowerPoint saved for it, within the tolerances of TR-SMA-005: the same number of shapes
/// and the same presets, bounds within 1.5 % of the larger dimension of the frame, rotations within 0.5°, the room of the text like the bounds, font sizes within 1 pt and colors within ΔE2000 1.
/// </summary>
internal static class LayoutOracle
{
    public const double BoundsTolerance = 0.015;
    public const double RotationTolerance = 0.5;
    public const double FontTolerance = 1;
    public const double ColorTolerance = 1;

    private static readonly string[] s_edges = ["left", "top", "right", "bottom"];

    /// <summary>Compares two drawings whose shapes are in z-order.</summary>
    /// <param name="expected">The shapes of PowerPoint.</param>
    /// <param name="actual">The shapes of PowerSharp.</param>
    /// <param name="frameSize">The larger dimension of the frame.</param>
    /// <param name="fonts">Whether to compare the font sizes, which needs the fonts of the original.</param>
    public static OracleReport Compare(IReadOnlyList<OracleShape> expected, IReadOnlyList<OracleShape> actual, double frameSize, bool fonts = true)
    {
        var report = new OracleReport(frameSize);
        if (expected.Count != actual.Count)
        {
            report.Add(null, "shape count", expected.Count, actual.Count);
        }

        for (int i = 0; i < Math.Min(expected.Count, actual.Count); i++)
        {
            (OracleShape one, OracleShape other) = (expected[i], actual[i]);
            string name = string.Create(CultureInfo.InvariantCulture, $"shape {i + 1} ({one.Name})");
            if (one.Geometry != other.Geometry)
            {
                report.Add(name, "geometry", one.Geometry, other.Geometry);
            }

            report.CheckBounds(name, "left", one.X, other.X);
            report.CheckBounds(name, "top", one.Y, other.Y);
            report.CheckBounds(name, "right", one.X + one.Width, other.X + other.Width);
            report.CheckBounds(name, "bottom", one.Y + one.Height, other.Y + other.Height);
            double turn = Math.Abs(one.Rotation - other.Rotation) % 360;
            if (Math.Min(turn, 360 - turn) > RotationTolerance)
            {
                report.Add(name, "rotation", one.Rotation, other.Rotation);
            }

            if (fonts)
            {
                report.CheckFont(name, "font size", one.FirstSize, other.FirstSize);
                report.CheckFont(name, "font size of bullets", one.BulletSize, other.BulletSize);
            }

            if (one.TextRoom is { } room && other.TextRoom is { } textRoom)
            {
                CheckText(report, name, one, other, room, textRoom);
            }

            if (one.Adjustments is { } adjustments)
            {
                CheckNumbers(report, name, "adjustment", adjustments, other.Adjustments ?? [], one.Geometry, frameSize);
            }

            if (one.Path is { } path)
            {
                if (Letters(path) != Letters(other.Path ?? string.Empty) || (one.Ends ?? string.Empty) != other.Ends)
                {
                    report.Add(name, "path", path + " " + one.Ends, other.Path + " " + other.Ends);
                }
                else
                {
                    CheckNumbers(report, name, "path", Numbers(path), Numbers(other.Path!), path.Contains('A', StringComparison.Ordinal) ? "arc" : "custom", frameSize);
                }
            }

            if (one.Fill is { } fill && other.Fill is { } color && ColorMetrics.DeltaE2000(fill, color) > ColorTolerance)
            {
                report.Add(name, "fill", fill, color);
            }
        }

        return report;
    }

    /// <summary>Reads the shapes of a case of corpus/smartart/oracle.</summary>
    public static OracleShape[] Read(JsonElement test)
    {
        return [.. test.GetProperty("shapes").EnumerateArray().Select(static shape =>
        {
            double[] box = [.. shape.GetProperty("box").EnumerateArray().Select(static value => value.GetDouble())];
            (double? first, double? bullet) = (null, null);
            if (shape.TryGetProperty("paragraphs", out JsonElement paragraphs))
            {
                foreach (JsonElement paragraph in paragraphs.EnumerateArray().Where(static paragraph => paragraph.GetProperty("text").GetString()!.Length > 0))
                {
                    double size = paragraph.GetProperty("size").GetDouble() / 100;
                    if (paragraph.GetProperty("bullet").GetString() == "none")
                    {
                        first ??= size;
                    }
                    else
                    {
                        bullet ??= size;
                    }
                }
            }

            return new OracleShape(
                shape.GetProperty("label").GetString()!, shape.GetProperty("geometry").GetString()!, box[0], box[1], box[2], box[3], shape.GetProperty("rotation").GetDouble() / 60000, first, bullet)
            {
                TextRoom = GetTextRoom(shape),
                TextRotation = shape.TryGetProperty("textRotation", out JsonElement turn) ? turn.GetDouble() / 60000 : 0,
            };
        })];
    }

    /// <summary>Reads the shapes that the engine made.</summary>
    public static OracleShape[] Read(IReadOnlyList<OutputShape> shapes)
    {
        return [.. shapes.Select(static shape => new OracleShape(
            shape.Item.Name,
            shape.Geometry is PresetGeometry preset ? PresetShapeTokens.ToToken(preset.Preset) : "custom",
            shape.Bounds.X.Emu,
            shape.Bounds.Y.Emu,
            shape.Bounds.Width.Emu,
            shape.Bounds.Height.Emu,
            shape.Rotation.Degrees,
            IsFitted(shape) && shape.Text.Any(static text => !text.HasBullet && text.Source.Inlines.Count > 0) ? shape.PrimaryPt : null,
            IsFitted(shape) && shape.Text.Any(static text => text.HasBullet && text.Source.Inlines.Count > 0) ? shape.SecondaryPt : null)
        {
            Adjustments = shape.Geometry is PresetGeometry adjusted ? [.. adjusted.DescribeAdjustments().Select(static adjustment => (double)adjustment.Value)] : null,
            Path = shape.Geometry is CustomGeometry custom ? Describe(custom) : null,
            Ends = (shape.Arrowheads.Begin ? "head" : string.Empty) + (shape.Arrowheads.End ? "tail" : string.Empty),
            TextRoom = shape.TextFrame is { } frame ? GetTextRoom(frame) : null,
            TextRotation = shape.TextFrame?.Rotation.Degrees ?? 0,
        })];
    }

    private static void CheckText(OracleReport report, string name, OracleShape expected, OracleShape actual, double[] room, double[] actualRoom)
    {
        foreach ((int i, string edge) in s_edges.Index())
        {
            report.CheckBounds(name, "text " + edge, room[i], actualRoom[i]);
        }

        double turn = Math.Abs(expected.TextRotation - actual.TextRotation) % 360;
        if (Math.Min(turn, 360 - turn) > RotationTolerance)
        {
            report.Add(name, "text rotation", expected.TextRotation, actual.TextRotation);
        }
    }

    private static double[]? GetTextRoom(JsonElement shape)
    {
        // Without characters the margins follow a font size that nothing shows (docs/smartart/engine-notes.md).
        if (!shape.TryGetProperty("textBox", out JsonElement value) || !shape.TryGetProperty("body", out JsonElement body)
            || shape.GetProperty("paragraphs").EnumerateArray().All(static paragraph => paragraph.GetProperty("text").GetString()!.Length == 0))
        {
            return null;
        }

        double[] box = [.. value.EnumerateArray().Select(static part => part.GetDouble())];
        return [box[0] + Inset("lIns"), box[1] + Inset("tIns"), box[0] + box[2] - Inset("rIns"), box[1] + box[3] - Inset("bIns")];

        double Inset(string side)
        {
            return double.Parse(body.GetProperty(side).GetString()!, CultureInfo.InvariantCulture);
        }
    }

    private static double[] GetTextRoom(ShownTextFrame frame)
    {
        const double EmuPerPoint = 12700;
        return
        [
            frame.Bounds.X.Emu + (frame.Margins.Left * EmuPerPoint),
            frame.Bounds.Y.Emu + (frame.Margins.Top * EmuPerPoint),
            frame.Bounds.X.Emu + frame.Bounds.Width.Emu - (frame.Margins.Right * EmuPerPoint),
            frame.Bounds.Y.Emu + frame.Bounds.Height.Emu - (frame.Margins.Bottom * EmuPerPoint),
        ];
    }

    // Whether the sizes are those that the text algorithm found, for the shape or for the hidden item whose text it shows.
    private static bool IsFitted(OutputShape shape)
    {
        return shape.Block.PrimaryPt > 0 || shape.TextItem is not null;
    }

    private static string Describe(CustomGeometry geometry)
    {
        return string.Join(' ', geometry.Paths.Single().Commands.Select(static command => command switch
        {
            MoveToCommand move => FormattableString.Invariant($"M{move.Point.X.Literal},{move.Point.Y.Literal}"),
            LineToCommand line => FormattableString.Invariant($"L{line.Point.X.Literal},{line.Point.Y.Literal}"),
            ArcToCommand arc => FormattableString.Invariant($"A{arc.WidthRadius.Literal},{arc.HeightRadius.Literal},{arc.StartAngle.Literal},{arc.SwingAngle.Literal}"),
            _ => "?",
        }));
    }

    private static string Letters(string path)
    {
        return string.Concat(path.Where(char.IsAsciiLetterUpper));
    }

    private static double[] Numbers(string path)
    {
        return [.. path.Split(['M', 'L', 'A', ' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(static number => double.Parse(number, CultureInfo.InvariantCulture))];
    }

    // Angles are 1/60000 of a degree, also when they are adjustments; other adjustments are 1/100000.
    private static void CheckNumbers(OracleReport report, string name, string what, double[] expected, double[] actual, string geometry, double frameSize)
    {
        for (int i = 0; i < Math.Max(expected.Length, actual.Length); i++)
        {
            bool isAngle = geometry switch
            {
                "arc" => i >= expected.Length - 2,
                "blockArc" => i < 2,
                "circularArrow" or "leftCircularArrow" or "leftRightCircularArrow" => i is 1 or 2 or 3,
                _ => false,
            };
            double tolerance = isAngle ? RotationTolerance * 60_000 : what == "path" ? BoundsTolerance * frameSize : 1000;
            double difference = i < expected.Length && i < actual.Length ? Math.Abs(expected[i] - actual[i]) : double.PositiveInfinity;
            if (isAngle)
            {
                difference = Math.Min(difference, Math.Abs(360 * 60_000 - difference));
            }

            if (!(difference <= tolerance))
            {
                report.Add(name, FormattableString.Invariant($"{what} {i + 1}"), i < expected.Length ? expected[i] : null, i < actual.Length ? actual[i] : null);
            }
        }
    }
}
