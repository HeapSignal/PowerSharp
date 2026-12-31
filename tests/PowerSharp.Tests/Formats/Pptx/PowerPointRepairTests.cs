// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>Content that the model allows and that PowerPoint repairs or refuses when it is written as it is. Each rule was measured in PowerPoint 16.118.1 for macOS or is one of the schema.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PowerPointRepairTests
{
    private const string Forbidden = "\u0001\uFFFE\uD83D";
    private static readonly XNamespace s_chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    private static Rect2D Bounds => new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));

    [TestMethod]
    [Requirement("SR-DOM-061")]
    public void TimesOfTheFile_BeforeTheYear1601_AreLeftOut()
    {
        using var deck = Presentation.Create();
        deck.Properties.Core.Created = default(DateTimeOffset);
        deck.Properties.Core.Modified = new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.FromHours(1));
        deck.Properties.Core.LastPrinted = new DateTimeOffset(1601, 1, 2, 0, 0, 0, TimeSpan.Zero);

        string core = Read(Save(deck), "docProps/core.xml");

        Assert.DoesNotContain("0001-", core);
        Assert.DoesNotContain("1600-", core);
        Assert.Contains("1601-01-02T00:00:00Z", core);
    }

    [TestMethod]
    [Requirement("SR-DOM-061")]
    public void CustomTimes_BeforeTheYear1601_AreText()
    {
        using var deck = Presentation.Create();
        _ = deck.Properties.Custom.Set("Old", PropertyValue.From(new DateTimeOffset(1582, 10, 15, 0, 0, 0, TimeSpan.Zero)));
        _ = deck.Properties.Custom.Set("New", PropertyValue.From(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        string custom = Read(Save(deck), "docProps/custom.xml");

        Assert.Contains("<vt:lpwstr>1582-10-15T00:00:00Z</vt:lpwstr>", custom);
        Assert.Contains("<vt:filetime>2026-01-01T00:00:00Z</vt:filetime>", custom);
    }

    [TestMethod]
    [Requirement("FR-CHM-032")]
    [DataRow(ChartVariant.ClusteredColumn)]
    [DataRow(ChartVariant.Pie)]
    [DataRow(ChartVariant.ScatterWithMarkers)]
    [DataRow(ChartVariant.HighLowClose)]
    [DataRow(ChartVariant.Surface3D)]
    public void Chart_WithoutItsLastSeries_IsSaved_AndTakesANewOne(ChartVariant type)
    {
        using var deck = Presentation.Create();
        Chart chart = AddChart(deck, type);
        for (int i = chart.Series.Count; i > 0; i--)
        {
            chart.Data.RemoveSeries(chart.Series[0]);
        }

        using var loaded = Presentation.Load(Save(deck));
        Chart empty = GetChart(loaded);
        Assert.IsEmpty(empty.Series);
        _ = empty.Data.AddSeries("New", [1, 2, 3]);
        Assert.HasCount(1, empty.Series);
        using var again = Presentation.Load(Save(loaded));
        Assert.HasCount(1, GetChart(again).Series);
    }

    [TestMethod]
    [Requirement("SR-CHM-025")]
    [DataRow(1, "lineChart")]
    [DataRow(2, "lineChart")]
    [DataRow(3, "stockChart")]
    [DataRow(4, "stockChart")]
    [DataRow(5, "lineChart")]
    public void StockChart_HasThreeOrFourSeries_AndIsALineChartOtherwise(int count, string element)
    {
        using var deck = Presentation.Create();
        Chart chart = AddChart(deck, ChartVariant.HighLowClose);
        for (int i = chart.Series.Count; i > count; i--)
        {
            chart.Data.RemoveSeries(chart.Series[0]);
        }

        for (int i = chart.Series.Count; i < count; i++)
        {
            _ = chart.Data.AddSeries("Added", [1, 2, 3]);
        }

        XElement plot = XDocument.Parse(Read(Save(deck), "ppt/charts/chart1.xml")).Descendants(s_chart + "plotArea").Single();

        XElement group = plot.Elements().Single(static child => child.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal));
        Assert.AreEqual(element, group.Name.LocalName);
        Assert.HasCount(count, group.Elements(s_chart + "ser"));
        Assert.HasCount(1, group.Elements(s_chart + "hiLowLines"));
        Assert.HasCount(element == "lineChart" ? 1 : 0, group.Elements(s_chart + "grouping"));
    }

    [TestMethod]
    [Requirement("FR-DOM-170")]
    public void CharactersThatXmlForbids_InNamesOfFontsAndSounds_AreReplaced()
    {
        using var deck = Presentation.Create();
        deck.Masters[0].Theme.Fonts.Major.Latin = new ThemeFont(Forbidden);
        Slide slide = deck.Slides.Add(deck.Layouts.First());
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds);
        byte[] wave = [.. "RIFF"u8, 38, 0, 0, 0, .. "WAVEfmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, 64, 31, 0, 0, 64, 31, 0, 0, 1, 0, 8, 0, .. "data"u8, 2, 0, 0, 0, 128, 128];
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick, new EffectOptions { Sound = new StartEffectSound(deck.Media.Add(wave, "audio/wav").Data, Forbidden) });

        byte[] content = Save(deck);

        Assert.Contains("\uFFFD\uFFFD\uFFFD", Read(content, "ppt/theme/theme1.xml"));
        Assert.Contains("name=\"\uFFFD\uFFFD\uFFFD\"", Read(content, "ppt/slides/slide1.xml"));
    }

    [TestMethod]
    [Requirement("SR-SHP-059")]
    public void PathCoordinates_StayInThirtyTwoBits_AndKeepTheForm()
    {
        using var deck = Presentation.Create();
        VectorShape shape = deck.Slides.Add(deck.Layouts.First()).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds);
        const long Large = 12_884_901_882; // Six times the largest number of 32 bits.
        shape.Geometry = new CustomGeometry([], [], [], [], null, [
            new OutlinePath(Large, Large / 2, PathFillMode.Normal, true, true, [new MoveToCommand(Point(0, 0)), new LineToCommand(Point(Large, 600)), new ArcToCommand(GeometryValue.Of(Large / 3), GeometryValue.Of(6), GeometryValue.Of(0), GeometryValue.Of(5_400_000)), new CloseCommand()]),
            new OutlinePath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(Point(-Large, 7)), new LineToCommand(Point(Large, 600))]),
            new OutlinePath(int.MaxValue, 5, PathFillMode.Normal, true, true, [new MoveToCommand(Point(int.MaxValue, 5))]),
        ]);

        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        XElement[] paths = [.. XDocument.Parse(Read(Save(deck), "ppt/slides/slide1.xml")).Descendants(a + "path")];

        CollectionAssert.AreEqual(new[] { "2147483647,1073741824", "0,0", "2147483647,5" }, paths.Select(static path => ((string?)path.Attribute("w") ?? "0") + "," + ((string?)path.Attribute("h") ?? "0")).ToArray());
        CollectionAssert.AreEqual(new[] { "0,0", "2147483647,100" }, Points(paths[0]));
        Assert.AreEqual("715827882,1,0,5400000", string.Join(',', paths[0].Descendants(a + "arcTo").Single().Attributes().Select(static attribute => attribute.Value)));
        CollectionAssert.AreEqual(new[] { "-2147483647,7", "2147483647,600" }, Points(paths[1]));
        CollectionAssert.AreEqual(new[] { "2147483647,5" }, Points(paths[2]));

        static GeometryPoint Point(long x, long y)
        {
            return new(GeometryValue.Of(x), GeometryValue.Of(y));
        }

        string[] Points(XElement path)
        {
            return [.. path.Descendants(a + "pt").Select(static point => (string?)point.Attribute("x") + "," + (string?)point.Attribute("y"))];
        }
    }

    private static Chart AddChart(Presentation deck, ChartVariant type)
    {
        return deck.Slides.Add(deck.Layouts.First()).Shapes.Shapes.AddChart(type, Bounds).Chart;
    }

    private static Chart GetChart(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<ChartShape>().Single().Chart;
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static string Read(byte[] content, string part)
    {
        using var package = new ZipArchive(new MemoryStream(content));
        using var reader = new StreamReader(package.GetEntry(part)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
