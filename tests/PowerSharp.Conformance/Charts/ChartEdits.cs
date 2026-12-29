// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Charts;

/// <summary>Decks with new and edited charts for the suites of S16.02. Each is made with a fixed clock, so that it is the same everywhere.</summary>
internal static class ChartEdits
{
    /// <summary>Gets the saved decks by their name.</summary>
    public static IReadOnlyDictionary<string, Func<byte[]>> All { get; } = new SortedDictionary<string, Func<byte[]>>(StringComparer.Ordinal)
    {
        ["categories"] = static () => Edit(ChartVariant.Line, static chart =>
        {
            chart.Data.Categories.Insert(1, "between");
            chart.Data.Categories.RemoveAt(0);
            chart.Series[1].SetValues([4, null, 6]);
        }),
        ["dates"] = static () => Edit(ChartVariant.Area, static chart => chart.Data.Categories.SetDates([new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1)])),
        ["extended-hierarchy"] = static () => Edit(ChartVariant.Treemap, static chart => _ = chart.Series[0].AddPoint(["Fruit"], 5)),
        ["extended-map"] = static () => Edit(ChartVariant.RegionMap, static chart =>
        {
            chart.Data.Categories.Set(["Canada", "India", "Spain"]);
            RegionGeometry[] regions = [Square("Canada", -120, 50), Square("India", 75, 15), Square("Spain", -4, 40)];
            var map = (RegionMapSettings)chart.Series[0].Extended!;
            map.SetGeometry("Test", RegionMapArea.CountryRegionList, regions, "Outlines: test");
            map.ValueColors = new ValueColorScale(ColorSpec.FromSrgb(250, 250, 250), null, ColorSpec.FromSrgb(20, 40, 90), default, null, default);
        }),
        ["extended-waterfall"] = static () => Edit(ChartVariant.Waterfall, static chart => ((WaterfallSettings)chart.Series[0].Extended!).SetSubtotal(2, true)),
        ["formats"] = static () => Edit(ChartVariant.ClusteredColumn, static chart =>
        {
            _ = chart.SetTitle("Türkiye İstanbul ﬁ");
            _ = chart.ShowLegend(LegendPosition.Bottom);
            chart.Series[0].GetOrCreateDataLabels().ShowValue = true;
            chart.Series[0].GetOrCreatePointFormat(1).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 30, 30));
            _ = chart.Series[1].AddTrendline(TrendlineKind.Linear);
            _ = chart.Series[1].SetErrorBars(ErrorBarDirection.Y, ErrorAmountKind.Percentage, 12.5);
        }),
        ["presets"] = Presets,
        ["scatter"] = static () => Edit(ChartVariant.Bubble, static chart => _ = chart.Series[0].AddPoint(1.25, 1e-7, 3)),
        ["series"] = static () => Edit(ChartVariant.ClusteredColumn, static chart =>
        {
            DataSeries added = chart.Data.AddSeries("Added", [0.1, 1234567.891, -1e-5]);
            _ = chart.Data.InsertSeries(0, "First", [1, 2, 3]);
            chart.Data.MoveSeries(added, 0);
            chart.Data.RemoveSeries(chart.Series[2]);
        }),
        ["type"] = static () => Edit(ChartVariant.ClusteredColumn, static chart =>
        {
            _ = chart.SetType(ChartVariant.LineWithMarkers);
            chart.Series[1].SetType(ChartVariant.ClusteredColumn, AxisGroup.Secondary);
        }),
        ["user-shapes"] = static () => Edit(ChartVariant.Pie, static chart =>
        {
            ChartUserShapes drawing = chart.GetOrCreateUserShapes();
            VectorShape note = drawing.Shapes.AddTextBox(default, "Best quarter");
            drawing.SetAnchor(note, new ChartShapeAnchor(ChartShapeAnchorKind.RelativeSize, 0.1, 0.1, 0.4, 0.2, null, null));
        }),
        ["workbook"] = static () => Edit(ChartVariant.ClusteredBar, static chart =>
        {
            chart.Data.GetWorkbook().GetCell("Sheet1!B2").SetValue(42.5);
            _ = chart.Data.Refresh();
        }),
    };

    /// <summary>Runs one of <see cref="All"/>.</summary>
    /// <param name="name">Its name in UTF-8, as an input of the determinism harness.</param>
    /// <returns>The deck.</returns>
    public static byte[] Run(byte[] name)
    {
        return All[System.Text.Encoding.UTF8.GetString(name)]();
    }

    /// <summary>Makes a deck with a new chart.</summary>
    /// <param name="type">The type of the chart.</param>
    public static byte[] Create(ChartVariant type)
    {
        using Presentation presentation = Create(deck => Add(deck, type));
        return ChartScenarios.Save(presentation);
    }

    // Saved, loaded and edited, so that the edit is one of a file.
    private static byte[] Edit(ChartVariant type, Action<Chart> edit)
    {
        using var presentation = Presentation.Load(new MemoryStream(Create(type)), new PowerSharp.LoadOptions { TimeProvider = new TestClock() });
        edit(ChartScenarios.ChartOf(presentation));
        return ChartScenarios.Save(presentation);
    }

    private static byte[] Presets()
    {
        using Presentation presentation = Create(static deck =>
        {
            foreach (ChartVariant type in ChartTypes.All.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown)))
            {
                Add(deck, type);
            }
        });
        return ChartScenarios.Save(presentation);
    }

    private static Presentation Create(Action<Presentation> fill)
    {
        var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        fill(presentation);
        return presentation;
    }

    private static void Add(Presentation presentation, ChartVariant type)
    {
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes
            .AddChart(type, new Rect2D(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(400), Length.FromPoints(300)));
    }

    private static RegionGeometry Square(string name, double west, double south)
    {
        return new RegionGeometry(name, [[new GeoPoint(south, west), new GeoPoint(south, west + 1), new GeoPoint(south + 1, west + 1), new GeoPoint(south + 1, west)]]);
    }
}
