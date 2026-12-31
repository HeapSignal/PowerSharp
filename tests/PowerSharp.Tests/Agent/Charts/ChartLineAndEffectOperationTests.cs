// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>The lines of an axis and of its gridlines in <c>setAxis</c>, and the effects of series and points.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-428")]
public sealed class ChartLineAndEffectOperationTests
{
    private static readonly ColorSpec s_red = ColorSpec.FromHex("#FF0000");

    private static ChartAxis Value(Chart chart)
    {
        return chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
    }

    [TestMethod]
    public void SetAxis_SetsTheLinesOfTheAxisAndItsGridlines()
    {
        ChartOps.Same(
            """{ "op": "setAxis", "target": "@/axis:value", "line": "none", "majorGridlines": { "width": "0.5pt", "color": "#FF0000" }, "minorGridlines": { "color": "#FF0000", "dash": "dash" } }""",
            static chart =>
            {
                ChartAxis axis = Value(chart);
                axis.SetGridlines(major: true, minor: true);
                axis.Format.Line = axis.Format.Line! with { Fill = Fill.None };
                axis.MajorGridlines!.Format.Line = axis.MajorGridlines.Format.Line! with { Width = Length.FromPoints(0.5), Fill = new SolidFill(s_red) };
                axis.MinorGridlines!.Format.Line = new LineProperties(fill: new SolidFill(s_red), dash: LineDash.Preset(PresetLineDash.Dash));
            });
    }

    [TestMethod]
    public void SetAxis_StillTakesBooleansForGridlines()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(prepare: static chart =>
        {
            Value(chart).SetGridlines(major: true, minor: false);
            Value(chart).MajorGridlines!.Format.Line = new LineProperties(Length.FromPoints(3));
        }));

        ApplyResult shown = ChartOps.Apply(deck, """{ "op": "setAxis", "target": "@/axis:value", "majorGridlines": true, "minorGridlines": true }""");
        Assert.AreEqual(ApplyStatus.Applied, shown.Status, ChartOps.Errors(shown));
        ChartAxis axis = Value(ChartOps.ChartOf(deck));
        Assert.AreEqual(Length.FromPoints(3), axis.MajorGridlines!.Format.Line!.Width, "true keeps the line of gridlines that are there.");
        Assert.IsNull(axis.MinorGridlines!.Format.Line);

        ApplyResult hidden = ChartOps.Apply(deck, """{ "op": "setAxis", "target": "@/axis:value", "majorGridlines": false, "minorGridlines": null }""");
        Assert.AreEqual(ApplyStatus.Applied, hidden.Status, ChartOps.Errors(hidden));
        axis = Value(ChartOps.ChartOf(deck));
        Assert.IsNull(axis.MajorGridlines);
        Assert.IsNotNull(axis.MinorGridlines, "null is like a member that is left out.");
    }

    [TestMethod]
    public void SetAxis_RefusesAWrongLine()
    {
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "line": { "width": "2000pt" } }""", "PSA1005", "/line/width");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "majorGridlines": { "colour": "accent1" } }""", "PSA3805", "/majorGridlines/colour");
        _ = ChartOps.Refused("""{ "op": "setAxis", "target": "@/axis:value", "minorGridlines": 1 }""", "PSA3805", "/minorGridlines");
    }

    [TestMethod]
    public void SetSeriesFormatAndSetPointFormat_SetEffects()
    {
        ChartOps.Same(
            """
            { "op": "setSeriesFormat", "target": "@/series:0", "effects": { "glow": { "radius": "6pt", "color": "#FF0000" } } },
            { "op": "setPointFormat", "target": "@/series:0/point:1", "effects": { "softEdge": { "radius": "2pt" } } }
            """,
            static chart =>
            {
                chart.Series[0].Format.Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(6)));
                chart.Series[0].GetOrCreatePointFormat(1).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(2)));
            });
    }

    [TestMethod]
    public void EffectsThatAreNotNamed_Stay()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(prepare: static chart => chart.Series[0].Format.Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(6)))));

        _ = ChartOps.Apply(deck, """{ "op": "setSeriesFormat", "target": "@/series:0", "effects": { "softEdge": { "radius": "2pt" } } }""");
        var both = (EffectList)ChartOps.ChartOf(deck).Series[0].Format.Effects!;
        Assert.IsNotNull(both.Glow);
        Assert.IsNotNull(both.SoftEdge);

        _ = ChartOps.Apply(deck, """{ "op": "setSeriesFormat", "target": "@/series:0", "effects": "inherit" }""");
        Assert.IsNull(ChartOps.ChartOf(deck).Series[0].Format.Effects);
    }

    [TestMethod]
    public void WrongEffects_AreRefused()
    {
        _ = ChartOps.Refused("""{ "op": "setSeriesFormat", "target": "@/series:0", "effects": "sparkle" }""", "PSA3805", "/effects");
        _ = ChartOps.Refused(
            """{ "op": "setSeriesFormat", "target": "@/series:0", "effects": { "softEdge": { "radius": "2pt" } } }""", "PSA1009", "/effects",
            prepare: static chart => chart.Series[0].Format.Effects = new EffectDag(new EffectContainer(), new EffectDagSource("<a:effectDag xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"/>", []), isComplete: true));
    }

    [TestMethod]
    public void TheView_ShowsLinesAndEffects()
    {
        Chart chart = ChartViewJson.Sample();
        ChartAxis axis = Value(chart);
        axis.SetGridlines(major: true, minor: true);
        axis.Format.Line = null;
        JsonElement plain = ChartViewJson.Of(chart, DetailLevel.Style).GetProperty("axes")[1];
        Assert.IsFalse(plain.TryGetProperty("line", out _) || plain.TryGetProperty("minorGridlines", out _), "Lines of the chart style are left out.");

        axis.Format.Line = new LineProperties(fill: Fill.None);
        axis.MajorGridlines!.Format.Line = new LineProperties(Length.FromPoints(2), fill: new SolidFill(s_red));
        chart.Series[0].Format.Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(6)));
        chart.Series[0].GetOrCreatePointFormat(1).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(2)));

        JsonElement view = ChartViewJson.Of(chart, DetailLevel.Style);
        JsonElement shown = view.GetProperty("axes")[1];
        Assert.AreEqual("none", shown.GetProperty("line").GetProperty("type").GetString());
        Assert.AreEqual(2, shown.GetProperty("majorGridlines").GetProperty("width").GetDouble());
        Assert.AreEqual("glow", view.GetProperty("series")[0].GetProperty("effects")[0].GetProperty("type").GetString());
        Assert.AreEqual("softEdge", view.GetProperty("points")[0].GetProperty("effects")[0].GetProperty("type").GetString());
        Assert.IsFalse(ChartViewJson.Of(chart, DetailLevel.Layout).GetProperty("axes")[1].TryGetProperty("line", out _));
    }
}
