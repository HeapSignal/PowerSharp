// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>
/// What an agent reads of a chart can be sent back: the value of the view, under its own name, changes nothing in the deck that it was read from, and gives a chart without it the same value.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-110")]
public sealed class ChartViewRoundTripTests
{
    private const string Layout = """{ "x": 0.1, "y": 0.2, "width": 0.5, "height": 0.4, "xMode": "edge", "widthMode": "edge" }""";
    private const string Map = """{ "bg1": "dk2", "tx1": "light2", "bg2": "dk1", "tx2": "lt1", "accent1": "accent6", "accent2": "accent2", "accent3": "accent3", "accent4": "accent4", "accent5": "accent5", "accent6": "accent1", "hlink": "hlink", "folHlink": "followedHyperlink" }""";

    // The type of the chart, the operation that sets the value, where the view has it, and the operation with % for the value as it was read.
    private static readonly Case[] s_cases =
    [
        new("language", ChartVariant.ClusteredColumn, Options("\"editingLanguage\": \"de-CH\""), "options/editingLanguage", Options("\"editingLanguage\": %")),
        new("map by name", ChartVariant.ClusteredColumn, """{ "op": "setColorMap", "target": "@", "map": "inverted" }""", "colorMapOverride", """{ "op": "setColorMap", "target": "@", "map": % }"""),
        new("map by slots", ChartVariant.Waterfall, """{ "op": "setColorMap", "target": "@", "map": """ + Map + " }", "colorMapOverride", """{ "op": "setColorMap", "target": "@", "map": % }"""),
        new("pictures of a series", ChartVariant.ClusteredColumn3D, Series("\"pictureOptions\": { \"format\": \"stackScale\", \"stackUnit\": 2.5, \"applyToSides\": false }"), "series/0/pictureOptions", Series("\"pictureOptions\": %")),
        new("pictures of a point", ChartVariant.ClusteredColumn, Point("\"pictureOptions\": { \"format\": \"stack\" }"), "points/0/pictureOptions", Point("\"pictureOptions\": %")),
        new("spheres", ChartVariant.Bubble, Series("\"bubble3D\": true"), "series/0/bubble3D", Series("\"bubble3D\": %")),
        new("a sphere", ChartVariant.Bubble, Point("\"bubble3D\": true"), "points/0/bubble3D", Point("\"bubble3D\": %")),
        new("floor", ChartVariant.ClusteredColumn3D, View3D("\"floor\": { \"thickness\": 7, \"pictureOptions\": { \"format\": \"stack\", \"applyToEnd\": false } }"), "options/view3D/floor", View3D("\"floor\": %")),
        new("side wall", ChartVariant.ClusteredColumn3D, View3D("\"sideWall\": { \"thickness\": 3 }"), "options/view3D/sideWall", View3D("\"sideWall\": %")),
        new("back wall", ChartVariant.ClusteredColumn3D, View3D("\"backWall\": { \"thickness\": 4 }"), "options/view3D/backWall", View3D("\"backWall\": %")),
        new("labels shown", ChartVariant.ClusteredColumn, Labels("\"show\": { \"value\": true, \"seriesName\": true }"), "dataLabels/0/show", Labels("\"show\": %")),
        new("format of labels", ChartVariant.ClusteredColumn, Labels("\"numberFormat\": { \"code\": \"0.0\" }"), "dataLabels/0/numberFormat", Labels("\"numberFormat\": %")),
        new("callout", ChartVariant.ClusteredColumn, Labels("\"calloutShape\": \"wedgeRectCallout\", \"show\": { \"value\": true }"), "dataLabels/0/calloutShape", Labels("\"calloutShape\": %")),
        new("format of a trendline", ChartVariant.ClusteredColumn, """{ "op": "addTrendline", "target": "@/series:0", "type": "linear" }, { "op": "setTrendline", "target": "@/series:0/trendline:0", "displayEquation": true, "numberFormat": { "code": "0.00" } }""", "trendlines/0/numberFormat", """{ "op": "setTrendline", "target": "@/series:0/trendline:0", "numberFormat": % }""", """{ "op": "addTrendline", "target": "@/series:0", "type": "linear", "displayEquation": true }"""),
        new("layout of the plot area", ChartVariant.ClusteredColumn, Place("/plotArea", Layout), "plotArea/layout", Place("/plotArea", "%")),
        new("layout of the title", ChartVariant.ClusteredColumn, Title + ", " + Place("/title", Layout), "titleLayout", Place("/title", "%"), Title),
        new("layout of the legend", ChartVariant.ClusteredColumn, Legend + ", " + Place("/legend", """{ "x": 0.1, "mode": "edge" }"""), "legend/layout", Place("/legend", "%"), Legend),
        new("rotation", ChartVariant.ClusteredColumn, Axis("\"labelRotation\": 30"), "axes/0/labelRotation", Axis("\"labelRotation\": %")),
        new("a shown axis", ChartVariant.ClusteredColumn, Axis("\"labelRotation\": 30"), "axes/0/visible", Axis("\"visible\": %")),
        new("bins", ChartVariant.Histogram, Extended("\"binning\": { \"mode\": \"binWidth\", \"binWidth\": 2, \"intervalClosed\": \"left\", \"underflow\": 1, \"overflow\": \"auto\" }"), "extended/0/binning", Extended("\"binning\": %")),
        new("place of a title", ChartVariant.Waterfall, Title + """, { "op": "setChartTitle", "target": "@", "sidePosition": "bottom", "sideAlignment": "maximum" }""", "titlePlace/sidePosition", """{ "op": "setChartTitle", "target": "@", "sidePosition": % }""", Title),
        new("alignment of a title", ChartVariant.Waterfall, Title + """, { "op": "setChartTitle", "target": "@", "sidePosition": "bottom", "sideAlignment": "maximum" }""", "titlePlace/sideAlignment", """{ "op": "setChartTitle", "target": "@", "sideAlignment": % }""", Title),
        new("alignment of a legend", ChartVariant.Waterfall, Legend + """, { "op": "setLegend", "target": "@", "sideAlignment": "minimum" }""", "legend/sideAlignment", """{ "op": "setLegend", "target": "@", "sideAlignment": % }""", Legend),
        new("language of a map", ChartVariant.RegionMap, Extended("\"cultureLanguage\": \"de-DE\""), "extended/0/cultureLanguage", Extended("\"cultureLanguage\": %")),
        new("region of a map", ChartVariant.RegionMap, Extended("\"cultureRegion\": \"DE\""), "extended/0/cultureRegion", Extended("\"cultureRegion\": %")),
        new("colors of a map", ChartVariant.RegionMap, Extended("\"valueColors\": { \"min\": \"#112233\", \"mid\": \"accent2\", \"max\": \"accent1\", \"minPosition\": { \"kind\": \"number\", \"value\": 2 }, \"midPosition\": { \"kind\": \"percent\", \"value\": 40 } }"), "extended/0/valueColors", Extended("\"valueColors\": %")),
        new("fill of the chart", ChartVariant.ClusteredColumn, Fill("", "\"bg2\""), "parts/chart/fill", Fill("", "%")),
        new("line of the chart", ChartVariant.ClusteredColumn, Line(""), "parts/chart/line", Line("", "%")),
        new("effects of the chart", ChartVariant.ClusteredColumn, Effects(""), "parts/chart/effects", Effects("", "%")),
        new("fill of the plot area", ChartVariant.ClusteredColumn, Fill("/plotArea", Gradient), "parts/chart.plotArea/fill", Fill("/plotArea", "%")),
        new("line of the plot area", ChartVariant.Waterfall, Line("/plotArea"), "parts/chart.plotArea/line", Line("/plotArea", "%")),
        new("effects of the plot area", ChartVariant.ClusteredColumn, Effects("/plotArea"), "parts/chart.plotArea/effects", Effects("/plotArea", "%")),
        new("fill of the title", ChartVariant.ClusteredColumn, Title + ", " + Fill("/title", "\"accent1 lumMod(50%)\""), "parts/chart.title/fill", Fill("/title", "%"), Title),
        new("line of the title", ChartVariant.Waterfall, Title + ", " + Line("/title"), "parts/chart.title/line", Line("/title", "%"), Title),
        new("fill of the title of an axis", ChartVariant.ClusteredColumn, AxisTitle + ", " + Fill("/axis:value/title", "\"#112233\""), "parts/axis:value.title/fill", Fill("/axis:value/title", "%"), AxisTitle),
        new("no line of the legend", ChartVariant.ClusteredColumn, Legend + ", " + Line("/legend", "\"none\""), "parts/chart.legend/line", Line("/legend", "%"), Legend),
        new("fill of the legend", ChartVariant.Waterfall, Legend + ", " + Fill("/legend", "\"accent2\""), "parts/chart.legend/fill", Fill("/legend", "%"), Legend),
        new("effects of the legend", ChartVariant.ClusteredColumn, Legend + ", " + Effects("/legend"), "parts/chart.legend/effects", Effects("/legend", "%"), Legend),
        new("fill of the labels", ChartVariant.ClusteredColumn, Values + ", " + Fill("/series:0/dataLabels", "\"accent4\""), "parts/series:0.dataLabels/fill", Fill("/series:0/dataLabels", "%"), Values),
        new("line of the labels", ChartVariant.ClusteredColumn, Values + ", " + Line("/series:0/dataLabels"), "parts/series:0.dataLabels/line", Line("/series:0/dataLabels", "%"), Values),
        new("fill of a label", ChartVariant.ClusteredColumn, OneLabel + ", " + Fill("/series:0/point:1/dataLabels", "\"accent4\""), "parts/point:1.dataLabels/fill", Fill("/series:0/point:1/dataLabels", "%"), OneLabel),
        new("line of the data table", ChartVariant.ClusteredColumn, Table + ", " + Line("/dataTable"), "parts/chart.dataTable/line", Line("/dataTable", "%"), Table),
        new("fill of the data table", ChartVariant.ClusteredColumn, Table + ", " + Fill("/dataTable", "\"bg2\""), "parts/chart.dataTable/fill", Fill("/dataTable", "%"), Table),
        new("fill of a series", ChartVariant.ClusteredColumn, Fill("/series:0", Gradient), "series/0/fill", Series("\"fill\": %")),
        new("line of a series", ChartVariant.Line, Line("/series:0"), "series/0/line", Series("\"line\": %")),
        new("effects of a series", ChartVariant.ClusteredColumn, Effects("/series:0"), "series/0/effects", Series("\"effects\": %")),
        new("fill of a point", ChartVariant.ClusteredColumn, Fill("/series:0/point:1", "\"accent5\""), "points/0/fill", Point("\"fill\": %")),
        new("line of an axis", ChartVariant.ClusteredColumn, Line("/axis:category"), "axes/0/line", Axis("\"line\": %")),
        new("fill of the floor", ChartVariant.ClusteredColumn3D, Fill("/floor", "\"accent5\""), "options/view3D/floor", View3D("\"floor\": %")),
        new("line of a trendline", ChartVariant.ClusteredColumn, Trend + ", " + Line("/series:0/trendline:0"), "trendlines/0/line", """{ "op": "setTrendline", "target": "@/series:0/trendline:0", "line": % }""", Trend),
        new("line of error bars", ChartVariant.ClusteredColumn, Errors + ", " + Line("/series:0/errorBars:y"), "errorBars/0/line", Line("/series:0/errorBars:y", "%"), Errors),
        new("font", ChartVariant.ClusteredColumn, Operation("setChartText", "", "\"fontFamily\": \"Georgia\", \"fontSize\": 13.5, \"bold\": true, \"color\": \"accent1 lumMod(75%)\""), "font", Operation("setChartText", "", "\"font\": %")),
    ];

    private const string Gradient = """{ "type": "gradient", "angle": 90, "scaled": true, "rotateWithShape": false, "stops": [ { "position": 0.25, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] }""";
    private const string AxisTitle = """{ "op": "setChartTitle", "target": "@/axis:value", "text": "V" }""";
    private const string Values = """{ "op": "setDataLabels", "target": "@/series:0", "show": { "value": true } }""";
    private const string OneLabel = """{ "op": "setDataLabels", "target": "@/series:0/point:1", "show": { "value": true } }""";
    private const string Table = """{ "op": "setDataTable", "target": "@", "visible": true }""";
    private const string Trend = """{ "op": "addTrendline", "target": "@/series:0", "type": "linear" }""";
    private const string Errors = """{ "op": "setErrorBars", "target": "@/series:0", "direction": "y", "valueType": "fixed", "value": 1 }""";

    private const string Title = """{ "op": "setChartTitle", "target": "@", "text": "T" }""";
    private const string Legend = """{ "op": "setLegend", "target": "@", "visible": true }""";

    public static IEnumerable<object[]> Cases => s_cases.Select(static one => new object[] { one.Name });

    [TestMethod]
    [DynamicData(nameof(Cases))]
    [Timeout(TestTimeouts.Slow)]
    public void AValueOfTheView_CanBeSentBack(string name)
    {
        Case one = s_cases.Single(item => item.Name == name);
        byte[] package;
        using (Presentation made = ChartOps.Load(ChartOps.Package(one.Type)))
        {
            Applied(made, one.Set);
            package = ChartDeck.Save(made);
        }

        using Presentation deck = ChartOps.Load(package);
        string read = Read(deck, one.Path);
        byte[] before = ChartDeck.Save(ChartOps.Load(package));

        string back = one.Back.Replace("%", read, StringComparison.Ordinal);
        ViewRoundTripTests.AssertSchemaAccepts(back);
        Applied(deck, back);

        Assert.AreEqual(read, Read(deck, one.Path));
        CollectionAssert.AreEqual(before, ChartDeck.Save(deck), "Sending back " + read + " changed the deck.");

        using Presentation other = ChartOps.Load(ChartOps.Package(one.Type));
        if (one.Before is { } first)
        {
            Applied(other, first);
        }

        Applied(other, one.Back.Replace("%", read, StringComparison.Ordinal));
        Assert.AreEqual(read, Read(other, one.Path), "The value does not give another chart what it was read from.");
    }

    [TestMethod]
    public void ALanguageAndAMap_CanBeRemoved()
    {
        ChartOps.Same(Options("\"editingLanguage\": null"), static chart => chart.EditingLanguage = null, prepare: static chart => chart.EditingLanguage = "de-CH");
        ChartOps.Same("""{ "op": "setColorMap", "target": "@", "map": "master" }""", static chart => chart.ColorMapOverride = null, prepare: static chart => chart.ColorMapOverride = PowerSharp.Themes.ColorMap.Inverted);
    }

    [TestMethod]
    [DataRow("\"editingLanguage\": \"no language\"", "PSA1602", "/editingLanguage")]
    [DataRow("\"editingLanguage\": 7", "PSA3805", "/editingLanguage")]
    public void AWrongOption_IsRefused(string member, string code, string path)
    {
        _ = ChartOps.Refused(Options(member), code, path);
    }

    [TestMethod]
    public void WhatAKindDoesNotHave_IsRefused()
    {
        _ = ChartOps.Refused(Series("\"pictureOptions\": { \"format\": \"stack\" }"), "PSA1606", "/pictureOptions", ChartVariant.Line);
        _ = ChartOps.Refused(Point("\"bubble3D\": true"), "PSA1606", "/bubble3D");
        _ = ChartOps.Refused(Labels("\"calloutShape\": \"noShape\""), "PSA1602", "/calloutShape");
        _ = ChartOps.Refused(Title.Replace("\"T\"", "\"T\", \"sidePosition\": \"left\"", StringComparison.Ordinal), "PSA1606", "/sidePosition");
        _ = ChartOps.Refused(Legend.Replace("true", "true, \"sideAlignment\": \"center\"", StringComparison.Ordinal), "PSA1606", "/sideAlignment");
        _ = ChartOps.Refused(Options("\"editingLanguage\": \"en-US\""), "PSA1617", "/editingLanguage", ChartVariant.Waterfall);
        _ = ChartOps.Refused(Place("/plotArea", """{ "x": 0.1, "xMode": "middle" }"""), "PSA1614", "/layout");
        _ = ChartOps.Refused(Extended("\"cultureRegion\": \"<x>\""), "PSA1602", "/cultureRegion", ChartVariant.RegionMap);
    }

    [TestMethod]
    public void TheParts_HaveRefsThatResolve()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        Applied(deck, string.Join(", ", Title, AxisTitle, Legend, Values, Table));
        JsonElement parts = ChartViewJson.Of(ChartOps.ChartOf(deck), DetailLevel.Style).GetProperty("parts");
        string chart = ElementRef.Of(ChartOps.ChartOf(deck)).ToString();
        string[] refs = [.. parts.EnumerateArray().Select(static part => part.GetProperty("ref").GetString()!)];

        Assert.AreEqual("|/plotArea|/title|/axis:value/title|/legend|/series:0/dataLabels|/dataTable", string.Join("|", refs.Select(one => one[chart.Length..])));
        Applied(deck, """{ "op": "setFill", "targets": """ + JsonSerializer.Serialize(refs) + ", \"fill\": \"accent6\" }");
        parts = ChartViewJson.Of(ChartOps.ChartOf(deck), DetailLevel.Style).GetProperty("parts");
        Assert.AreEqual(7, parts.GetArrayLength());
        Assert.IsTrue(parts.EnumerateArray().All(static part => part.GetProperty("fill").GetProperty("color").GetProperty("theme").GetString() == "accent6"));
    }

    [TestMethod]
    public void TheFormatOfParts_IsThatOfTheTypedApi()
    {
        ChartOps.Same(
            Fill("", "\"#FF0000\"") + ", " + Line("/plotArea", """{ "width": "2pt", "color": "accent1" }""") + ", " + Effects("/legend", """{ "glow": { "radius": "6pt", "color": "#FF0000" } }""") + ", " + Fill("/title", "\"none\""),
            static chart =>
            {
                chart.Format.Fill = new SolidFill(ColorSpec.FromHex("#FF0000"));
                chart.PlotArea.Format.Line = (chart.PlotArea.Format.Line ?? new LineProperties()) with { Width = Length.FromPoints(2), Fill = PowerSharp.Formatting.Fill.Solid(ColorSpec.FromScheme(ThemeColorName.Accent1)) };
                chart.Legend!.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("#FF0000"), Length.FromPoints(6)));
                chart.Title!.Format.Fill = PowerSharp.Formatting.Fill.None;
            },
            prepare: static chart =>
            {
                _ = chart.SetTitle("T");
                _ = chart.ShowLegend(LegendPosition.Bottom);
            });
        ChartOps.Same(Fill("/plotArea", "\"inherit\""), static chart => chart.PlotArea.Format.Fill = null, prepare: static chart => chart.PlotArea.Format.Fill = PowerSharp.Formatting.Fill.Solid(ColorSpec.FromHex("#FF0000")));
    }

    [TestMethod]
    public void APicture_FillsAPart()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        string picture = Convert.ToBase64String(PowerSharp.Tests.Pictures.PictureDeck.Png(5, 5));
        Applied(deck, Fill("/plotArea", "{ \"type\": \"picture\", \"image\": \"data:image/png;base64," + picture + "\" }"));
        using Presentation loaded = ChartOps.Load(ChartDeck.Save(deck));
        Assert.IsInstanceOfType<PictureFill>(ChartOps.ChartOf(loaded).PlotArea.Format.Fill);
        string read = Read(loaded, "parts/chart.plotArea/fill");
        StringAssert.Contains(read, "\"image:", StringComparison.Ordinal);
        byte[] before = ChartDeck.Save(ChartOps.Load(ChartDeck.Save(deck)));
        Applied(loaded, Fill("/plotArea", read));
        CollectionAssert.AreEqual(before, ChartDeck.Save(loaded));
    }

    // What the operations of a part take is what setFill takes with its ref.
    [TestMethod]
    [DataRow(ChartVariant.ClusteredColumn, "setSeriesFormat", "/series:0", "\"fill\": %", "/series:0")]
    [DataRow(ChartVariant.ClusteredColumn, "setPointFormat", "/series:0/point:1", "\"fill\": %", "/series:0/point:1")]
    [DataRow(ChartVariant.ClusteredColumn3D, "setView3D", "", "\"floor\": { \"fill\": % }", "/floor")]
    [DataRow(ChartVariant.Line, "setChartLines", "", "\"group\": 0, \"upDownBars\": { \"upFill\": % }", "/upBars")]
    public void APicture_IsTakenByTheOperationOfThePart(ChartVariant type, string operation, string target, string members, string part)
    {
        string picture = "{ \"type\": \"picture\", \"mode\": \"tile\", \"image\": \"data:image/png;base64," + Convert.ToBase64String(PowerSharp.Tests.Pictures.PictureDeck.Png(5, 5)) + "\" }";
        string Of(string fill)
        {
            return Operation(operation, target, members.Replace("%", fill, StringComparison.Ordinal));
        }

        byte[] plain = ChartOps.Package(type);
        using Presentation expected = ChartOps.Load(plain);
        Applied(expected, Of("\"accent1\"") + ", " + Fill(part, picture));
        using Presentation deck = ChartOps.Load(plain);
        ViewRoundTripTests.AssertSchemaAccepts(Of(picture));
        Applied(deck, Of("\"accent1\"") + ", " + Of(picture));
        byte[] package = ChartDeck.Save(deck);
        CollectionAssert.AreEqual(ChartDeck.Save(expected), package);
        using Presentation loaded = ChartOps.Load(package);
        Assert.HasCount(1, loaded.Images);

        _ = ChartOps.Refused(Of(picture.Replace("tile", "cover", StringComparison.Ordinal)), "PSA3805", "/mode", type);
    }

    [TestMethod]
    public void APartWithoutTheFormat_IsRefused()
    {
        _ = ChartOps.Refused(Fill("/axis:value", "\"accent1\""), "PSA1008", "/targets/0");
        _ = ChartOps.Refused(Fill("/floor", "\"accent1\""), "PSA1008", "/targets/0");
        _ = ChartOps.Refused(Fill("/plotArea", "\"group\""), "PSA1008", "/targets/0");
        _ = ChartOps.Refused(Fill("/plotArea", "\"background\""), "PSA1008", "/targets/0");
        _ = ChartOps.Refused(Line("/workbook"), "PSA3804", "/targets/0");
        _ = ChartOps.Refused(Fill("/dataTable", "\"accent1\""), "PSA3803", "/targets/0");
        _ = ChartOps.Refused(Operation("setChartText", "", "\"bold\": true, \"font\": { \"size\": 12 }"), "PSA1602", "/font");
        _ = ChartOps.Refused(Operation("setChartText", "", "\"font\": { \"size\": 0 }"), "PSA3806", "/font/size");
        _ = ChartOps.Refused(Effects("/plotArea"), "PSA1009", "/targets/0", prepare: static chart => chart.PlotArea.Format.Effects = new EffectDag(new EffectContainer(), new EffectDagSource("<a:effectDag/>", []), isComplete: true));
    }

    private static string Fill(string part, string fill)
    {
        return Targets("setFill", part, "\"fill\": " + fill);
    }

    private static string Line(string part, string line = """{ "width": 12601, "color": "accent2", "dash": "dash" }""")
    {
        return Targets("setLine", part, "\"line\": " + line);
    }

    private static string Effects(string part, string effects = """{ "glow": { "radius": 50001, "color": "accent2 alpha(40%)" } }""")
    {
        return Targets("setEffects", part, "\"effects\": " + effects);
    }

    private static string Targets(string name, string part, string member)
    {
        return "{ \"op\": \"" + name + "\", \"targets\": [ \"@" + part + "\" ], " + member + " }";
    }

    private static string Options(string member)
    {
        return Operation("setChartOptions", "", member);
    }

    private static string Series(string member)
    {
        return Operation("setSeriesFormat", "/series:0", member);
    }

    private static string Point(string member)
    {
        return Operation("setPointFormat", "/series:0/point:1", member);
    }

    private static string View3D(string member)
    {
        return Operation("setView3D", "", member);
    }

    private static string Labels(string member)
    {
        return Operation("setDataLabels", "/series:0", member);
    }

    private static string Axis(string member)
    {
        return Operation("setAxis", "/axis:category", member);
    }

    private static string Extended(string member)
    {
        return Operation("setChartExOptions", "", member);
    }

    private static string Place(string part, string layout)
    {
        return Operation("setChartLayout", part, "\"layout\": " + layout);
    }

    private static string Operation(string name, string part, string member)
    {
        return "{ \"op\": \"" + name + "\", \"target\": \"@" + part + "\", " + member + " }";
    }

    private static void Applied(Presentation deck, string operations)
    {
        ApplyResult result = ChartOps.Apply(deck, operations);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, operations + ": " + ChartOps.Errors(result));
    }

    private static string Read(Presentation deck, string path)
    {
        JsonElement value = ChartViewJson.Of(ChartOps.ChartOf(deck), DetailLevel.Full);
        foreach (string step in path.Split('/'))
        {
            // A part is found by the end of its ref, with a dot for each slash.
            JsonElement? next = value.ValueKind != JsonValueKind.Array ? (value.TryGetProperty(step, out JsonElement member) ? member : null)
                : int.TryParse(step, System.Globalization.CultureInfo.InvariantCulture, out int index) ? (index < value.GetArrayLength() ? value[index] : null)
                : value.EnumerateArray().Where(item => item.GetProperty("ref").GetString()!.EndsWith("/" + step.Replace('.', '/'), StringComparison.Ordinal)).Select(static item => (JsonElement?)item).FirstOrDefault();
            Assert.IsNotNull(next, path + " is not in the view: " + value.GetRawText());
            value = next.Value;
        }

        return value.GetRawText();
    }

    private sealed record Case(string Name, ChartVariant Type, string Set, string Path, string Back, string? Before = null);
}
