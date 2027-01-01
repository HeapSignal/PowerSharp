// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>Tests of what loading a slide reports about its shapes (spec 09 section 8.1): elements that are not known, and ends of connectors that lead nowhere.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeTreeReportTests
{
    [TestMethod]
    [Requirement("FR-SHP-007")]
    public void UnknownElements_AreReportedOncePerName()
    {
        const string Unknown = "<v:later xmlns:v=\"urn:example:later\" a=\"1\"/>";

        (Slide slide, Diagnostic[] reports) = Load(Box(2) + Unknown + Unknown, "PS0901");

        Assert.AreEqual(2, slide.Shapes.Shapes.OfType<UnknownShape>().Count());
        Assert.ContainsSingle(reports);
        Assert.AreEqual(DiagnosticSeverity.Info, reports[0].Severity);
    }

    // A rectangle has the sites 0 to 3. The connector stands in front of its shapes, so the check waits for the whole tree.
    [TestMethod]
    [Requirement("FR-SHP-182")]
    [DataRow(2, 3, 3, 1, 0, DisplayName = "right")]
    [DataRow(9, 0, 3, 1, 1, DisplayName = "no such shape")]
    [DataRow(2, 4, 3, 1, 1, DisplayName = "no such site")]
    [DataRow(9, 0, 3, 7, 2, DisplayName = "both ends")]
    [DataRow(4, 0, 3, 1, 1, DisplayName = "the connector itself")]
    public void ConnectorEnds_ThatLeadNowhere_AreReported_AndKept(int startShape, int startSite, int endShape, int endSite, int expected)
    {
        (Slide slide, Diagnostic[] reports) = Load(Connector(startShape, startSite, endShape, endSite) + Box(2) + Box(3), "PS0908");

        Connector connector = slide.Shapes.Shapes.OfType<Connector>().Single();
        Assert.HasCount(expected, reports);
        Assert.AreEqual(new ConnectionEnd((uint)startShape, startSite), connector.Start);
        Assert.AreEqual(new ConnectionEnd((uint)endShape, endSite), connector.End);
        if (expected > 0)
        {
            Assert.Contains("slide1.xml", reports[0].Location!.ToString()!);
        }
    }

    [TestMethod]
    [Requirement("FR-SHP-182")]
    public void ConnectorEnd_OnAShapeWithoutItsOwnGeometry_IsNotJudged()
    {
        const string Placeholder = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr/></p:sp>";

        (_, Diagnostic[] reports) = Load(Placeholder + Box(3) + Connector(2, 9, 3, 1), "PS0908");

        Assert.IsEmpty(reports);
    }

    private static (Slide Slide, Diagnostic[] Reports) Load(string shapes, string code)
    {
        var sink = new CollectingDiagnosticsSink();
        Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(shapes), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        Slide slide = PageRoundTrip.PagesOf(deck).Select(static p => p.Key).OfType<Slide>().First();
        return (slide, [.. sink.Diagnostics.Where(d => d.Code.Value == code)]);
    }

    private static string Box(int id)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"S" + id + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"" + (id * 1000000)
            + "\" y=\"0\"/><a:ext cx=\"500000\" cy=\"500000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp>";
    }

    private static string Connector(int startShape, int startSite, int endShape, int endSite)
    {
        return "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"4\" name=\"C\"/><p:cNvCxnSpPr><a:stCxn id=\"" + startShape + "\" idx=\"" + startSite + "\"/><a:endCxn id=\"" + endShape + "\" idx=\"" + endSite
            + "\"/></p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"500000\" cy=\"0\"/></a:xfrm><a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom></p:spPr></p:cxnSp>";
    }
}
