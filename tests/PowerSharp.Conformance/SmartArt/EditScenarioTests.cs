// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// The edits that a script made in PowerPoint, made again by PowerSharp (T18.27.03, TR-SMA-007): the nodes, the types of the points, the order of the siblings and the presentation points are the
/// same. The decks <c>team-authored/smartart-edits-&lt;layout&gt;</c> of the corpus have a slide before and a slide after each edit, and <c>docs/research/windows/smartart-edits.json</c> has the list
/// of the edits. The step <c>smartart-edits</c> of <c>eng/windows/Run-WindowsTasks.ps1</c> makes both; <c>POWERSHARP_SMARTART_EDITS</c> names the folder of a new run. The decks hold definitions of
/// Microsoft and stay out of Git.
/// </summary>
[TestClass]
[Requirement("TR-SMA-007")]
public sealed class EditScenarioTests
{
    private const string New = "New";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryEdit_GivesTheNodesOfPowerPoint()
    {
        string? folder = Environment.GetEnvironmentVariable("POWERSHARP_SMARTART_EDITS") is { Length: > 0 } named ? named : null;
        string list = folder is null ? Path.Combine(CorpusApi.Default.RepositoryRoot, "docs", "research", "windows", "smartart-edits.json") : Path.Combine(folder, "nodes.json");
        using var json = JsonDocument.Parse(File.ReadAllBytes(list));
        List<string> faults = [];
        int compared = 0;
        int points = 0;
        foreach (IGrouping<string, JsonElement> layout in json.RootElement.EnumerateArray().GroupBy(static edit => edit.GetProperty("deck").GetString()!))
        {
            using var deck = Presentation.Load(Read(folder, layout.Key));
            var scenarios = new List<(string Name, string Wanted, string Before, bool Refused, bool Applied, int Slide)>();
            foreach (JsonElement edit in layout)
            {
                string name = edit.GetProperty("edit").GetString()!;
                int[] slides = [.. edit.GetProperty("slides").EnumerateArray().Select(static number => number.GetInt32())];
                bool refused = edit.GetProperty("refused").GetString() is { Length: > 0 };
                SmartArtDiagram before = Diagram(deck.Slides.AddCopy(deck.Slides[slides[0] - 1]));
                bool applied = !refused && Apply(before, name);
                scenarios.Add((name, Describe(Diagram(deck.Slides[slides[1] - 1])), Describe(Diagram(deck.Slides[slides[0] - 1])), refused, applied, deck.Slides.Count - 1));
            }

            // What the file has counts: a save writes the presentation points of the edited diagrams.
            using var saved = Presentation.Load(SmartArtRoundTripTests.Save(deck, forceRewrite: false));
            foreach ((string name, string wanted, string before, bool refused, bool applied, int slide) in scenarios)
            {
                compared++;
                int shown = wanted.Split('\n').Count(static line => !line.StartsWith("node", StringComparison.Ordinal));
                Assert.IsGreaterThan(0, shown, $"{layout.Key} {name} has no presentation points to compare.");
                points += refused ? 0 : shown;
                string? fault = refused ? (wanted == before ? null : "PowerPoint refused the edit and changed the nodes.")
                    : applied ? Difference(wanted, Describe(Diagram(saved.Slides[slide]))) : "PowerSharp refused the edit.";
                if (fault is not null)
                {
                    faults.Add($"{layout.Key} {name}: {fault}");
                }
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{compared} edits with {points} presentation points, {faults.Count} differ"));
        Assert.AreEqual(65, compared);
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    // The comparison itself, on a pair that PowerSharp made: it accepts the same edit and sees that a diagram is without it.
    [TestMethod]
    [DataRow("add-after")]
    [DataRow("add-before")]
    [DataRow("add-above")]
    [DataRow("add-below")]
    [DataRow("add-assistant")]
    [DataRow("delete")]
    [DataRow("delete-parent")]
    [DataRow("promote")]
    [DataRow("promote-middle")]
    [DataRow("demote")]
    [DataRow("move-up")]
    [DataRow("move-down")]
    [DataRow("text")]
    public void TheComparison_SeesEveryEdit(string edit)
    {
        using var deck = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            Assert.IsTrue(Apply(Sample(deck), edit), "The edit was refused.");
        }

        _ = Sample(deck);
        using var saved = Presentation.Load(SmartArtRoundTripTests.Save(deck, forceRewrite: false));
        string[] found = [.. saved.Slides.Select(static slide => Describe(Diagram(slide)))];
        Assert.IsNull(Difference(found[0], found[1]));
        Assert.IsNotNull(Difference(found[0], found[2]), "A diagram without the edit has to differ.");
    }

    // The presentation points count, not only the nodes.
    [TestMethod]
    public void TheComparison_SeesThePresentationPoints()
    {
        using var deck = Presentation.Create();
        _ = Sample(deck);
        Sample(deck).SetLayout(SmartArtLayout.Hierarchy);
        using var saved = Presentation.Load(SmartArtRoundTripTests.Save(deck, forceRewrite: false));

        Assert.IsNotNull(Difference(Describe(Diagram(saved.Slides[0])), Describe(Diagram(saved.Slides[1]))));
    }

    private static byte[] Read(string? folder, string deck)
    {
        if (folder is not null)
        {
            return File.ReadAllBytes(Path.Combine(folder, deck + ".pptx"));
        }

        // The names of the corpus have no capital letters; the list has the ones of the layouts.
        CorpusFile file = CorpusApi.Default.Get("team-authored/" + deck.ToLowerInvariant());
        if (!file.IsCached)
        {
            Assert.Inconclusive($"{file.Id} is not in the cache; run: {CorpusApi.FetchCommand}");
        }

        return file.ReadAllBytes();
    }

    private static SmartArtDiagram Sample(Presentation deck)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        SmartArtNodeSpec[] nodes = [new("Root", [new SmartArtNodeSpec("A", [new SmartArtNodeSpec("A1")]), new SmartArtNodeSpec("B")]), new("Second")];
        var bounds = new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(560), Length.FromPoints(400));
        return slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.OrganizationChart, new SmartArtCreateOptions { Nodes = nodes }).Diagram;
    }

    private static SmartArtDiagram Diagram(Slide slide)
    {
        return slide.Shapes.Shapes.OfType<DiagramShape>().Single().Diagram;
    }

    // Null when the two are the same, else the first line that differs. The names of presentation points come from the definition of Microsoft, so a line of them shows only what they are for.
    private static string? Difference(string wanted, string actual)
    {
        string[] first = wanted.Split('\n');
        string[] second = actual.Split('\n');
        for (int i = 0; i < Math.Max(first.Length, second.Length); i++)
        {
            string one = i < first.Length ? first[i] : "nothing";
            string other = i < second.Length ? second[i] : "nothing";
            if (one != other)
            {
                return $"line {i + 1} of {first.Length} and {second.Length}: PowerPoint {Show(one)}, PowerSharp {Show(other)}";
            }
        }

        return null;

        static string Show(string line)
        {
            return line.StartsWith("node", StringComparison.Ordinal) ? line : line[(line.IndexOf('\t') + 1)..];
        }
    }

    // The nodes in their order with level, type, transitions and text, then the presentation points in the order of their tree with name, depth, the point they belong to and the points they show.
    private static string Describe(SmartArtDiagram diagram)
    {
        SmartArtDataModel data = diagram.Data;
        var lines = new List<string>(diagram.GetAllNodes().Select(static node =>
            string.Create(CultureInfo.InvariantCulture, $"node {node.Level} {node.Position} {node.Kind} {Has(node.ParentTransition)} {Has(node.SiblingTransition)} {node.Text.GetPlainText()}")));
        SmartArtPoint[] roots = [.. data.Points.Where(point => point.Type == PointType.Presentation && !data.GetConnectionsTo(point.ModelId).Any(static connection => connection.Type == ConnectionType.PresentationParentOf))];
        foreach (SmartArtPoint root in roots)
        {
            Add(root, 0);
        }

        return string.Join('\n', lines);

        void Add(SmartArtPoint point, int depth)
        {
            string shown = string.Join(", ", data.GetConnectionsTo(point.ModelId).Where(static connection => connection.Type == ConnectionType.PresentationOf)
                .OrderBy(static connection => connection.DestinationOrder).Select(connection => Name(connection.Source)));
            SmartArtPoint? owner = point.PropertySet?.PresentationAssociationId is { } id ? data.FindPoint(id) : null;
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{point.PropertySet?.PresentationName}\tpoint {depth} for {Name(owner)} shows [{shown}]"));
            foreach (SmartArtConnection connection in data.GetConnectionsFrom(point.ModelId).Where(static connection => connection.Type == ConnectionType.PresentationParentOf).OrderBy(static connection => connection.SourceOrder))
            {
                Add(connection.Destination!, depth + 1);
            }
        }

        static string Has(SmartArtTransition? transition)
        {
            return transition is null ? "-" : "+";
        }

        // A transition has the text of the node that its connection leads to.
        static string Name(SmartArtPoint? point)
        {
            return point is null ? "nothing" : $"{point.Type} {(point.OwningConnection?.Destination ?? point).TextBody?.GetPlainText()}";
        }
    }

    /// <summary>Makes an edit as the command of PowerPoint does it, with the typed edits. Two commands are not one typed edit (docs/smartart/engine-notes.md, "Edits").</summary>
    private static bool Apply(SmartArtDiagram diagram, string edit)
    {
        IReadOnlyList<SmartArtItem> nodes = diagram.GetAllNodes();
        try
        {
            switch (edit)
            {
                case "add-after":
                    _ = Insert(WithShape(nodes[1]), 1);
                    break;
                case "add-before":
                    _ = Insert(WithShape(nodes[1]), 0);
                    break;
                case "add-above":
                    nodes[1].MoveTo(Insert(nodes[1], 0), 0);
                    break;
                case "add-below":
                    _ = nodes[1].AddChild(New);
                    break;
                case "add-assistant":
                    nodes[0].AddChild(New).SetAssistant(true);
                    break;
                case "delete":
                    Delete(nodes[1]);
                    break;
                case "delete-parent":
                    Delete(nodes[0]);
                    break;
                case "promote":
                    nodes[2].Promote();
                    break;
                case "promote-middle":
                    nodes[1].Promote();
                    break;
                case "demote":
                    nodes[3].Demote();
                    break;
                case "move-up":
                    _ = nodes[3].MoveUp();
                    break;
                case "move-down":
                    _ = nodes[1].MoveDown();
                    break;
                case "text":
                    nodes[1].SetText("Other text");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(edit), edit, null);
            }

            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        static SmartArtItem Insert(SmartArtItem node, int after)
        {
            return node.ParentNode is { } parent && parent.Kind != SmartArtNodeKind.Document ? parent.InsertChild(node.Position + after, New) : node.Diagram.InsertNode(node.Position + after, New);
        }

        // PowerPoint adds a shape: beside a node that is only a line of text in the shape of another one, it adds it beside that other one.
        static SmartArtItem WithShape(SmartArtItem node)
        {
            SmartArtDataModel data = node.Diagram.Data;
            return node.Level <= 1 || data.GetConnectionsFrom(node.ModelId).Any(static connection => connection is { Type: ConnectionType.PresentationOf, DestinationOrder: 0 }) ? node : WithShape(node.ParentNode!);
        }

        // PowerPoint deletes a line of the outline: the first child takes the place of the node, and the other children go below it.
        static void Delete(SmartArtItem node)
        {
            if (node.Children is [var first, ..])
            {
                first.Promote();
            }

            node.Remove();
        }
    }
}
