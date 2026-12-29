// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Charts.Effective;

/// <summary>
/// The effective colors, lines and fonts of charts without formatting of their own, compared with what PowerPoint for macOS drew (T16.16.06, <c>corpus/charts/calibration/README.md</c>). The manifest says where to
/// look at the pictures; the places come from the layout that the charts declare, not from a renderer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class ChartCalibrationTests
{
    private const string Feature = "chart-calibration";
    private const int PixelsPerPoint = 2;

    /// <summary>What spec 16 section 6.2 allows, in steps of 255 for each channel.</summary>
    private const int ColorTolerance = 2;

    /// <summary>What a width that is read from pixels can be wrong by, in points (docs/notes/chart-observations.md).</summary>
    private const double WidthTolerance = 0.25;

    // Region maps have to ask a server for their shapes, and are not opened in PowerPoint by a script.
    private static readonly ChartVariant[] s_extended =
        [ChartVariant.Treemap, ChartVariant.Sunburst, ChartVariant.Histogram, ChartVariant.Pareto, ChartVariant.BoxAndWhisker, ChartVariant.Waterfall, ChartVariant.Funnel];

    public TestContext TestContext { get; set; } = null!;

    private static string Folder => Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus", "charts", "calibration");

    [TestMethod]
    [Requirement("TR-CHM-008")]
    [Requirement("TR-CHM-009")]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("manifest.json", 1200)]
    [DataRow("extended.json", 30)]
    public void Colors_AreThoseOfThePictures(string manifest, int least)
    {
        List<string> misses = [];
        int count = 0;
        foreach ((JsonElement item, Chart chart, RasterImage picture, string background) in Cases(manifest, "samples"))
        {
            EffectiveChart effective = chart.GetEffective();
            foreach (JsonElement sample in item.GetProperty("samples").EnumerateArray())
            {
                count++;
                (int x, int y) = ((int)(sample.GetProperty("x").GetDouble() * PixelsPerPoint), (int)(sample.GetProperty("y").GetDouble() * PixelsPerPoint));
                string element = sample.GetProperty("element").GetString()!;
                bool isLine = sample.GetProperty("what").GetString() == "line";
                EffectiveShapeFormat format = Format(chart, effective, element, sample);
                string[] expected = [.. Colors(effective, format, element, isLine, background)];
                string actual = Pixel(picture, x, y);
                string name = $"{item.GetProperty("id").GetString()} {sample}";
                if (sample.TryGetProperty("macOS", out JsonElement mac))
                {
                    // PowerPoint for Windows was measured, and has the color of PowerSharp; the picture has to show exactly the known other color.
                    if (!IsNear(mac.GetString()!, actual) || expected.Any(color => IsNear(color, actual)))
                    {
                        misses.Add($"{name}: {string.Join(" or ", expected)} is no longer different from the picture, which has {actual}");
                    }
                }
                else if (!expected.Any(color => IsNear(color, actual)))
                {
                    misses.Add($"{name}: {string.Join(" or ", expected)}, and the picture has {actual}");
                }
                else if (sample.TryGetProperty("width", out _) && Math.Abs(Thickness(picture, x, y) - format.Line.Width.Value.ToPoints()) is > WidthTolerance)
                {
                    misses.Add($"{name}: {format.Line.Width.Value.ToPoints()} pt wide, and in the picture {Thickness(picture, x, y)} pt");
                }
            }
        }

        TestContext.WriteLine($"{count - misses.Count} of {count}\n{string.Join('\n', misses)}");
        Assert.IsGreaterThanOrEqualTo(least, count);
        Assert.IsEmpty(misses, string.Join('\n', misses.Take(40)));
    }

    [TestMethod]
    [Requirement("TR-CHM-010")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Fonts_AreThoseOfTheFile()
    {
        List<string> misses = [];
        int count = 0;
        foreach ((JsonElement item, Chart chart, _, _) in Cases("manifest.json", "texts"))
        {
            EffectiveChart effective = chart.GetEffective();
            foreach (JsonElement text in item.GetProperty("texts").EnumerateArray())
            {
                count++;
                EffectiveRunProperties run = Run(chart, text.GetProperty("element").GetString()!);

                // PowerPoint for macOS draws text of charts in whole points: 8.4 pt as 8 pt and 14.4 pt as 14 pt.
                double size = Math.Round(run.Size.ToPoints(), MidpointRounding.AwayFromZero);
                string actual = string.Create(CultureInfo.InvariantCulture, $"{run.Latin.Typeface}{(run.Bold ? " bold" : string.Empty)} {size} {Hex(effective, run.Fill)}");
                string font = text.GetProperty("font").GetString()!;
                string expected = string.Create(CultureInfo.InvariantCulture, $"{(font.StartsWith("Arial", StringComparison.Ordinal) ? "Arial" : font)}{(text.GetProperty("bold").GetBoolean() ? " bold" : string.Empty)} {text.GetProperty("size").GetDouble()} {text.GetProperty("color").GetString()}");
                if (actual != expected)
                {
                    misses.Add($"{item.GetProperty("id").GetString()} {text.GetProperty("element").GetString()}: {actual}, not {expected}");
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(70, count);
        Assert.IsEmpty(misses, string.Join('\n', misses));
    }

    // The deck calibration-extended.pptx of the corpus is what this test writes.
    [TestMethod]
    [Requirement("TR-CHM-009")]
    public void TheDeckOfExtendedCharts_CanBeMade()
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        foreach (ChartVariant type in s_extended)
        {
            presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes
                .AddChart(type, new Rect2D(Length.FromPoints(60), Length.FromPoints(40), Length.FromPoints(840), Length.FromPoints(460)));
        }

        byte[] content = ChartScenarios.Save(presentation);

        using var again = Presentation.Load(content);
        Assert.HasCount(s_extended.Length, again.Slides);
        PowerPointDecks.Write("charts", "calibration-extended.pptx", content);
    }

    private static IEnumerable<(JsonElement Item, Chart Chart, RasterImage Picture, string Background)> Cases(string manifest, string property)
    {
        using var cases = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, manifest)));
        using var decks = new ZipArchive(new MemoryStream(Content(Feature)), ZipArchiveMode.Read);
        using var pictures = new ZipArchive(new MemoryStream(Content(Feature + "-reference")), ZipArchiveMode.Read);
        string background = cases.RootElement.GetProperty("background").GetString()!;
        foreach (IGrouping<string, JsonElement> deck in cases.RootElement.GetProperty("cases").EnumerateArray().Where(item => item.TryGetProperty(property, out _)).GroupBy(static item => item.GetProperty("deck").GetString()!))
        {
            using var presentation = Presentation.Load(Read(decks, deck.Key + ".pptx"));
            foreach (JsonElement item in deck)
            {
                int slide = item.GetProperty("slide").GetInt32();
                using var picture = RasterImage.Decode(Read(pictures, $"{deck.Key}/slide-{slide:00}.png"), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
                yield return (item, presentation.Slides[slide - 1].Shapes.Shapes.OfType<ChartShape>().Single().Chart, picture, background);
            }
        }
    }

    private static byte[] Content(string feature)
    {
        CorpusFile? file = CorpusApi.Query("feature:" + feature).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus cache has no file with the tag feature:{feature}; fetch it from the corpus store.");
        }

        return file!.ReadAllBytes();
    }

    private static byte[] Read(ZipArchive archive, string name)
    {
        using var content = new MemoryStream();
        using Stream entry = (archive.GetEntry(name) ?? throw new AssertFailedException($"The archive has no {name}.")).Open();
        entry.CopyTo(content);
        return content.ToArray();
    }

    private static EffectiveShapeFormat Format(Chart chart, EffectiveChart effective, string element, JsonElement sample)
    {
        int index = sample.TryGetProperty("series", out JsonElement own) ? own.GetInt32() : 0;
        var lines = chart.PlotArea.Groups[0] as LineChartGroup;
        return element switch
        {
            "chartArea" => effective.ChartArea,
            "plotArea" => effective.PlotArea,
            "valueAxis" => Axis(AxisKind.Value).Format,
            "categoryAxis" => effective.Axes.First(static axis => axis.Kind != AxisKind.Value).Format,
            "majorGridlines" => Axis(AxisKind.Value).MajorGridlines!,
            "minorGridlines" => Axis(AxisKind.Value).MinorGridlines!,
            "marker" => effective.Series[index].Marker!.Format,
            "upBars" => lines!.UpDownBars!.UpBars!.GetEffective(),
            "downBars" => lines!.UpDownBars!.DownBars!.GetEffective(),
            "dropLines" => lines!.DropLines!.Format.GetEffective(),
            "highLowLines" => lines!.HighLowLines!.Format.GetEffective(),
            "trendline" => chart.Series[index].Trendlines[0].Format.GetEffective(),
            "errorBars" => chart.Series[index].ErrorBars[0].Format.GetEffective(),
            "series" => sample.TryGetProperty("point", out JsonElement point) ? effective.Series[index].GetPoint(point.GetInt32()).Format : effective.Series[index].Format,
            _ => throw new InvalidDataException(element),
        };

        EffectiveChartAxis Axis(AxisKind kind)
        {
            return effective.Axes.First(axis => axis.Kind == kind);
        }
    }

    // Where nothing is drawn, the picture shows what is behind.
    private static IEnumerable<string> Colors(EffectiveChart effective, EffectiveShapeFormat format, string element, bool isLine, string background)
    {
        Fill fill = isLine ? format.Line.IsVisible ? format.Line.Fill.Value : Fill.None : format.Fill.Value;
        if (fill is not NoFill)
        {
            return [Hex(effective, fill)];
        }

        return element switch
        {
            "chartArea" when !isLine => [background],
            "chartArea" => [background, .. Colors(effective, effective.ChartArea, element, isLine: false, background)],
            "series" => ["no fill"],
            _ => Colors(effective, effective.ChartArea, "chartArea", isLine: false, background),
        };
    }

    private static EffectiveRunProperties Run(Chart chart, string element)
    {
        ChartAxis value = chart.PlotArea.Axes.First(static axis => axis.Kind == AxisKind.Value);
        ChartAxis category = chart.PlotArea.Axes.First(static axis => axis.Kind != AxisKind.Value);
        return element switch
        {
            "title" => chart.Title!.TextFormat.GetEffective(),
            "categoryAxisTitle" => category.Title!.TextFormat.GetEffective(),
            "valueAxisTitle" => value.Title!.TextFormat.GetEffective(),
            "categoryAxis" => category.TextFormat.GetEffective(),
            "valueAxis" => value.TextFormat.GetEffective(),
            "legend" => chart.Legend!.TextFormat.GetEffective(),
            "dataLabels" => chart.Series[0].DataLabels!.TextFormat.GetEffective(),
            "dataTable" => chart.PlotArea.DataTable!.TextFormat.GetEffective(),
            _ => throw new InvalidDataException(element),
        };
    }

    private static string Hex(EffectiveChart effective, Fill fill)
    {
        if (fill is not SolidFill solid)
        {
            return fill.GetType().Name;
        }

        var color = Quantization.ToRgb24(effective.Theme!.Resolve(solid.Color));
        return Hex(color.R, color.G, color.B);
    }

    private static string Hex(byte red, byte green, byte blue)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{red:X2}{green:X2}{blue:X2}");
    }

    private static string Pixel(RasterImage picture, int x, int y)
    {
        ReadOnlySpan<byte> pixel = picture.GetRowSpan(y).Slice(4 * x, 4);
        return Hex(pixel[0], pixel[1], pixel[2]);
    }

    private static bool IsNear(string expected, string actual)
    {
        return expected.Length == 6 && int.TryParse(expected, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int left) && int.TryParse(actual, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int right)
            && Math.Abs((left >> 16) - (right >> 16)) <= ColorTolerance && Math.Abs(((left >> 8) & 255) - ((right >> 8) & 255)) <= ColorTolerance && Math.Abs((left & 255) - (right & 255)) <= ColorTolerance;
    }

    // The height of a lying line: each pixel counts by the share of the line in it, between the color of the line and that of what is behind.
    private static double Thickness(RasterImage picture, int x, int y)
    {
        const int Reach = 40;
        ReadOnlySpan<byte> line = picture.GetRowSpan(y).Slice(4 * x, 3);
        ReadOnlySpan<byte> behind = picture.GetRowSpan(y - Reach).Slice(4 * x, 3);
        int channel = Enumerable.Range(0, 3).MaxBy(i => Math.Abs(picture.GetRowSpan(y)[(4 * x) + i] - picture.GetRowSpan(y - Reach)[(4 * x) + i]));
        double sum = 0;
        for (int row = y - Reach; row <= y + Reach; row++)
        {
            sum += (double)(picture.GetRowSpan(row)[(4 * x) + channel] - behind[channel]) / (line[channel] - behind[channel]);
        }

        return sum / PixelsPerPoint;
    }
}
