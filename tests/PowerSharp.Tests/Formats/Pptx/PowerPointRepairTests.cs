// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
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
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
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
        VectorShape shape = deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds);
        const long Large = 12_884_901_882; // Six times the largest number of 32 bits.
        shape.Geometry = new CustomGeometry([], [], [], [], null, [
            new OutlinePath(Large, Large / 2, PathFillMode.Normal, true, true, [new MoveToCommand(Point(0, 0)), new LineToCommand(Point(Large, 600)), new ArcToCommand(GeometryValue.Of(Large / 3), GeometryValue.Of(6), GeometryValue.Of(0), GeometryValue.Of(5_400_000)), new CloseCommand()]),
            new OutlinePath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(Point(-Large, 7)), new LineToCommand(Point(Large, 600))]),
            new OutlinePath(int.MaxValue, 5, PathFillMode.Normal, true, true, [new MoveToCommand(Point(int.MaxValue, 5))]),
        ]);

        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        XElement[] paths = [.. XDocument.Parse(Read(Save(deck), "ppt/slides/slide1.xml")).Descendants(a + "path")];

        Assert.AreEqual("2147483647,1073741824 0,0 2147483647,5", string.Join(' ', paths.Select(static path => ((string?)path.Attribute("w") ?? "0") + "," + ((string?)path.Attribute("h") ?? "0")).ToArray()));
        Assert.AreEqual("0,0 2147483647,100", string.Join(' ', Points(paths[0])));
        Assert.AreEqual("715827882,1,0,5400000", string.Join(',', paths[0].Descendants(a + "arcTo").Single().Attributes().Select(static attribute => attribute.Value)));
        Assert.AreEqual("-2147483647,7 2147483647,600", string.Join(' ', Points(paths[1])));
        Assert.AreEqual("2147483647,5", string.Join(' ', Points(paths[2])));

        static GeometryPoint Point(long x, long y)
        {
            return new(GeometryValue.Of(x), GeometryValue.Of(y));
        }

        string[] Points(XElement path)
        {
            return [.. path.Descendants(a + "pt").Select(static point => (string?)point.Attribute("x") + "," + (string?)point.Attribute("y"))];
        }
    }

    [TestMethod]
    [Requirement("FR-SHP-083")]
    public void AdjustValues_AreWrittenCompletely_WhenOneIsDeclared()
    {
        using var deck = Presentation.Create();
        ShapeList shapes = deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes;
        var preset = PresetGeometry.Create(PresetShape.Round2SameRectangle);
        shapes.AddGeometry(PresetShape.Rectangle, Bounds).Geometry = preset.WithAdjustment("adj2", 7);
        shapes.AddGeometry(PresetShape.Rectangle, Bounds).Geometry = preset.WithAdjustment("adj2", 7).WithAdjustment("adj1", 5);
        shapes.AddGeometry(PresetShape.Rectangle, Bounds).Geometry = preset;

        byte[] saved = Save(deck);

        Assert.AreEqual("adj1=val 16667 adj2=val 7|adj1=val 5 adj2=val 7|", Guides(saved, "prstGeom"));
        using var loaded = Presentation.Load(saved);
        Assert.AreEqual(7, ((PresetGeometry)((VectorShape)loaded.Slides[0].Shapes.Shapes[^3]).Geometry!).GetAdjustment("adj2"));
    }

    [TestMethod]
    [Requirement("FR-SHP-083")]
    public void AdjustValuesOfAFile_StayAsTheyWere_UntilOneIsChanged()
    {
        using var deck = Presentation.Create();
        deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds).Geometry = PresetGeometry.Create(PresetShape.Round2SameRectangle).WithAdjustment("adj2", 7);
        byte[] file = Edit(Save(deck), static slide => slide.Replace("<a:gd name=\"adj1\" fmla=\"val 16667\" />", "<a:gd name=\"other\" fmla=\"val 1\" />", StringComparison.Ordinal));

        using var loaded = Presentation.Load(file);
        var shape = (VectorShape)loaded.Slides[0].Shapes.Shapes[^1];
        shape.Name = "Changed";
        Assert.AreEqual("other=val 1 adj2=val 7", Guides(Save(loaded), "prstGeom"));

        shape.Geometry = ((PresetGeometry)shape.Geometry!).WithAdjustment("adj2", 8);
        Assert.AreEqual("adj1=val 16667 adj2=val 8 other=val 1", Guides(Save(loaded), "prstGeom"));

        shape.Geometry = new PresetGeometry(PresetShape.RoundRectangle, ((PresetGeometry)shape.Geometry).Adjustments);
        Assert.AreEqual(string.Empty, Guides(Save(loaded), "prstGeom"), "The names belonged to the preset that the file had.");
    }

    [TestMethod]
    [Requirement("FR-SHP-083")]
    public void AnAdjustValueThatThePresetDoesNotDefine_IsLeftOut_AndReported()
    {
        using var deck = Presentation.Create();
        deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds).Geometry = new PresetGeometry(PresetShape.RoundRectangle, [Guide("extra", 3), Guide("adj", 7)]);
        var sink = new CollectingDiagnosticsSink();

        Assert.AreEqual("adj=val 7", Guides(Save(deck, sink), "prstGeom"));
        Assert.ContainsSingle(static one => one.Code.ToString() == "PS0912", sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-SHP-152")]
    public void AdjustValuesOfATextWarp_AreWrittenAsTheyAre()
    {
        // PowerPoint opens a warp with an unknown name or without one of the names, and keeps the list.
        using var deck = Presentation.Create();
        TextBody body = deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds, "Text").TextBody!;
        body.Properties.Warp = new TextWarp(TextWarpPreset.DoubleWave1, [Guide("adj2", 7), Guide("extra", 3)]);

        Assert.AreEqual("adj2=val 7 extra=val 3", Guides(Save(deck), "prstTxWarp"));
    }

    [TestMethod]
    [Requirement("FR-CORE-252")]
    public void Coordinates_AreCutAtThirtyTwoBits_ExceptThoseOfTheFile()
    {
        const long Large = 12_884_901_882;
        const string Offset = "<a:off x=\"914400\"";
        using var deck = Presentation.Create();
        ShapeList shapes = deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes;
        VectorShape shape = shapes.AddGeometry(PresetShape.Rectangle, Bounds);
        byte[] ordinary = Save(deck);
        shape.Transform = new DeclaredTransform(new Point2D(new Length(-Large), new Length(Large)), new Size2D(new Length(Large), new Length(5)), null, null, null);
        var sink = new CollectingDiagnosticsSink();
        string slide = Read(Save(deck, sink), "ppt/slides/slide1.xml");

        StringAssert.Contains(slide, "<a:off x=\"-2147483648\" y=\"2147483647\" /><a:ext cx=\"2147483647\" cy=\"5\" />");
        Assert.AreEqual(2, sink.Diagnostics.Count(static one => one.Code.ToString() == "PS0420"), "One for each element.");

        using var loaded = Presentation.Load(Edit(ordinary, static part => part.Replace(Offset, "<a:off x=\"12884901882\"", StringComparison.Ordinal)));
        var read = (VectorShape)loaded.Slides[0].Shapes.Shapes[^1];
        read.Name = "Changed";
        StringAssert.Contains(Read(Save(loaded), "ppt/slides/slide1.xml"), "<a:off x=\"12884901882\"");
        read.Transform = read.Transform! with { Offset = new Point2D(new Length(Large + 1), Length.Zero) };
        StringAssert.Contains(Read(Save(loaded), "ppt/slides/slide1.xml"), "<a:off x=\"2147483647\"");
    }

    private static GeometryGuide Guide(string name, long value)
    {
        return new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(value)));
    }

    // The guides of each element of the slide: name=formula.
    private static string Guides(byte[] content, string element)
    {
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        return string.Join('|', XDocument.Parse(Read(content, "ppt/slides/slide1.xml")).Descendants(a + element).Select(one => string.Join(' ', one.Descendants(a + "gd").Select(static guide => (string?)guide.Attribute("name") + "=" + (string?)guide.Attribute("fmla")))));
    }

    private static byte[] Edit(byte[] content, Func<string, string> change)
    {
        string before = Read(content, "ppt/slides/slide1.xml");
        string after = change(before);
        Assert.AreNotEqual(before, after, "The slide has nothing to change.");
        using var stream = new MemoryStream();
        stream.Write(content);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            package.GetEntry("ppt/slides/slide1.xml")!.Delete();
            using Stream part = package.CreateEntry("ppt/slides/slide1.xml").Open();
            part.Write(Encoding.UTF8.GetBytes(after));
        }

        return stream.ToArray();
    }

    private static Chart AddChart(Presentation deck, ChartVariant type)
    {
        return deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddChart(type, Bounds).Chart;
    }

    private static Chart GetChart(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<ChartShape>().Single().Chart;
    }

    private static byte[] Save(Presentation deck, IDiagnosticsSink? sink = null)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, sink is null ? null : new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return output.ToArray();
    }

    private static string Read(byte[] content, string part)
    {
        using var package = new ZipArchive(new MemoryStream(content));
        using var reader = new StreamReader(package.GetEntry(part)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
