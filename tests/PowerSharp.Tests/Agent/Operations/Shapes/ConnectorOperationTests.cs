// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of connectShapes and rerouteConnector (T09.14.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-422")]
[Requirement("TR-SHP-012")]
public sealed class ConnectorOperationTests
{
    private const long M = 1_000_000;

    // Two squares side by side. The sites of a rectangle are top 0, left 1, bottom 2, right 3.
    private static (ShapeDeck Deck, VectorShape A, VectorShape B) Two(bool history = true)
    {
        var deck = new ShapeDeck(history);
        VectorShape a = ShapeDeck.Add(deck.Slide, new VectorShape { Name = "A" }, transform: ShapeDeck.Full(0, 0, M, M));
        VectorShape b = ShapeDeck.Add(deck.Slide, new VectorShape { Name = "B" }, transform: ShapeDeck.Full(3 * M, 0, M, M));
        return (deck, a, b);
    }

    private static ConnectShapesOperation Connect(Shape a, Shape b, int? start = null, int? end = null)
    {
        return new ConnectShapesOperation { Start = new() { Shape = Ref(a), Site = start }, End = new() { Shape = Ref(b), Site = end } };
    }

    private static Connector The(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes.OfType<Connector>().Single();
    }

    [TestMethod]
    public void Connect_Auto_TakesTheNearestSites()
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();

        ApplyResult result = Kit.Apply(deck.Presentation, Connect(a, b)).Applied().Result;

        Connector connector = The(deck);
        Assert.AreEqual(new ConnectionEnd(a.Id, 3), connector.Start);
        Assert.AreEqual(new ConnectionEnd(b.Id, 1), connector.End);
        ShapePlacement frame = connector.GetEffectiveFrame().Value;
        Assert.AreEqual((M, M / 2, 2 * M, 0L), (frame.X.Emu, frame.Y.Emu, frame.Width.Emu, frame.Height.Emu));
        Assert.AreEqual(Ref(connector), result.Operations[0].Created.Single().ToString());
    }

    [TestMethod]
    public void Connect_ExplicitSiteAndExistingConnector()
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();
        _ = Kit.Apply(deck.Presentation, Connect(a, b, start: 0)).Applied();
        Connector connector = The(deck);
        Assert.AreEqual(new ConnectionEnd(a.Id, 0), connector.Start);

        _ = Kit.Apply(deck.Presentation, new ConnectShapesOperation { Connector = Ref(connector), End = new() { Shape = Ref(b), Site = 2 }, Routing = ConnectorRouting.Elbow }).Applied();

        Assert.AreEqual(new ConnectionEnd(a.Id, 0), connector.Start);
        Assert.AreEqual(new ConnectionEnd(b.Id, 2), connector.End);
        Assert.AreEqual(1, deck.Slide.Shapes.Shapes.OfType<Connector>().Count());
    }

    [TestMethod]
    public void Connect_Json_ReadsAuto()
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();
        string json = $$"""{ "ops": [ { "op": "connectShapes", "start": { "shape": "{{Ref(a)}}", "site": "auto" }, "end": { "shape": "{{Ref(b)}}", "site": 1 } } ] }""";

        _ = Kit.ApplyJson(deck.Presentation, json).Applied();

        Assert.AreEqual(new ConnectionEnd(a.Id, 3), The(deck).Start);
    }

    [TestMethod]
    public void Connect_Errors()
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();
        var group = new ShapeGroup();
        deck.Slide.Shapes.Shapes.Add(group);
        group.Shapes.Add(new VectorShape { DeclaredTransform = ShapeDeck.Full(0, 0, 10, 10) });

        Assert.AreEqual("PSA0910", SingleError(deck, Connect(a, b, start: 4)).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, Connect(a, b, end: -1)).Code);
        Assert.AreEqual("PSA3804", SingleError(deck, Connect(a, group)).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new ConnectShapesOperation { Start = new() { Shape = "slide:999/shape:1" }, End = new() { Shape = Ref(b) } }).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, new ConnectShapesOperation { Start = new() { Shape = Ref(a) } }).Code);

        var other = new Slide(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(other);
        deck.Presentation.Slides.AttachLast(other);
        VectorShape far = ShapeDeck.Add(other, new VectorShape(), transform: ShapeDeck.Full(0, 0, 10, 10));
        Assert.AreEqual("PSA0915", SingleError(deck, Connect(a, far)).Code);
    }

    // Section 12.3: the line of a new or an existing connector.
    [TestMethod]
    public void Connect_Line_FormatsTheConnector()
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();

        ApplyResult created = Kit.Engine.ApplyJson(deck.Presentation, Json(a, b, null, """{ "width": "3pt", "dash": "dash" }"""));
        Assert.AreEqual(ApplyStatus.Applied, created.Status);
        Connector connector = The(deck);
        Assert.AreEqual(38_100L, connector.Format.Line!.Width!.Value.Emu);

        ApplyResult changed = Kit.Engine.ApplyJson(deck.Presentation, Json(a, b, connector, """{ "width": "1pt" }"""));
        Assert.AreEqual(ApplyStatus.Applied, changed.Status);
        Assert.AreEqual(12_700L, connector.Format.Line!.Width!.Value.Emu);
        Assert.IsNotNull(connector.Format.Line.Dash, "A property that the line does not name stays.");
        CollectionAssert.AreEqual(new[] { Ref(connector) }, changed.Operations[0].Changed.Select(static r => r.ToString()).ToArray());
    }

    [TestMethod]
    public void Connect_InvalidLine_IsRejected()
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();

        ApplyResult result = Kit.Engine.ApplyJson(deck.Presentation, Json(a, b, null, """{ "dash": "wobbly" }"""));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("/ops/0/line/dash", result.Errors.Single().JsonPointer);
        Assert.HasCount(2, deck.Slide.Shapes.Shapes);
    }

    private static string Json(Shape a, Shape b, Connector? connector, string line)
    {
        string existing = connector is null ? string.Empty : $"\"connector\": \"{Ref(connector)}\", ";
        return $$"""{ "ops": [ { "op": "connectShapes", {{existing}}"start": { "shape": "{{Ref(a)}}" }, "end": { "shape": "{{Ref(b)}}" }, "line": {{line}} } ] }""";
    }

    // The connectors that a changed shape takes along are in the result, as for setBounds.
    [TestMethod]
    [DataRow("""{ "op": "setRotation", "target": "$a", "degrees": 90 }""")]
    [DataRow("""{ "op": "setFlip", "target": "$a", "horizontal": true }""")]
    [DataRow("""{ "op": "alignShapes", "targets": [ "$a", "$b" ], "alignment": "bottom", "relativeTo": "slide" }""")]
    [DataRow("""{ "op": "distributeShapes", "targets": [ "$a", "$b" ], "direction": "horizontal", "spacing": "1in" }""")]
    public void MovingAShape_ReportsItsConnector(string operation)
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();
        _ = Kit.Apply(deck.Presentation, Connect(a, b, start: 3, end: 1)).Applied();
        string connector = Ref(The(deck));
        DeclaredTransform? before = The(deck).DeclaredTransform;

        ApplyResult result = Kit.Engine.ApplyJson(
            deck.Presentation,
            "{ \"ops\": [" + operation.Replace("$a", Ref(a), System.StringComparison.Ordinal).Replace("$b", Ref(b), System.StringComparison.Ordinal) + "] }");

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreNotEqual(before, The(deck).DeclaredTransform);
        Assert.Contains(connector, result.Operations[0].Changed.Select(static r => r.ToString()));
    }

    [TestMethod]
    public void Connect_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => Connect(deck.Slide.Shapes.Shapes[0], deck.Slide.Shapes.Shapes[1]));
    }

    [TestMethod]
    [DataRow(RerouteMode.Powerpoint, 0)]
    [DataRow(RerouteMode.Smart, 0)]
    public void Reroute_TakesTheNearestSites_AndSmartNeedsNoFallbackWithoutObstacles(RerouteMode mode, int warnings)
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();
        _ = Kit.Apply(deck.Presentation, Connect(a, b, start: 0, end: 0)).Applied();
        Connector connector = The(deck);

        ApplyResult result = Kit.Apply(deck.Presentation, new RerouteConnectorOperation { Targets = [Ref(connector)], Mode = mode }).Applied().Result;

        Assert.AreEqual((new ConnectionEnd(a.Id, 3), new ConnectionEnd(b.Id, 1)), (connector.Start!.Value, connector.End!.Value));
        Assert.AreEqual(warnings, result.Operations[0].Diagnostics.Count(static d => d.ToString()!.Contains("PSA0918", System.StringComparison.Ordinal)));
        Assert.AreEqual(Ref(connector), result.Operations[0].Changed.Single().ToString());
    }

    [TestMethod]
    public void Reroute_ErrorsAndDryRun()
    {
        (ShapeDeck deck, VectorShape a, VectorShape b) = Two();
        _ = Kit.Apply(deck.Presentation, Connect(a, b, start: 0, end: 0)).Applied();

        Assert.AreEqual("PSA3804", SingleError(deck, new RerouteConnectorOperation { Targets = [Ref(a)] }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new RerouteConnectorOperation { Targets = ["slide:999/shape:1"] }).Code);
        Assert.AreEqual(ApplyStatus.Rejected, Kit.RollsBack(deck.Presentation, new RerouteConnectorOperation { Targets = [] }).Result.Status);
        _ = Kit.DryRunThenRealRun(deck.Presentation, new RerouteConnectorOperation { Targets = [Ref(The(deck))] });
    }

    // IR-SHP-010, FR-AIX-144.
    [TestMethod]
    public void Reroute_TypedCallAndOperation_GiveTheSameDeck()
    {
        _ = EquivalenceKit.AssertEquivalent(
            static () =>
            {
                (ShapeDeck deck, VectorShape a, VectorShape b) = Two(history: false);
                _ = Kit.Apply(deck.Presentation, Connect(a, b, start: 0, end: 0)).Applied();
                return deck;
            },
            static deck => deck.Presentation,
            static deck => The(deck).Reroute(),
            static deck => [new RerouteConnectorOperation { Targets = [Ref(The(deck))] }],
            Kit.Engine);
    }
}
