// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Objects;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;
using static PowerSharp.Tests.Objects.LegacyDiagramToSmartArtTests;

namespace PowerSharp.Tests.Agent.Operations.Objects;

/// <summary>Tests of convertLegacyDiagram (T15.18.05, FR-MED-418).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-418")]
[Requirement("TR-MED-011")]
public sealed class ConvertLegacyDiagramOperationTests
{
    private static readonly string s_diagram = Group("cycle", Box(1028, "One"), Box(1029, "Two"));

    private static Presentation Load(string diagram)
    {
        Presentation deck = ObjectDecks.Load(LegacyDiagramMappingTests.Deck(diagram));

        // Made on first use, so make them before a batch is compared with the state before it.
        _ = deck.Images.Count;
        _ = deck.Slides[0].Comments;
        return deck;
    }

    private static ConvertLegacyDiagramOperation Convert(Presentation deck, LegacyDiagramForm to)
    {
        return new ConvertLegacyDiagramOperation { Target = ElementRef.Of(deck.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single()).ToString(), To = to };
    }

    [TestMethod]
    [DataRow(LegacyDiagramForm.Group)]
    [DataRow(LegacyDiagramForm.SmartArt)]
    public void Converts_ToTheForm(LegacyDiagramForm to)
    {
        Presentation deck = Load(s_diagram);

        ApplyResult result = Kit.Apply(deck, Convert(deck, to)).Applied().Result;

        Shape converted = deck.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Chart of the team");
        Assert.AreEqual(to == LegacyDiagramForm.Group ? typeof(ShapeGroup) : typeof(DiagramShape), converted.GetType());
        string reference = ElementRef.Of(converted).ToString();
        Assert.IsTrue(result.Operations[0].Created.Concat(result.Operations[0].Changed).Any(item => item.ToString() == reference));
    }

    [TestMethod]
    [DataRow(LegacyDiagramForm.Group)]
    [DataRow(LegacyDiagramForm.SmartArt)]
    public void DryRunUndoAndRollback(LegacyDiagramForm to)
    {
        Presentation dry = Load(s_diagram);
        Presentation real = Load(s_diagram);
        PresentationHistory history = real.EnableHistory(HistoryOptions.Default);
        _ = Convert(dry, to);
        _ = Kit.DryRunEqualsRealRun(dry, real, ApplyOptions.Default, Convert(real, to));
        Assert.IsNotNull(history.Undo());
        Assert.HasCount(1, real.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>());

        Presentation rejected = Load(s_diagram);
        _ = Kit.RollsBack(rejected, Convert(rejected, to), new SetRotationOperation { Target = "slide:999/shape:1", Degrees = 1 });
        Assert.HasCount(1, rejected.Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>());
    }

    [TestMethod]
    public void WithoutText_SmartArtIsRefused_AndTheGroupSuggested()
    {
        Presentation deck = Load(Group("cycle", Box(1028, string.Empty)));

        OpError error = Kit.RollsBack(deck, Convert(deck, LegacyDiagramForm.SmartArt)).Result.Errors.Single();

        Assert.AreEqual(("PSA1515", "/ops/0/to"), (error.Code, error.JsonPointer));
        CollectionAssert.Contains(error.Expected.ToArray(), "group");
        _ = Kit.Apply(deck, Convert(deck, LegacyDiagramForm.Group)).Applied();
    }

    [TestMethod]
    public void WithoutShapes_TheGroupIsRefused()
    {
        Presentation deck = Load(Group("cycle"));

        Assert.AreEqual("PSA1514", Kit.RollsBack(deck, Convert(deck, LegacyDiagramForm.Group)).Result.Errors.Single().Code);
    }

    [TestMethod]
    public void AnotherShape_IsRefused()
    {
        Presentation deck = Load(s_diagram);
        string target = ElementRef.Of(deck.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Before")).ToString();

        ApplyResult result = Kit.RollsBack(deck, new ConvertLegacyDiagramOperation { Target = target, To = LegacyDiagramForm.Group }).Result;

        Assert.AreEqual("PSA1514", result.Errors.Single().Code);
    }
}
