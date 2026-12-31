// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Foreign;

namespace PowerSharp.Tests.Formats.Pptx.Foreign;

/// <summary>Content of other programs that PowerSharp cannot use as it is: what is left of it, what a save writes and which diagnostic tells about it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ForeignContentTests
{
    private const string Chart = "ppt/charts/chart1.xml";
    private const string FirstSeries = "<c:idx val=\"0\"/><c:order val=\"0\"/>";
    private const string SecondSeries = "<c:idx val=\"1\"/><c:order val=\"1\"/>";

    [TestMethod]
    [Requirement("SR-CHM-035")]
    public void Chart_AWorkbookThatThePackageDoesNotHave_IsNoLinkAfterASaveEither()
    {
        ForeignDeck deck = new ForeignDeck().Replace(Chart, "</c:chartSpace>", "<c:externalData r:id=\"rId1\"><c:autoUpdate val=\"0\"/></c:externalData></c:chartSpace>").Add(
            "ppt/charts/_rels/chart1.xml.rels",
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" "
                + "Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/package\" Target=\"../embeddings/none.xlsx\"/></Relationships>");
        byte[] saved;
        using (Presentation presentation = Load(deck.Build(), out _))
        {
            Assert.IsNull(ChartOf(presentation).Data.ExternalWorkbook);
            saved = Save(presentation, out _);
        }

        using Presentation again = Load(saved, out _);

        Assert.AreEqual(ChartDataSourceKind.None, ChartOf(again).Data.SourceKind);
        Assert.IsNull(ChartOf(again).Data.ExternalWorkbook);
    }

    [TestMethod]
    [Requirement("SR-CHM-035")]
    [DataRow("", SecondSeries, "North South", "0 1", DisplayName = "the first has no order and the other leaves room")]
    [DataRow("", "<c:idx val=\"1\"/><c:order val=\"0\"/>", "North South", "0 1", DisplayName = "the first has no order and the other moves up")]
    [DataRow(FirstSeries, "", "North South", "0 1", DisplayName = "the second has no order")]
    [DataRow("<c:idx val=\"0\"/><c:order val=\"5\"/>", "", "North South", "5 6", DisplayName = "the second follows a large order")]
    [DataRow("", "", "North South", "0 1", DisplayName = "neither has an order")]
    public void Chart_ASeriesWithoutAnOrder_KeepsItsPlace(string first, string second, string names, string orders)
    {
        byte[] deck = new ForeignDeck().Replace(Chart, FirstSeries, first).Replace(Chart, SecondSeries, second).Build();

        using Presentation presentation = Load(deck, out RecordingDiagnosticsSink sink);

        DataSeries[] series = [.. ChartOf(presentation).PlotArea.Groups[0].Series.OrderBy(static item => item.Order)];
        Assert.AreEqual(names, string.Join(' ', series.Select(static item => item.Name.PlainText)));
        Assert.AreEqual(orders, string.Join(' ', series.Select(static item => item.Order)));
        Assert.HasCount(series.Length, series.Select(static item => item.Index).Distinct());
        Assert.Contains("PS1603", CodesOf(sink));
    }

    [TestMethod]
    [Requirement("FR-DOM-111")]
    [DataRow("content", true)]
    [DataRow("Title", true)]
    [DataRow("cameo", false)]
    public void Placeholder_ATypeThatTheStandardDoesNotHave_IsKeptAndReportedWhenNoStandardHasIt(string type, bool isReported)
    {
        byte[] deck = new ForeignDeck().Replace(ForeignDeck.Slide1, "<p:ph type=\"body\" idx=\"1\"/>", "<p:ph type=\"" + type + "\" idx=\"1\"/>").Build();

        using Presentation presentation = Load(deck, out RecordingDiagnosticsSink sink);

        Placeholder placeholder = presentation.Slides[0].Shapes.Shapes[1].Placeholder!.Value;
        Assert.AreEqual(PlaceholderRole.Unknown, placeholder.Type);
        Assert.AreEqual(type, placeholder.TypeToken);
        Assert.AreEqual(isReported, CodesOf(sink).Contains("PS0410"), string.Join('\n', sink.Diagnostics));
    }

    [TestMethod]
    [Requirement("FR-CORE-195")]
    [DataRow("<a:schemeClr val=\"Accent2\"/>", ColorKind.Scheme, "Accent2")]
    [DataRow("<a:prstClr val=\"Red\"/>", ColorKind.Preset, "Red")]
    [DataRow("<a:sysClr val=\"WindowText\"/>", ColorKind.System, "WindowText")]
    public void Color_ANameThatTheStandardDoesNotHave_IsKeptAndReported(string color, ColorKind kind, string token)
    {
        byte[] deck = new ForeignDeck().Replace(ForeignDeck.Slide1, "<a:srgbClr val=\"FF0000\"/>", color).Build();
        byte[] saved;
        using (Presentation presentation = Load(deck, out RecordingDiagnosticsSink sink))
        {
            Diagnostic found = sink.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS0402");
            Assert.AreEqual("/" + ForeignDeck.Slide1, found.Location?.PartName);
            var fill = (PowerSharp.Formatting.SolidFill)((VectorShape)presentation.Slides[0].Shapes.Shapes[1]).TextBody!.Paragraphs[0].Runs.First().Properties.Fill!;
            Assert.AreEqual(kind, fill.Color.Kind);
            Assert.AreEqual(token, fill.Color.UnknownToken);
            presentation.Slides[0].Name = "changed";
            saved = Save(presentation, out _);
        }

        StringAssert.Contains(Text(saved, ForeignDeck.Slide1), color.Replace("\"/>", "\"", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-PKG-233")]
    public void ProcessContent_AWrapperThatIsDropped_IsReportedAndItsContentIsKept()
    {
        byte[] deck = new ForeignDeck()
            .Replace(ForeignDeck.Slide1, "<p:sld ", "<p:sld xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:u=\"urn:foreign\" mc:Ignorable=\"u\" mc:ProcessContent=\"u:wrap\" ")
            .Edit(ForeignDeck.Slide1, static text => text.Replace("<p:pic>", "<u:wrap><p:pic>", StringComparison.Ordinal).Replace("</p:pic>", "</p:pic></u:wrap>", StringComparison.Ordinal))
            .Build();
        using Presentation presentation = Load(deck, out _);

        byte[] same = Save(presentation, out RecordingDiagnosticsSink before);
        presentation.Slides[0].Name = "changed";
        byte[] saved = Save(presentation, out RecordingDiagnosticsSink after);

        StringAssert.Contains(Text(same, ForeignDeck.Slide1), "<u:wrap>", StringComparison.Ordinal);
        Assert.DoesNotContain("PS0655", CodesOf(before));
        Assert.DoesNotContain("<u:wrap", Text(saved, ForeignDeck.Slide1));
        StringAssert.Contains(Text(saved, ForeignDeck.Slide1), "Picture 3", StringComparison.Ordinal);
        Assert.AreEqual("/" + ForeignDeck.Slide1, after.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS0655").Location?.PartName);
    }

    private static Chart ChartOf(Presentation presentation)
    {
        return presentation.Slides[1].Shapes.Shapes.OfType<ChartShape>().Single().Chart;
    }

    private static string[] CodesOf(RecordingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static Presentation Load(byte[] deck, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        return Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
    }

    private static byte[] Save(Presentation presentation, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return output.ToArray();
    }

    private static string Text(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }
}
