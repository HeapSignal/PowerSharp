// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Charts.Mapping;

/// <summary>The rows of the mapping tables about parts, relationships, frames and the order of elements, which are no single value of a chart part (T16.02.04).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-004")]
public sealed class ChartMappingPartTests
{
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string SlidePart = "ppt/slides/slide1.xml";

    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_r = R.TrimEnd('/');
    private static readonly XNamespace s_c = ChartMarkupTarget.Namespaces["c"];
    private static readonly XNamespace s_cx = ChartMarkupTarget.Namespaces["cx"];
    private static readonly XNamespace s_mc = ChartMarkupTarget.Namespaces["mc"];

    private static readonly Lazy<IReadOnlyList<ChartMappingRow>> s_rows = new(static () => ChartMappingTable.Read(CorpusApi.Default.RepositoryRoot));

    // A row of table 5.1, a deck with such a part, its chart, and a member that comes from the part.
    private static readonly (string Row, string Deck, int Chart, string Member, string Value)[] s_parts =
    [
        ("Chart", "columns", 0, "Series[0].Name.PlainText", "North"),
        ("ChartEx", "extended/funnel", 0, "PlotArea.Groups[0].Layout", "Funnel"),
        ("Chart style", "styles", 0, "StylePart.Id", "419"),
        ("Chart color style", "styles", 0, "ColorStylePart.Id", "10"),
        ("Chart drawing (user shapes)", "user-shapes", 0, "UserShapes.Shapes[0].Name", "Peak"),
        ("Theme override", "related", 0, "ThemeOverride.Colors.Name", "Own"),
        ("Embedded workbook, xlsx", "workbooks", 0, "Data.WorkbookFormat", "Xlsx"),
        ("Embedded workbook, xlsm", "workbooks", 1, "Data.WorkbookFormat", "Xlsm"),
        ("Embedded workbook, xltx", "workbooks", 2, "Data.WorkbookFormat", "Xltx"),
        ("Embedded workbook, xlsb", "workbooks", 3, "Data.WorkbookFormat", "Xlsb"),
        ("Embedded workbook, xltm", "workbooks", 4, "Data.WorkbookFormat", "Xltm"),
        ("Embedded legacy workbook (OLE compound file with a BIFF workbook)", "workbooks", 5, "Data.WorkbookFormat", "LegacyBiff"),
        ("External workbook", "external-links", 1, "Data.ExternalWorkbook.OriginalString", "https://example.com/data/book.xlsx"),
        ("Image (picture fills, picture markers)", "related", 0, "Format.Fill.Blip.Image.ContentType", "image/png"),
        ("Header and footer drawing", "related", 0, "Kind", "Classic"),
        ("Hyperlink", "related", 0, "Title.Text.Rich.Paragraphs[0].Runs[0].Properties.ClickHyperlink.Url", "https://example.com/source"),
    ];

    public static IEnumerable<object[]> Parts => s_parts.Select(static part => new object[] { part.Row });

    public static IEnumerable<object[]> Layouts => TableRows("5.2.2").SelectMany(static row => Regex.Matches(row.Cells[0], "`([^`]+)`").Select(match => new object[] { match.Groups[1].Value, row.Cells[1].Trim('`'), row.Cells[2].Trim('`') }))
        .Where(static row => (string)row[0] != "paretoLine");

    public static IEnumerable<object[]> ReadOnlyPrefixes
    {
        get
        {
            const string Start = "http://schemas.microsoft.com/office/drawing";
            foreach (ChartMappingRow row in TableRows("5.2.2").Where(static row => row.Name == "read only"))
            {
                string[] prefixes = [.. Tokens(row.Cells[1])];
                string[] namespaces = [.. Tokens(row.Cells[2])];
                for (int i = 0; i < prefixes.Length; i++)
                {
                    yield return [prefixes[i], namespaces[i].Replace("…", Start, StringComparison.Ordinal)];
                }
            }
        }
    }

    public static IEnumerable<object[]> ChartGroups => TableRows("5.4.2").Select(static row => new object[] { row.Name });

    public static IEnumerable<object[]> SeriesTypes => TableRows("5.4.4").Select(static row => new object[] { row.Name });

    [TestMethod]
    public void EveryRowOfTheParts_HasADeck()
    {
        CollectionAssert.AreEquivalent(TableRows("5.1").Select(static row => row.Name).ToArray(), s_parts.Select(static part => part.Row).ToArray());
    }

    /// <summary>The member comes from the part: it is there, and it is not when the relationship is gone.</summary>
    [TestMethod]
    [DynamicData(nameof(Parts))]
    [MappingRow("5.1", "Chart", MappingSides.Read)]
    [MappingRow("5.1", "ChartEx", MappingSides.Read)]
    [MappingRow("5.1", "Chart style", MappingSides.Read)]
    [MappingRow("5.1", "Chart color style", MappingSides.Read)]
    [MappingRow("5.1", "Chart drawing (user shapes)", MappingSides.Read)]
    [MappingRow("5.1", "Theme override", MappingSides.Read)]
    [MappingRow("5.1", "Embedded workbook, xlsx", MappingSides.Read)]
    [MappingRow("5.1", "Embedded workbook, xlsm", MappingSides.Read)]
    [MappingRow("5.1", "Embedded workbook, xltx", MappingSides.Read)]
    [MappingRow("5.1", "Embedded workbook, xltm", MappingSides.Read)]
    [MappingRow("5.1", "Embedded workbook, xlsb", MappingSides.Read)]
    [MappingRow("5.1", "Embedded legacy workbook (OLE compound file with a BIFF workbook)", MappingSides.Read)]
    [MappingRow("5.1", "External workbook", MappingSides.Read)]
    [MappingRow("5.1", "Image (picture fills, picture markers)", MappingSides.Read)]
    [MappingRow("5.1", "Header and footer drawing", MappingSides.Read)]
    [MappingRow("5.1", "Hyperlink", MappingSides.Read)]
    public void APartOfTheTable_IsRead(string row)
    {
        (_, string deck, int index, string member, string value) = s_parts.Single(part => part.Row == row);
        byte[] input = ChartMappingDecks.Make(deck);

        Assert.AreEqual(value, Get(input, index, member));

        var package = ChartPackage.Read(input);
        (string source, string id) = FindRelationship(package, row, index);
        Remove(package, source, id);
        if (row is "Header and footer drawing")
        {
            // Nothing of the model has it, so the relationship is the content.
            Assert.IsEmpty(ChartPackage.Read(FeatureCorpus.Rewrite(package.ToArray())).Relationships(source).Where(static one => one.Value.Type == R + "vmlDrawing"));
        }
        else if (row is "Chart" or "ChartEx")
        {
            using var presentation = Presentation.Load(new MemoryStream(package.ToArray()));
            Assert.IsEmpty(presentation.Slides[0].Shapes.Descendants().OfType<ChartShape>().ToArray());
        }
        else
        {
            Assert.AreNotEqual(value, Get(package.ToArray(), index, member));
        }
    }

    /// <summary>A part is written with the content type and the relationship type of its row, and a new one with the name of the row.</summary>
    [TestMethod]
    [DynamicData(nameof(Parts))]
    [MappingRow("5.1", "Chart", MappingSides.Write)]
    [MappingRow("5.1", "ChartEx", MappingSides.Write)]
    [MappingRow("5.1", "Chart style", MappingSides.Write)]
    [MappingRow("5.1", "Chart color style", MappingSides.Write)]
    [MappingRow("5.1", "Chart drawing (user shapes)", MappingSides.Write)]
    [MappingRow("5.1", "Theme override", MappingSides.Write)]
    [MappingRow("5.1", "Embedded workbook, xlsx", MappingSides.Write)]
    [MappingRow("5.1", "Embedded workbook, xlsm", MappingSides.Write)]
    [MappingRow("5.1", "Embedded workbook, xltx", MappingSides.Write)]
    [MappingRow("5.1", "Embedded workbook, xltm", MappingSides.Write)]
    [MappingRow("5.1", "Embedded workbook, xlsb", MappingSides.Write)]
    [MappingRow("5.1", "Embedded legacy workbook (OLE compound file with a BIFF workbook)", MappingSides.Write)]
    [MappingRow("5.1", "External workbook", MappingSides.Write)]
    [MappingRow("5.1", "Image (picture fills, picture markers)", MappingSides.Write)]
    [MappingRow("5.1", "Header and footer drawing", MappingSides.Write)]
    [MappingRow("5.1", "Hyperlink", MappingSides.Write)]
    public void APartOfTheTable_IsWritten(string row)
    {
        (_, string deck, int index, _, _) = s_parts.Single(part => part.Row == row);
        byte[] input = ChartMappingDecks.Make(deck);
        var before = ChartPackage.Read(input);
        var after = ChartPackage.Read(FeatureCorpus.Rewrite(input));
        (string source, string id) = FindRelationship(before, row, index);
        (string type, string target, bool isLink) = before.Relationships(source)[id];

        KeyValuePair<string, (string Type, string Target, bool IsLink)> written = after.Relationships(source).Single(one => one.Value.Type == type && one.Value.Target == target);

        Assert.AreEqual(isLink, written.Value.IsLink);
        if (row is not ("Chart style" or "Chart color style" or "Theme override"))
        {
            Assert.Contains("\"" + written.Key + "\"", after.Xml(source).ToString(), "The markup names the relationship.");
        }

        if (!isLink)
        {
            Assert.IsTrue(after.Has(target), target);
            Assert.AreEqual(ContentTypeOf(row, target), TypeOf(after, target));
        }
    }

    [TestMethod]
    [DataRow("ClusteredColumn", "Chart", "Chart style", "Chart color style", "Embedded workbook, xlsx")]
    [DataRow("Treemap", "ChartEx", "Chart style", "Chart color style", "Embedded workbook, xlsx")]
    public void ThePartsOfANewChart_HaveTheNamesOfTheTable(string chart, params string[] rows)
    {
        var package = ChartPackage.Read(ChartEdits.Create(Enum.Parse<ChartVariant>(chart)));
        foreach (string row in rows)
        {
            ChartMappingRow cells = TableRows("5.1").Single(one => one.Name == row);
            string name = Tokens(cells.Cells[3]).Single()[1..].Replace("{n}", row.StartsWith("Embedded", StringComparison.Ordinal) ? string.Empty : "1", StringComparison.Ordinal);
            Assert.IsTrue(package.Has(name), name);
            Assert.AreEqual(ContentTypeOf(row, name), TypeOf(package, name));
        }
    }

    [TestMethod]
    [MappingRow("5.2.1", "p:graphicFrame", MappingSides.Both)]
    [MappingRow("5.2.1", "c:chart@r:id", MappingSides.Both)]
    public void AFrame_HasItsPropertiesAndNamesItsPart()
    {
        ChartPackage package = Edit(ChartDecks.Columns(), static frame =>
        {
            frame.SetAttributeValue("bwMode", "gray");
            frame.Descendants(s_p + "cNvPr").Single().SetAttributeValue("name", "Renamed");
            frame.Element(s_p + "xfrm")!.SetAttributeValue("rot", "5400000");
            frame.Descendants(s_a + "ext").First().SetAttributeValue("cx", "5000000");
            frame.Descendants(s_c + "chart").Single().SetAttributeValue(s_r + "id", "rIdOther");
            frame.Add(new XElement(s_p + "extLst", new XElement(s_p + "ext", new XAttribute("uri", "{0A0B0C0D-0000-4000-8000-000000000001}"), new XElement(XName.Get("kept", "urn:powersharp:kept")))));
        });
        Rename(package, SlidePart, "rIdChart", "rIdOther");
        using var presentation = Presentation.Load(new MemoryStream(package.ToArray()));
        ChartShape frame = Frame(presentation);
        Assert.AreEqual(("Renamed", GrayscaleMode.Gray, 5_000_000L), (frame.Name, frame.GrayscaleMode, frame.Transform!.Extent!.Value.Width.Emu));
        Assert.AreEqual("North", frame.Chart.Series[0].Name.PlainText);
        Assert.AreEqual(s_c.NamespaceName, frame.GraphicDataUri);

        frame.Name = "Again";
        var written = ChartPackage.Read(FeatureCorpus.Rewrite(ChartScenarios.Save(presentation)));

        XElement result = written.Xml(SlidePart).Descendants(s_p + "graphicFrame").Single();
        Assert.AreEqual(("gray", "Again", "5400000", "5000000"), (result.Attribute("bwMode")!.Value, result.Descendants(s_p + "cNvPr").Single().Attribute("name")!.Value, result.Element(s_p + "xfrm")!.Attribute("rot")!.Value, result.Descendants(s_a + "ext").First().Attribute("cx")!.Value));
        Assert.IsNotNull(result.Element(s_p + "extLst"));
        Assert.AreEqual((R + "chart", "ppt/charts/chart1.xml", false), written.Relationships(SlidePart)[result.Descendants(s_c + "chart").Single().Attribute(s_r + "id")!.Value]);
    }

    [TestMethod]
    [MappingRow("5.2.1", "cx:chart@r:id", MappingSides.Both)]
    [MappingRow("5.2.1", "mc:AlternateContent around the frame*", MappingSides.Both)]
    [MappingRow("5.2.1", "mc:Choice@Requires", MappingSides.Both)]
    [MappingRow("5.2.1", "Other mc:Choice branches*", MappingSides.Both)]
    [MappingRow("5.2.1", "mc:Fallback", MappingSides.Both)]
    public void TheBlockAroundAnExtendedChart_IsReadAndWritten()
    {
        XNamespace unknown = "urn:powersharp:unknown";
        ChartPackage package = Edit(ChartDecks.Extended("funnel"), frame =>
        {
            frame.Descendants(s_cx + "chart").Single().SetAttributeValue(s_r + "id", "rIdOther");
            XElement choice = frame.Parent!;
            choice.AddBeforeSelf(new XElement(s_mc + "Choice", new XAttribute(XNamespace.Xmlns + "n", unknown.NamespaceName), new XAttribute("Requires", "n"), new XElement(unknown + "newer", "content")));
        });
        Rename(package, SlidePart, "rIdChart", "rIdOther");
        using var presentation = Presentation.Load(new MemoryStream(package.ToArray()));
        ChartShape frame = Frame(presentation);
        AlternateContentInfo block = frame.AlternateContent!;
        Assert.AreEqual((ChartKind.Extended, ShapeKind.VectorShape, false), (frame.Chart.Kind, block.FallbackKind, block.IsFallbackSelected));
        Assert.AreEqual(new PreservedNamespace("cx2", "http://schemas.microsoft.com/office/drawing/2015/10/21/chartex"), block.RequiredNamespaces.Single());
        Assert.AreEqual(ChartVariant.Funnel, frame.Chart.Type);

        var written = ChartPackage.Read(FeatureCorpus.Rewrite(package.ToArray()));

        XElement result = written.Xml(SlidePart).Descendants(s_mc + "AlternateContent").Single();
        Assert.AreEqual("content", result.Descendants(unknown + "newer").Single().Value);
        XElement choice = result.Elements(s_mc + "Choice").Single(static one => one.Descendants(s_cx + "chart").Any());
        Assert.AreEqual("http://schemas.microsoft.com/office/drawing/2015/10/21/chartex", choice.GetNamespaceOfPrefix(choice.Attribute("Requires")!.Value)!.NamespaceName);
        Assert.IsNotNull(result.Element(s_mc + "Fallback")!.Element(s_p + "sp"));
        Assert.AreEqual("ppt/charts/chartEx1.xml", written.Relationships(SlidePart)[choice.Descendants(s_cx + "chart").Single().Attribute(s_r + "id")!.Value].Target);
    }

    /// <summary>A new chart is written with the prefix and the namespace of the row, and read again by them.</summary>
    [TestMethod]
    [DynamicData(nameof(Layouts))]
    [MappingRow("5.2.2", "clusteredColumn (histogram)*", MappingSides.Both)]
    [MappingRow("5.2.2", "funnel", MappingSides.Both)]
    [MappingRow("5.2.2", "regionMap", MappingSides.Both)]
    public void ALayout_RequiresTheNamespaceOfItsRow(string layout, string prefix, string ns)
    {
        ChartVariant[] types = layout == "clusteredColumn" ? [ChartVariant.Histogram, ChartVariant.Pareto] : [layout == "boxWhisker" ? ChartVariant.BoxAndWhisker : Enum.Parse<ChartVariant>(layout, ignoreCase: true)];
        foreach (ChartVariant type in types)
        {
            byte[] saved = ChartEdits.Create(type);

            XElement choice = ChartPackage.Read(saved).Xml(SlidePart).Descendants(s_mc + "Choice").Single();
            Assert.AreEqual((prefix, ns), (choice.Attribute("Requires")!.Value, choice.GetNamespaceOfPrefix(prefix)?.NamespaceName));
            using var presentation = Presentation.Load(new MemoryStream(saved));
            Assert.AreEqual(new PreservedNamespace(prefix, ns), Frame(presentation).AlternateContent!.RequiredNamespaces.Single());
            Assert.AreEqual(type, Frame(presentation).Chart.Type);
        }
    }

    [TestMethod]
    [DynamicData(nameof(ReadOnlyPrefixes))]
    [MappingRow("5.2.2", "read only", MappingSides.Both)]
    public void ANamespaceThatIsOnlyRead_SelectsTheChoiceAndStays(string prefix, string ns)
    {
        ChartPackage package = Edit(ChartDecks.Extended("funnel"), frame =>
        {
            XElement choice = frame.Parent!;
            choice.Add(new XAttribute(XNamespace.Xmlns + prefix, ns));
            choice.SetAttributeValue("Requires", prefix);
        });
        using var presentation = Presentation.Load(new MemoryStream(package.ToArray()));
        Assert.AreEqual(ChartVariant.Funnel, Frame(presentation).Chart.Type);

        XElement written = ChartPackage.Read(FeatureCorpus.Rewrite(package.ToArray())).Xml(SlidePart).Descendants(s_mc + "Choice").Single();
        Assert.AreEqual(ns, written.GetNamespaceOfPrefix(written.Attribute("Requires")!.Value)?.NamespaceName);
    }

    [TestMethod]
    [MappingRow("5.3.1", "c:userShapes@r:id", MappingSides.Both)]
    public void TheRelationshipOfTheDrawing_DecidesTheUserShapes()
    {
        const string Part = "ppt/charts/chart1.xml";
        var package = ChartPackage.Read(ChartMappingDecks.Make("user-shapes"));
        XElement root = package.Xml(Part);
        root.Element(s_c + "userShapes")!.SetAttributeValue(s_r + "id", "rIdOther");
        package.SetXml(Part, root);
        Rename(package, Part, "rIdDrawing", "rIdOther");
        Assert.AreEqual("Peak", Get(package.ToArray(), 0, "UserShapes.Shapes[0].Name"));

        var written = ChartPackage.Read(FeatureCorpus.Rewrite(package.ToArray()));
        Assert.AreEqual((R + "chartUserShapes", "ppt/drawings/drawing1.xml", false), written.Relationships(Part)[written.Xml(Part).Element(s_c + "userShapes")!.Attribute(s_r + "id")!.Value]);
    }

    /// <summary>An axis with another number is still the axis of its group, and both are written with the number.</summary>
    [TestMethod]
    [MappingRow("5.4.3", "c:axId@val", MappingSides.Both)]
    public void TheNumbersOfAxes_JoinThemToTheirGroup()
    {
        const string Part = "ppt/charts/chart1.xml";
        var package = ChartPackage.Read(ChartDecks.Columns());
        XElement root = package.Xml(Part);
        foreach (XElement number in root.Descendants().Where(static element => (element.Name == s_c + "axId" || element.Name == s_c + "crossAx") && (string?)element.Attribute("val") == "2").ToArray())
        {
            number.SetAttributeValue("val", "4000000000");
        }

        package.SetXml(Part, root);
        using var presentation = Presentation.Load(new MemoryStream(package.ToArray()));
        Chart chart = Frame(presentation).Chart;
        Assert.AreSequenceEqual([1u, 4_000_000_000u], [.. chart.PlotArea.Groups[0].Axes.Select(static axis => axis.Id)]);
        Assert.AreSame(chart.PlotArea.Axes[1], chart.PlotArea.Groups[0].Axes[1]);
        Assert.AreEqual(AxisKind.Value, chart.PlotArea.Groups[0].Axes[1].Kind);

        XElement written = ChartPackage.Read(FeatureCorpus.Rewrite(package.ToArray())).Xml(Part);
        Assert.AreSequenceEqual(["1", "4000000000"], [.. written.Descendants(s_c + "barChart").Single().Elements(s_c + "axId").Select(static element => element.Attribute("val")!.Value)]);
        Assert.AreEqual("4000000000", written.Descendants(s_c + "valAx").Single().Element(s_c + "axId")!.Attribute("val")!.Value);
    }

    /// <summary>The children of a group are written in the order of its row, and none that the row does not have.</summary>
    [TestMethod]
    [DynamicData(nameof(ChartGroups))]
    public void AGroup_HasTheChildrenOfItsRowInTheirOrder(string group)
    {
        AssertOrder(TableRows("5.4.2").Single(row => row.Name == group), root => root.Descendants(s_c + group[2..]));
    }

    /// <summary>The series of a kind are those of the model, and their children are written in the order of the row.</summary>
    [TestMethod]
    [DynamicData(nameof(SeriesTypes))]
    [MappingRow("5.4.4", "CT_BarSer", MappingSides.Both)]
    [MappingRow("5.4.4", "CT_LineSer", MappingSides.Both)]
    [MappingRow("5.4.4", "CT_AreaSer", MappingSides.Both)]
    [MappingRow("5.4.4", "CT_PieSer", MappingSides.Both)]
    [MappingRow("5.4.4", "CT_RadarSer", MappingSides.Both)]
    [MappingRow("5.4.4", "CT_ScatterSer", MappingSides.Both)]
    [MappingRow("5.4.4", "CT_BubbleSer", MappingSides.Both)]
    [MappingRow("5.4.4", "CT_SurfaceSer", MappingSides.Both)]
    public void TheSeriesOfAKind_AreReadAndWritten(string type)
    {
        string[] groups = type switch
        {
            "CT_BarSer" => ["barChart", "bar3DChart"],
            "CT_LineSer" => ["lineChart", "line3DChart", "stockChart"],
            "CT_AreaSer" => ["areaChart", "area3DChart"],
            "CT_PieSer" => ["pieChart", "pie3DChart", "doughnutChart", "ofPieChart"],
            "CT_RadarSer" => ["radarChart"],
            "CT_ScatterSer" => ["scatterChart"],
            "CT_BubbleSer" => ["bubbleChart"],
            _ => ["surfaceChart", "surface3DChart"],
        };
        AssertOrder(TableRows("5.4.4").Single(row => row.Name == type), root => groups.SelectMany(group => root.Descendants(s_c + group)).Elements(s_c + "ser"));

        int count = 0;
        foreach (byte[] deck in Decks())
        {
            var package = ChartPackage.Read(deck);
            using var presentation = Presentation.Load(new MemoryStream(deck, writable: false));
            foreach (string part in package.ChartFamily.Where(ChartCorpus.IsChart))
            {
                XElement[] plots = [.. package.Xml(part).Descendants(s_c + "plotArea").Elements().Where(static element => element.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal))];
                Chart chart = ChartMappingDecks.ChartOf(presentation, int.Parse(Regex.Match(part, "[0-9]+").Value, System.Globalization.CultureInfo.InvariantCulture) - 1);
                for (int i = 0; i < plots.Length; i++)
                {
                    if (groups.Contains(plots[i].Name.LocalName))
                    {
                        string[] expected = [.. plots[i].Elements(s_c + "ser").Select(static series => Value(series, "idx") + " " + Value(series, "order") + " " + series.Elements(s_c + "dPt").Count() + " " + series.Elements(s_c + "trendline").Count())];
                        Assert.AreSequenceEqual(expected, [.. chart.PlotArea.Groups[i].Series.Select(static series => series.Index + " " + series.Order + " " + series.PointFormats.Count + " " + series.Trendlines.Count)], part);
                        count += expected.Length;
                    }
                }
            }
        }

        Assert.IsGreaterThan(0, count);
    }

    /// <summary>The flag of the presentation properties is read, and written when it is set.</summary>
    [TestMethod]
    [MappingRow("5.9", "p15:chartTrackingRefBased@val", MappingSides.Both)]
    public void TheFlagOfThePresentation_IsReadAndWritten()
    {
        const string Part = "ppt/presProps.xml";
        var flag = XName.Get("chartTrackingRefBased", "http://schemas.microsoft.com/office/powerpoint/2012/main");
        var package = ChartPackage.Read(ChartMappingDecks.Make("extensions"));
        using (var presentation = Presentation.Load(new MemoryStream(package.ToArray())))
        {
            Assert.IsTrue(presentation.ChartPropertiesFollowDataPoint);
            presentation.ChartPropertiesFollowDataPoint = false;
            XElement? written = ChartPackage.Read(ChartScenarios.Save(presentation)).Xml(Part).Descendants(flag).SingleOrDefault();
            Assert.IsTrue(written is null || (string?)written.Attribute("val") is "0" or "false");
        }

        XElement root = package.Xml(Part);
        root.Descendants(flag).Single().SetAttributeValue("val", "0");
        package.SetXml(Part, root);
        using var other = Presentation.Load(new MemoryStream(package.ToArray()));
        Assert.IsFalse(other.ChartPropertiesFollowDataPoint);
        other.ChartPropertiesFollowDataPoint = true;
        Assert.IsTrue((string?)ChartPackage.Read(ChartScenarios.Save(other)).Xml(Part).Descendants(flag).Single().Attribute("val") is "1" or "true");
    }

    /// <summary>What the relationship of the external data is decides the source, and the element is written with the relationship.</summary>
    [TestMethod]
    [DataRow("columns", 0, ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xlsx)]
    [DataRow("extended/waterfall", 0, ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xlsx)]
    [DataRow("workbooks", 5, ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.LegacyBiff)]
    [DataRow("external-links", 0, ChartDataSourceKind.ExternalWorkbook, WorkbookFormat.Xlsx)]
    [DataRow("external-links", 1, ChartDataSourceKind.ExternalWorkbook, WorkbookFormat.Xlsx)]
    [MappingRow("5.11.1", "cx:chartData/cx:externalData@r:id", MappingSides.Both)]
    [MappingRow("5.12.2", "@r:id naming an internal odr:package relationship*", MappingSides.Both)]
    [MappingRow("5.12.2", "@r:id naming an internal odr:oleObject relationship*", MappingSides.Both)]
    [MappingRow("5.12.2", "@r:id naming a relationship with TargetMode=\"External\"*", MappingSides.Both)]
    public void TheRelationshipOfTheData_DecidesTheSource(string deck, int index, ChartDataSourceKind kind, WorkbookFormat format)
    {
        byte[] input = ChartMappingDecks.Make(deck);
        using (var presentation = Presentation.Load(new MemoryStream(input)))
        {
            ChartData data = ChartMappingDecks.ChartOf(presentation, index).Data;
            Assert.AreEqual((kind, format, kind == ChartDataSourceKind.ExternalWorkbook), (data.SourceKind, data.WorkbookFormat, data.ExternalWorkbook is not null));
        }

        var before = ChartPackage.Read(input);
        var after = ChartPackage.Read(FeatureCorpus.Rewrite(input));
        string part = before.ChartFamily.Where(static name => ChartCorpus.IsChart(name)).ElementAt(index);
        Assert.AreEqual(TargetOf(before, part), TargetOf(after, part));

        static (string, string, bool) TargetOf(ChartPackage package, string part)
        {
            return package.Relationships(part)[package.Xml(part).Descendants().Single(static element => element.Name.LocalName == "externalData").Attribute(s_r + "id")!.Value];
        }
    }

    [TestMethod]
    [DataRow(false, DisplayName = "no relationship")]
    [DataRow(true, DisplayName = "a missing target")]
    [MappingRow("5.12.2", "@r:id naming no relationship, or a missing target", MappingSides.Both)]
    public void DataWithoutATarget_IsNoWorkbook(bool hasRelationship)
    {
        const string Part = "ppt/charts/chart1.xml";
        var package = ChartPackage.Read(ChartDecks.Columns());
        string id = package.Relationships(Part).Single().Key;
        if (hasRelationship)
        {
            XElement relationships = package.Xml(ChartCorpus.RelationshipsOf(Part));
            relationships.Elements().Single().SetAttributeValue("Target", "../embeddings/missing.xlsx");
            package.SetXml(ChartCorpus.RelationshipsOf(Part), relationships);
        }
        else
        {
            Remove(package, Part, id);
        }

        using var presentation = Presentation.Load(new MemoryStream(package.ToArray()));
        Assert.IsFalse(Frame(presentation).Chart.Data.HasWorkbook);

        // The written chart keeps its values and names no relationship that is not there.
        var written = ChartPackage.Read(FeatureCorpus.Rewrite(package.ToArray()));
        Assert.AreEqual("North", Get(written.ToArray(), 0, "Series[0].Name.PlainText"));
        foreach (XElement data in written.Xml(Part).Elements(s_c + "externalData"))
        {
            Assert.IsTrue(written.Relationships(Part).ContainsKey(data.Attribute(s_r + "id")!.Value), "The written element names no relationship.");
        }
    }

    private static IEnumerable<byte[]> Decks()
    {
        return ChartDecks.RareNames.Select(static name => ChartDecks.Rare(name)).Append(ChartDecks.Declared()).Append(ChartMappingDecks.Make("libreoffice")).Append(ChartMappingDecks.Make("extensions"));
    }

    private static void AssertOrder(ChartMappingRow row, Func<XElement, IEnumerable<XElement>> find)
    {
        string[] order = [.. Regex.Matches(row.Cells[2], "`c:([A-Za-z0-9]+)`").Select(static match => match.Groups[1].Value)];
        int count = 0;
        foreach (byte[] deck in Decks())
        {
            var package = ChartPackage.Read(FeatureCorpus.Rewrite(deck));
            foreach (XElement element in package.ChartFamily.Where(ChartCorpus.IsChart).SelectMany(part => find(package.Xml(part))))
            {
                string[] children = [.. element.Elements().Select(static child => child.Name.LocalName)];
                Assert.IsEmpty(children.Except(order), row + " does not have: " + string.Join(", ", children.Except(order)));
                Assert.AreSequenceEqual([.. children.OrderBy(child => Array.IndexOf(order, child))], children, row.ToString());
                count++;
            }
        }

        Assert.IsGreaterThan(0, count, row.ToString());
    }

    private static string Value(XElement series, string name)
    {
        return series.Element(s_c + name)!.Attribute("val")!.Value;
    }

    private static IEnumerable<ChartMappingRow> TableRows(string table)
    {
        return s_rows.Value.Where(row => row.Table == table);
    }

    private static IEnumerable<string> Tokens(string cell)
    {
        return Regex.Matches(cell, "`([^`]+)`").Select(static match => match.Groups[1].Value);
    }

    private static string Get(byte[] package, int chart, string member)
    {
        using var presentation = Presentation.Load(new MemoryStream(package));
        return ChartModelPath.Get(ChartMappingDecks.ChartOf(presentation, chart), member);
    }

    private static ChartShape Frame(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Descendants().OfType<ChartShape>().Single();
    }

    // The relationship of the type of the row, from the slide or from the chart.
    private static (string Source, string Id) FindRelationship(ChartPackage package, string row, int chart)
    {
        string type = Tokens(TableRows("5.1").Single(one => one.Name == row).Cells[2]).First().Replace("odr:", R, StringComparison.Ordinal);
        string source = row is "Chart" or "ChartEx" ? SlidePart : package.ChartFamily.Where(static name => ChartCorpus.IsChart(name)).ElementAt(chart);

        // Links of packages have their own type (table 5.12.2).
        return (source, package.Relationships(source).Single(one => one.Value.Type == type || (row == "External workbook" && one.Value.IsLink)).Key);
    }

    private static string ContentTypeOf(string row, string name)
    {
        return Tokens(TableRows("5.1").Single(one => one.Name == row).Cells[1]).FirstOrDefault() ?? (name.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "?");
    }

    private static string? TypeOf(ChartPackage package, string name)
    {
        XElement types = package.Xml("[Content_Types].xml");
        return (string?)types.Elements().SingleOrDefault(element => (string?)element.Attribute("PartName") == "/" + name)?.Attribute("ContentType")
            ?? (string?)types.Elements().SingleOrDefault(element => string.Equals((string?)element.Attribute("Extension"), Path.GetExtension(name)[1..], StringComparison.OrdinalIgnoreCase))?.Attribute("ContentType");
    }

    private static ChartPackage Edit(byte[] deck, Action<XElement> edit)
    {
        var package = ChartPackage.Read(deck);
        XElement root = package.Xml(SlidePart);
        edit(root.Descendants(s_p + "graphicFrame").Single());
        package.SetXml(SlidePart, root);
        return package;
    }

    private static void Rename(ChartPackage package, string part, string id, string other)
    {
        XElement relationships = package.Xml(ChartCorpus.RelationshipsOf(part));
        relationships.Elements().Single(element => (string?)element.Attribute("Id") == id).SetAttributeValue("Id", other);
        package.SetXml(ChartCorpus.RelationshipsOf(part), relationships);
    }

    private static void Remove(ChartPackage package, string part, string id)
    {
        XElement relationships = package.Xml(ChartCorpus.RelationshipsOf(part));
        relationships.Elements().Single(element => (string?)element.Attribute("Id") == id).Remove();
        package.SetXml(ChartCorpus.RelationshipsOf(part), relationships);
    }
}
