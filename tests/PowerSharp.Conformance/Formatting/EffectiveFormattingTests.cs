// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Formatting;

/// <summary>
/// The effective fills, lines, effects and backgrounds of shapes that take them from every level of the chain, compared with what PowerPoint for macOS drew (T10.22.04,
/// <c>corpus/formatting/inheritance/README.md</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-FMT-002")]
[Requirement("TR-FMT-011")]
public sealed class EffectiveFormattingTests
{
    // Steps of 255 for each channel: the PDF file holds colors as decimal numbers.
    private const int ColorTolerance = 1;

    private const double WidthTolerance = 0.02;

    private static readonly Dictionary<PresetLineDash, double> s_dashes = new()
    {
        [PresetLineDash.SystemDot] = 1,
        [PresetLineDash.SystemDash] = 3,
        [PresetLineDash.Dash] = 4,
        [PresetLineDash.LargeDash] = 8,
    };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    [DataRow("inheritance-shapes", 150)]
    [DataRow("inheritance-grounds", 60)]
    public void EffectiveValues_AreWhatPowerPointDraws(string deck, int least)
    {
        CorpusFile? file = CorpusApi.Query("feature:" + deck).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus cache has no file with the tag feature:{deck}; fetch it from the corpus store.");
        }

        using var presentation = Presentation.Load(file!.ReadAllBytes());
        using var cases = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus", "formatting", "inheritance", "cases.json")));
        List<string> misses = [];
        int count = 0;
        foreach (JsonElement item in cases.RootElement.GetProperty("cases").EnumerateArray().Where(item => item.GetProperty("deck").GetString() == deck))
        {
            count++;
            Slide slide = presentation.Slides[item.GetProperty("slide").GetInt32() - 1];
            string expected = Expected(item);
            string actual = item.TryGetProperty("shape", out JsonElement name)
                ? Describe(slide, slide.Shapes.Descendants().Single(shape => shape.Name == name.GetString()), item)
                : Hex(slide, slide.GetEffectiveBackground().Fill.Value);
            if (!IsSame(expected, actual))
            {
                misses.Add($"{item.GetProperty("id").GetString()}: {actual}, and PowerPoint draws {expected}");
            }
        }

        TestContext.WriteLine($"{count - misses.Count} of {count}\n{string.Join('\n', misses)}");
        Assert.IsGreaterThanOrEqualTo(least, count);
        Assert.IsEmpty(misses, string.Join('\n', misses));
    }

    private static string Expected(JsonElement item)
    {
        if (!item.TryGetProperty("shape", out _))
        {
            return item.GetProperty("fill").GetString()!;
        }

        JsonElement line = item.GetProperty("line");
        string text = "no line";
        if (line.ValueKind != JsonValueKind.Null)
        {
            // PowerPoint fits the dashes into each side, so the preset is the one with the nearest length.
            double dash = line.GetProperty("dash").GetDouble();
            double preset = dash == 0 ? 0 : s_dashes.Values.MinBy(value => Math.Abs(value - dash));
            text = string.Create(CultureInfo.InvariantCulture, $"{line.GetProperty("width").GetDouble():0.##} {line.GetProperty("color").GetString()} {preset} {line.GetProperty("cap").GetString() ?? "-"} {line.GetProperty("join").GetString() ?? "-"}");
        }

        return $"{item.GetProperty("fill").GetString()} | {text} | {item.GetProperty("right").GetString()} {item.GetProperty("below").GetString()}";
    }

    // The same words for the effective values: a shape without a fill shows what is behind it, and a shadow lies beside the shape in its direction when the shape has a fill.
    private static string Describe(Slide slide, Shape shape, JsonElement item)
    {
        EffectiveShapeFormat format = shape.GetEffectiveFormat();
        string ground = Hex(slide, slide.GetEffectiveBackground().Fill.Value);
        bool isFilled = format.Fill.Value is not NoFill;
        string fill = isFilled ? Hex(slide, format.Fill.Value) : item.GetProperty("id").GetString()!.StartsWith("shape with the background", StringComparison.Ordinal) ? "000080" : ground;
        EffectiveLine own = format.Line;
        string line = !own.IsVisible
            ? "no line"
            : string.Create(CultureInfo.InvariantCulture, $"{own.Width.Value.ToPoints():0.##} {Hex(slide, own.Fill.Value)} {Dash(own.Dash.Value)} {(Dash(own.Dash.Value) == 0 ? "-" : Cap(own.Cap.Value))} {(Dash(own.Dash.Value) == 0 ? Join(own.Join.Value) : "-")}");
        (string right, string below) = (ground, ground);
        if (isFilled && format.Effects.Value is EffectList { OuterShadow: { } shadow })
        {
            string color = Hex(slide, new SolidFill(shadow.Color));
            _ = shadow.Direction == default ? right = color : below = color;
        }

        return $"{fill} | {line} | {right} {below}";
    }

    // The length of a dash in line widths, 0 for a solid line.
    private static double Dash(LineDash dash)
    {
        return dash is PresetDash { Value: var preset } ? s_dashes.GetValueOrDefault(preset) : -1;
    }

    private static string Cap(LineCap cap)
    {
        return cap switch { LineCap.Round => "round", _ => "butt" };
    }

    private static string Join(LineJoin join)
    {
        return join switch { RoundJoin => "round", BevelJoin => "bevel", _ => "miter" };
    }

    private static string Hex(Slide slide, Fill fill)
    {
        // A page without a fill is white.
        if (fill is NoFill)
        {
            return "FFFFFF";
        }

        if (fill is not SolidFill solid)
        {
            return fill.GetType().Name;
        }

        var color = Quantization.ToRgb24(slide.GetEffectiveTheme().Resolve(solid.Color));
        return string.Create(CultureInfo.InvariantCulture, $"{color.R:X2}{color.G:X2}{color.B:X2}");
    }

    private static bool IsSame(string expected, string actual)
    {
        string[] left = expected.Split(' ');
        string[] right = actual.Split(' ');
        return left.Length == right.Length && left.Zip(right).All(static pair => pair.First == pair.Second || IsNear(pair.First, pair.Second)
            || (double.TryParse(pair.First, NumberStyles.Float, CultureInfo.InvariantCulture, out double a) && double.TryParse(pair.Second, NumberStyles.Float, CultureInfo.InvariantCulture, out double b)
                && pair.First.Length < 6 && Math.Abs(a - b) <= WidthTolerance));
    }

    private static bool IsNear(string left, string right)
    {
        return left.Length == 6 && right.Length == 6 && int.TryParse(left, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int a) && int.TryParse(right, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int b)
            && Math.Abs((a >> 16) - (b >> 16)) <= ColorTolerance && Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= ColorTolerance && Math.Abs((a & 255) - (b & 255)) <= ColorTolerance;
    }
}
