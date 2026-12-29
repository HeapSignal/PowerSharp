// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class GraphicEditInvariantTests
{
    private static readonly EffectPresetKey s_fade = EffectPresets.Resolve(AnimationPreset.Fade);

    private static readonly Rect2D s_bounds = new(Length.FromPoints(60), Length.FromPoints(40), Length.FromPoints(700), Length.FromPoints(400));

    [TestMethod]
    [Requirement("FR-ANI-255")]
    public void EditsOfTheTree_KeepTheEffectsOnTheirNodes()
    {
        using Presentation presentation = SmartArtBuildTests.Create(out Slide slide, out DiagramShape frame);
        IReadOnlyList<AnimationEffect> effects = slide.GetOrCreateTiming().MainSequence.AddEffects(frame, DiagramBuildKind.One, s_fade, EffectTrigger.OnClick);

        frame.Diagram.Nodes[1].Text.SetText("E");
        _ = frame.Diagram.Nodes[1].AddChild("F");
        frame.Diagram.Nodes[0].Children[1].Promote();

        Assert.AreEqual("A B C E", string.Join(' ', effects.Select(effect => SmartArtBuildTests.Name(slide, effect))));
        Assert.HasCount(4, slide.Timing!.MainSequence.Effects);
    }

    [TestMethod]
    [Requirement("FR-ANI-255")]
    public void ARemovedNode_TakesItsEffectWithIt_AndTheOthersKeepTheirTriggers()
    {
        using Presentation presentation = SmartArtBuildTests.Create(out Slide slide, out DiagramShape frame);
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        _ = sequence.AddEffects(frame, DiagramBuildKind.LevelAtOnce, s_fade, EffectTrigger.OnClick);

        frame.Diagram.Nodes[0].Children[0].Remove();

        // A c, D w, B c, C w: the effect of C came with the one that is gone, and now comes with the ones before.
        Assert.AreEqual("A OnClick, D WithPrevious, C WithPrevious", string.Join(", ", sequence.Effects.Select(effect => SmartArtBuildTests.Name(slide, effect) + " " + effect.Trigger)));
        Assert.IsTrue(slide.Timing!.IsCanonical);
        Assert.HasCount(1, slide.Timing.Builds);
    }

    // What the edits do to effects on parts of a chart: those whose part is still there resolve, and the others are dangling (PSL2005). PowerPoint opens and saves the same deck: corpus/animation/edits/README.md.
    [TestMethod]
    [Requirement("FR-ANI-255")]
    [DataRow("series-renamed", 3, 0)]
    [DataRow("series-added", 3, 0)]
    [DataRow("series-removed", 2, 1)]
    [DataRow("category-added", 4, 0)]
    [DataRow("category-removed", 3, 1)]
    [DataRow("values-changed", 4, 0)]
    [DataRow("elements-series-removed", 8, 4)]
    [DataRow("smartart-tree", 4, 0)]
    [DataRow("smartart-node-removed", 3, 0)]
    public void AnEditedGraphic_KeepsTheEffectsWhosePartsAreThere(string name, int resolved, int dangling)
    {
        using var again = Presentation.Load(MakeEditedDeck());
        Slide slide = again.Slides.Single(slide => slide.Name == name);

        TargetResolutionStatus[] states = [.. slide.Timing!.MainSequence.Effects.Select(effect => ((ShapeTarget)effect.Target!).Resolve(slide).Status)];

        Assert.AreEqual((resolved, dangling), (states.Count(static state => state == TargetResolutionStatus.Resolved), states.Count(static state => state != TargetResolutionStatus.Resolved)));
        Assert.IsNotEmpty(slide.Timing.Builds);
    }

    [TestMethod]
    [Requirement("FR-ANI-255")]
    public void TheEditedDeck_CanBeSavedAndHasNoFindings()
    {
        byte[] saved = MakeEditedDeck();

        using var again = Presentation.Load(saved);
        Assert.HasCount(9, again.Slides);
        SchemaAssert.Valid(saved);
        if (Environment.GetEnvironmentVariable("POWERSHARP_POWERPOINT_DECKS") is { Length: > 0 } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, "animated-graphics-edited.pptx"), saved);
        }
    }

    private static byte[] MakeEditedDeck()
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        AddChart("series-renamed", ChartBuildKind.Series, static frame => frame.Chart.Series[1].SetName("Renamed"));
        AddChart("series-added", ChartBuildKind.Series, static frame => _ = frame.Chart.Data.AddSeries("Added", [2, 3, 1, 4]));
        AddChart("series-removed", ChartBuildKind.Series, static frame => frame.Chart.Data.RemoveSeries(frame.Chart.Series[2]));
        AddChart("category-added", ChartBuildKind.Category, static frame => frame.Chart.Data.Categories.Insert(4, "Added"));
        AddChart("category-removed", ChartBuildKind.Category, static frame => frame.Chart.Data.Categories.RemoveAt(3));
        AddChart("values-changed", ChartBuildKind.Category, static frame => frame.Chart.Series[0].SetValues([9, 8, 7, 6]));
        AddChart("elements-series-removed", ChartBuildKind.SeriesElement, static frame => frame.Chart.Data.RemoveSeries(frame.Chart.Series[2]));
        AddDiagram("smartart-tree", DiagramBuildKind.One, static diagram =>
        {
            diagram.Nodes[1].Text.SetText("E");
            _ = diagram.Nodes[1].AddChild("F");
            diagram.Nodes[0].Children[1].Promote();
        });
        AddDiagram("smartart-node-removed", DiagramBuildKind.LevelAtOnce, static diagram => diagram.Nodes[0].Children[0].Remove());
        return BindingDecks.Save(presentation);

        void AddChart(string name, ChartBuildKind build, Action<ChartShape> edit)
        {
            Slide slide = AddSlide(name);
            ChartShape frame = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, s_bounds);
            while (frame.Chart.Series.Count > 0)
            {
                frame.Chart.Data.RemoveSeries(frame.Chart.Series[0]);
            }

            for (int i = 1; i <= 3; i++)
            {
                _ = frame.Chart.Data.AddSeries("S" + i, [i, i + 1, i + 2, i + 3]);
            }

            // The categories belong to the series, so they come after them.
            frame.Chart.Data.Categories.Set(["C1", "C2", "C3", "C4"]);
            _ = slide.GetOrCreateTiming().MainSequence.AddEffects(frame, build, s_fade, EffectTrigger.OnClick, animateBackground: false);
            edit(frame);
        }

        void AddDiagram(string name, DiagramBuildKind build, Action<SmartArtDiagram> edit)
        {
            Slide slide = AddSlide(name);
            DiagramShape frame = slide.Shapes.Shapes.AddSmartArt(
                s_bounds, SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new("A") { Children = [new("B"), new("C")] }, new("D")] });
            _ = slide.GetOrCreateTiming().MainSequence.AddEffects(frame, build, s_fade, EffectTrigger.OnClick);
            edit(frame.Diagram);
        }

        Slide AddSlide(string name)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
            slide.Name = name;
            return slide;
        }
    }
}
