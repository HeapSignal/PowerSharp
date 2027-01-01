// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.DocsPlayground;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.DocsSite.Tests;

/// <summary>JSON operations written from a finished deck: they make the same deck again, and they look as a person writes them.</summary>
[TestClass]
[DoNotParallelize]
public sealed class OperationsWriterTests
{
    [TestMethod]
    public void Shapes_WithTheSameLook_ShareTheirFormat_AndHaveTellingNames()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            foreach (int x in (int[])[100, 300])
            {
                VectorShape dot = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x, 200, 80, 80));
                dot.Format.Fill = Fill.Solid(ColorSpec.FromHex("FF6B35"));
                dot.Format.Line = new LineProperties { Fill = Fill.None };
            }
        });

        AssertEqual(twin);
        Assert.AreEqual(
            """
            {
              "ops": [
                { "op": "addSlide", "layout": { "type": "blank" }, "as": "slide" },
                { "op": "addShape", "parent": "$slide", "kind": "vectorShape", "preset": "ellipse", "as": "ellipse1",
                  "bounds": { "x": "100px", "y": "200px", "width": "80px", "height": "80px" } },
                { "op": "addShape", "parent": "$slide", "kind": "vectorShape", "preset": "ellipse", "as": "ellipse2",
                  "bounds": { "x": "300px", "y": "200px", "width": "80px", "height": "80px" } },
                { "op": "setFill", "targets": ["$ellipse1", "$ellipse2"], "fill": "#FF6B35" },
                { "op": "setLine", "targets": ["$ellipse1", "$ellipse2"], "line": "none" }
              ]
            }
            """.ReplaceLineEndings("\n").Trim(),
            twin.Operations.ReplaceLineEndings("\n").Trim());
    }

    [TestMethod]
    public void Text_KeepsItsRuns_ItsParagraphsAndItsLevels()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(60, 60, 600, 300), "One big word\nsmall");
            Paragraph first = box.TextBody!.Paragraphs[0];
            first.Properties.Alignment = ParagraphAlignment.Center;
            first.Runs.First().Properties.Size = Length.FromPoints(40);
            box.TextBody.Paragraphs[1].Properties.Level = 1;
            box.TextBody.Paragraphs[1].Runs.First().Properties.Bold = true;
        });

        AssertEqual(twin);
        Assert.Contains("\"text\": \"One big word\\nsmall\"", twin.Operations.Replace("\": [\"", "\": \"", StringComparison.Ordinal));
        Assert.AreEqual("oneBigWord", (string?)Operation(twin, "addShape")["as"]);
    }

    [TestMethod]
    public void Table_WithACommonFormat_HasOneRange()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            Table table = slide.Shapes.Shapes.AddTableFromData((string[][])[["Food", "Days"], ["Soup", "94"], ["Salad", "3"]], Box(60, 60, 600, 240));
            foreach (TableCell cell in table.Rows.SelectMany(static r => r.Cells))
            {
                cell.Format.Fill = Fill.Solid(ColorSpec.FromHex("13263A"));
            }
        });

        AssertEqual(twin);
        JsonNode format = Assert.ContainsSingle(Operations(twin).Where(static o => (string?)o["op"] == "setCellFormat"));
        Assert.AreEqual((3, 2), ((int)format["range"]!["rowSpan"]!, (int)format["range"]!["columnSpan"]!));
    }

    [TestMethod]
    public void Animations_ComeAtTheEndOfTheSlide_WithTheirTimes()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            VectorShape one = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(60, 60, 100, 100)), two = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(260, 60, 100, 100));
            AnimationSequence sequence = slide.GetOrCreateTiming().MainSequence;
            _ = sequence.AddEffect(two, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(1.25) });
            _ = sequence.AddEffect(one, EffectPresets.Resolve(AnimationPreset.FloatUp), EffectTrigger.WithPrevious, new EffectOptions { Delay = TimeSpan.FromSeconds(0.4) });
        });

        AssertEqual(twin);
        JsonNode[] last = [.. Operations(twin).TakeLast(2)];
        Assert.AreEqual(("$rect2", 1250), ((string?)last[0]["target"], (int)last[0]["durationMs"]!));
        Assert.AreEqual(("$rect1", "withPrevious", 400), ((string?)last[1]["target"], (string?)last[1]["trigger"], (int)last[1]["delayMs"]!));
    }

    [TestMethod]
    public void Diagram_NamesItsNodesByKeysThatStayTheSame()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            DiagramShape frame = slide.Shapes.Shapes.AddSmartArt(Box(60, 60, 900, 400), SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new("Plan"), new("Build")] });
            frame.Diagram.Nodes[1].Text.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(30);
        });

        AssertEqual(twin);
        Assert.Contains("/node:", Operation(twin, "formatText")["target"]!.ToString());
    }

    [TestMethod]
    public void WhatNoOperationCanSay_IsAProblem_AndADifference()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(60, 60, 600, 100), "Sunset");
            box.TextBody!.Properties.Text3D = new Text3DSpec.Extruded(new Shape3D(null, Length.FromPoints(20), null, null, null, null, null, null));
        });

        Assert.Contains("TextBox 1: the 3D of the text", Assert.ContainsSingle(twin.Problems));
    }

    [TestMethod]
    public void Text_KeepsItsFillOutlineAndEffects()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(60, 60, 600, 100), "Sunset");
            RunProperties run = box.TextBody!.Paragraphs[0].Runs.First().Properties;
            run.Fill = Fill.LinearGradient(Angle.Zero, new(Ratio.Zero, ColorSpec.FromHex("FF0000")), new(Ratio.One, ColorSpec.FromHex("0000FF")));
            run.Outline = new LineProperties(Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromHex("13263A")));
            run.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("FF6B35"), Length.FromPoints(8)));
        });

        AssertEqual(twin);
        JsonNode format = Operation(twin, "formatText")["format"]!;
        Assert.AreEqual(("gradient", "#13263A", "#FF6B35"), ((string?)format["fill"]!["type"], (string?)format["outline"]!["color"], (string?)format["effects"]!["glow"]!["color"]));
    }

    [TestMethod]
    public void BoxAndWhiskerChart_HasNoOptionThatItsFileCannotHold()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.BoxAndWhisker, Box(60, 60, 600, 300), new NewChartData(["a", "a", "a", "b", "b", "b"], [new NewChartSeries("Minutes", [1, 2, 4, 3, 5, 9])])).Chart;
            chart.RemoveTitle();
            chart.HideLegend();
        });

        AssertEqual(twin);
        Assert.DoesNotContain("varyColors", twin.Operations);
    }

    [TestMethod]
    public void Chart_KeepsTheLinesOfItsAxes_TheEffectsOfItsSeries_AndHasNoTitle()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            Chart chart = slide.Shapes.Shapes.AddChart(ChartVariant.Pie, Box(60, 60, 200, 200)).Chart;
            chart.RemoveTitle();
            chart = slide.Shapes.Shapes.AddChart(ChartVariant.Line, Box(300, 60, 600, 400)).Chart;
            ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
            axis.SetGridlines(major: true, minor: true);
            axis.Format.Line = new LineProperties(Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromHex("13263A")));
            axis.MajorGridlines!.Format.Line = new LineProperties { Fill = Fill.Solid(ColorSpec.FromHex("FF6B35")) };
            chart.Series[0].Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("FF6B35"), Length.FromPoints(8)));
        });

        AssertEqual(twin);
        JsonNode axis = Operation(twin, "setAxis");
        Assert.AreEqual(("#13263A", "#FF6B35", true), ((string?)axis["line"]!["color"], (string?)axis["majorGridlines"]!["color"], (bool?)axis["minorGridlines"]));
        Assert.Contains("\"title\": null", twin.Operations);
        Assert.IsFalse(Operations(twin).Any(static o => (string?)o["op"] == "setChartTitle"));
    }

    [TestMethod]
    public void AnotherMaster_BecomesALayout()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            Presentation deck = slide.Presentation!;
            Paint(deck.Masters[0], PresetShape.Ellipse, "FF6B35");
            using var other = Presentation.Create();
            other.Masters[0].Background.SetFill(Fill.Solid(ColorSpec.FromHex("13263A")));
            Paint(other.Masters[0], PresetShape.Rectangle, "0E8C86");
            Slide source = other.Slides.Add(other.Layouts.First(static l => l.LayoutType == SlideLayoutKind.Blank));
            _ = deck.Importer.ImportSlides(other, [source], 1, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting });
            Assert.HasCount(2, deck.Masters);
        });

        AssertEqual(twin);
        Assert.AreEqual("Second design", (string?)Operation(twin, "addLayout")["name"]);
        Assert.AreEqual("$secondDesign", (string?)Operations(twin).Last(static o => (string?)o["op"] == "addSlide")["layout"]);

        static void Paint(SlideMaster master, PresetShape form, string color)
        {
            master.Shapes.Shapes.AddGeometry(form, Box(40, 40, 200, 200)).Format.Fill = Fill.Solid(ColorSpec.FromHex(color));
        }
    }

    [TestMethod]
    public void EffectsThatChangeAShape_AreEqual_WhenTheShapesWereMadeInAnotherOrder()
    {
        PlaygroundTwin twin = Twin(static slide =>
        {
            VectorShape[] shapes = [.. Enumerable.Range(0, 3).Select(i => slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(60 + (i * 300), 60, 200, 100)))];
            foreach (VectorShape shape in shapes)
            {
                shape.Format.Fill = Fill.Solid(ColorSpec.FromHex("FF6B35"));
                _ = slide.GetOrCreateTiming().MainSequence.AddEffect(
                    shape, EffectPresets.Resolve(AnimationPreset.GrowShrink, effectClass: EffectClass.Emphasis), EffectTrigger.WithPrevious, new EffectOptions { Amount = Ratio.FromPercent(60) });
                _ = slide.GetOrCreateTiming().MainSequence.AddEffect(
                    shape, EffectPresets.Resolve(AnimationPreset.ChangeFillColor, effectClass: EffectClass.Emphasis), EffectTrigger.WithPrevious, new EffectOptions());
            }

            slide.Shapes.Shapes.SendToBack(shapes[2]);
        });

        AssertEqual(twin);
    }

    private static PlaygroundTwin Twin(Action<Slide> build)
    {
        string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".pptx");
        using (var deck = Presentation.Create())
        {
            build(deck.Slides.Add(deck.Layouts.First(static l => l.LayoutType == SlideLayoutKind.Blank)));
            deck.Save(file);
        }

        string before = Environment.CurrentDirectory;
        string folder = Directory.CreateTempSubdirectory("operations").FullName;
        try
        {
            Environment.CurrentDirectory = folder;
            using Workbench bench = PlaygroundPages.NewWorkbench(Repository.Root), other = PlaygroundPages.NewWorkbench(Repository.Root);
            _ = bench.Apply("""{ "ops": [] }""", file);
            return PlaygroundTwins.Make(bench, other);
        }
        finally
        {
            Environment.CurrentDirectory = before;
            Directory.Delete(folder, recursive: true);
            File.Delete(file);
        }
    }

    private static void AssertEqual(PlaygroundTwin twin)
    {
        Assert.IsEmpty(twin.Problems, string.Join("\n", twin.Problems));
        Assert.IsEmpty(twin.Differences, string.Join("\n", twin.Differences) + "\n" + twin.Operations);
    }

    private static JsonNode[] Operations(PlaygroundTwin twin)
    {
        return [.. JsonNode.Parse(twin.Operations)!["ops"]!.AsArray().Select(static o => o!)];
    }

    private static JsonNode Operation(PlaygroundTwin twin, string name)
    {
        return Operations(twin).First(o => (string?)o["op"] == name);
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPixels(x), Length.FromPixels(y), Length.FromPixels(width), Length.FromPixels(height));
    }
}
