// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Charts;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

/// <summary>Edits of maps that need outlines the chart does not have, and outlines of the caller (T37.03.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-008")]
[Requirement("SR-CHM-107")]
public sealed class MapChartGeodataGuardTests
{
    private const string Alternatives = "Alternatives: Map charts load, save and render from their cached geography; New regions need caller-supplied geometry.";

    private static readonly RegionGeometry s_canada = Square("Canada", -120, 50);
    private static readonly RegionGeometry s_india = Square("India", 75, 15);

    [TestMethod]
    public void AMapWithoutOutlines_TakesEveryEdit()
    {
        Chart chart = NewMap();
        RegionMapSettings map = MapOf(chart);

        map.Area = RegionMapArea.State;
        _ = chart.Series[0].AddPoint("Spain", 3);

        Assert.IsNull(map.Cache);
        Assert.AreEqual((RegionMapArea.State, 3), (map.Area, chart.Series[0].Categories.PointCount));
    }

    [TestMethod]
    public void AnotherArea_NeedsOutlinesOfItsRegions()
    {
        Chart chart = NewMap();
        RegionMapSettings map = MapOf(chart);
        map.SetGeometry("Test", RegionMapArea.CountryRegion, [s_canada, s_india]);

        // Countries are what the outlines are of, and the regions with data are always there.
        map.Area = RegionMapArea.World;
        map.Area = RegionMapArea.DataOnly;
        map.Area = RegionMapArea.CountryRegionList;
        map.Projection = RegionMapProjection.Robinson;
        AssertRefused("The map has no outlines for the area State", () => map.Area = RegionMapArea.State);
        Assert.AreEqual(RegionMapArea.CountryRegionList, map.Area);

        map.SetGeometry("Test", RegionMapArea.State, [Square("Canada", 0, 0), Square("India", 9, 9)]);
        Assert.AreEqual(RegionMapArea.State, map.Area);
        AssertRefused("The map has no outlines for the area World", () => map.Area = RegionMapArea.World);
    }

    // Nobody can read the binary form, so that nobody can tell what is in it.
    [TestMethod]
    public void OutlinesInTheBinaryForm_AreOfTheRegionsOfTheFile()
    {
        const string Cache = "<cx:geoCache provider=\"{E9337A44-BEBE-4D9F-B70C-5C5E7DAFC167}\"><cx:binary>1HpZ</cx:binary></cx:geoCache>";
        const string Layout = "<cx:layoutPr><cx:geography viewedRegionType=\"state\" cultureLanguage=\"en-US\" cultureRegion=\"US\" attribution=\"\">" + Cache + "</cx:geography></cx:layoutPr>";
        using Presentation presentation = Formats.Pptx.Charts.ChartExText.Deck(Formats.Pptx.Charts.ChartExText.Space(Formats.Pptx.Charts.ChartExText.Series("regionMap", after: Layout))).Load();
        Chart chart = Formats.Pptx.Charts.ChartDeck.FrameOf(presentation).Chart;
        RegionMapSettings map = MapOf(chart);

        AssertRefused("The map has no outlines for the area County", () => map.Area = RegionMapArea.County);
        AssertRefused("The map has no outline of the region \"c\"", () => chart.Series[0].Categories.SetLiterals([ChartValue.FromText("a"), ChartValue.FromText("c")]));
        Assert.AreEqual("a,b", DataCharts.Text(chart.Series[0].Categories));

        chart.Series[0].Categories.SetLiterals([ChartValue.FromText("b")]);
        Assert.AreEqual("b", DataCharts.Text(chart.Series[0].Categories));
        Assert.Contains(Cache, Formats.Pptx.Charts.ChartExText.Write(chart));
    }

    [TestMethod]
    public void ANewRegion_NeedsAnOutline()
    {
        Chart chart = NewMap();
        MapOf(chart).SetGeometry("Test", RegionMapArea.World, [s_canada, s_india, Square("Spain", -4, 40), new RegionGeometry("Türkiye", Square("x", 35, 39).Rings) { Id = "tr" }]);

        _ = chart.Series[0].AddPoint("SPAIN", 3);
        AssertRefused("The map has no outline of the region \"France\"", () => chart.Series[0].AddPoint("France", 4));

        Assert.AreEqual("Canada,India,SPAIN", DataCharts.Text(chart.Series[0].Categories));
        Assert.AreEqual("1,2,3", DataCharts.Text(chart.Series[0].ColorValues ?? chart.Series[0].Values));
        chart.Series[0].SetValues([5, 6, 7]);
    }

    [TestMethod]
    public void OutlinesOfTheCaller_AreInTheFile()
    {
        Chart chart = NewMap();
        MapOf(chart).SetGeometry("Test & Co", RegionMapArea.Automatic, [s_canada, new RegionGeometry("India", [.. s_india.Rings, .. Square("x", 76, 16).Rings]) { Id = "in" }], "Outlines: Test");

        RegionMapSettings map = MapOf(DataCharts.Reload(chart));

        Assert.AreEqual(("Test & Co", false, "Outlines: Test", RegionMapArea.Automatic), (map.Cache!.Provider, map.Cache.IsBinary, map.Attribution, map.Area));
        using var reader = new StreamReader(map.Presentation!.Blobs.Get(map.Cache.Content).OpenRead(), Encoding.UTF8);
        string content = reader.ReadToEnd();
        Assert.Contains("entityName=\"Canada\" entityId=\"1\" east=\"-119\" west=\"-120\" north=\"51\" south=\"50\"", content);
        Assert.Contains("entityType=\"Region\" entityId=\"in\"", content);
        Assert.Contains("numPoints=\"8\"", content);
    }

    [TestMethod]
    public void SetGeometry_IsOneChange()
    {
        Chart chart = NewMap();
        RegionMapSettings map = MapOf(chart);
        map.SetGeometry("First", RegionMapArea.World, [s_canada, s_india], "a");
        GeoCacheBlob first = map.Cache!;

        PresentationHistory history = chart.Presentation!.EnableHistory(HistoryOptions.Default);
        long version = chart.Presentation.Version;
        map.SetGeometry("Second", RegionMapArea.State, [s_canada], "b");
        Assert.AreEqual(version + 1, chart.Presentation.Version);
        Assert.AreEqual("Second", map.Cache!.Provider);

        Assert.IsNotNull(history.Undo());
        Assert.AreEqual((first, RegionMapArea.World, "a"), (map.Cache, map.Area, map.Attribution));
    }

    [TestMethod]
    public void WrongOutlines_AreRefused()
    {
        RegionMapSettings map = MapOf(NewMap());

        _ = Assert.ThrowsExactly<ArgumentException>(() => map.SetGeometry("p", RegionMapArea.World, []));
        _ = Assert.ThrowsExactly<ArgumentException>(() => map.SetGeometry("p", RegionMapArea.World, [null!]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => map.SetGeometry(" ", RegionMapArea.World, [s_india]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => map.SetGeometry("p", RegionMapArea.World, [s_india, new RegionGeometry("a", s_india.Rings) { Id = "1" }]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => map.SetGeometry("\u0001", RegionMapArea.World, [s_india]));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.SetGeometry("p", (RegionMapArea)99, [s_india]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new RegionGeometry("a", []));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new RegionGeometry("a", [[new GeoPoint(0, 0), new GeoPoint(1, 1)]]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new RegionGeometry("a", [[new GeoPoint(0, 0), new GeoPoint(1, 1), new GeoPoint(91, 1)]]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new RegionGeometry("a", [[new GeoPoint(0, 0), new GeoPoint(1, 1), new GeoPoint(1, double.NaN)]]));
        Assert.IsNull(map.Cache);
        Assert.AreEqual(RegionMapArea.Automatic, map.Area);
    }

    [TestMethod]
    [Requirement("FR-CMP-091")]
    public void AnOperation_FailsWithTheCodeOfTheRegister()
    {
        Chart chart = NewMap();
        MapOf(chart).SetGeometry("Test", RegionMapArea.World, [s_canada, s_india]);

        _ = ChartOps.Refused("""{ "op": "setChartExOptions", "target": "@", "area": "state" }""", "PSA3702", "", deckBytes: Formats.Pptx.Charts.ChartDeck.Save(chart.Presentation!));
    }

    private static Chart NewMap()
    {
        return DataCharts.New(ChartVariant.RegionMap, new NewChartData(["Canada", "India"], [new("People", [1, 2])]));
    }

    private static RegionMapSettings MapOf(Chart chart)
    {
        return (RegionMapSettings)chart.Series[0].Extended!;
    }

    // A degree wide and high.
    private static RegionGeometry Square(string name, double west, double south)
    {
        return new RegionGeometry(name, [[new GeoPoint(south, west), new GeoPoint(south, west + 1), new GeoPoint(south + 1, west + 1), new GeoPoint(south + 1, west)]]);
    }

    private static void AssertRefused(string head, Action edit)
    {
        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(edit);
        Assert.AreEqual("PSA3702", exception.Code.ToString());
        Assert.AreEqual(head + ", and PowerSharp gets none from a map service. " + Alternatives, exception.Message);
    }
}
