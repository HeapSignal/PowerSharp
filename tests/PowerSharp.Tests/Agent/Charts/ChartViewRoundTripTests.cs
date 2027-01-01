// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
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
    ];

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

        Applied(deck, one.Back.Replace("%", read, StringComparison.Ordinal));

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
            bool found = value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() > int.Parse(step, System.Globalization.CultureInfo.InvariantCulture) : value.TryGetProperty(step, out _);
            Assert.IsTrue(found, path + " is not in the view: " + value.GetRawText());
            value = value.ValueKind == JsonValueKind.Array ? value[int.Parse(step, System.Globalization.CultureInfo.InvariantCulture)] : value.GetProperty(step);
        }

        return value.GetRawText();
    }

    private sealed record Case(string Name, ChartVariant Type, string Set, string Path, string Back, string? Before = null);
}
