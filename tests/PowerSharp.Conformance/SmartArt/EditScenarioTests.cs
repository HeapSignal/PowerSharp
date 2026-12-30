// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// The edits that a script made in PowerPoint, made again by PowerSharp (T18.27.03, TR-SMA-007). The step <c>smartart-edits</c> of <c>eng/windows/Run-WindowsTasks.ps1</c> writes the decks
/// <c>smartart-edits-&lt;layout&gt;.pptx</c>, a slide before and a slide after each edit, into a folder that <c>POWERSHARP_SMARTART_EDITS</c> names, and the list of the edits to
/// <c>docs/research/windows/smartart-edits.json</c>. The decks hold definitions of Microsoft and stay out of Git.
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
        string? folder = Environment.GetEnvironmentVariable("POWERSHARP_SMARTART_EDITS");
        if (folder is not { Length: > 0 } || !File.Exists(Path.Combine(folder, "nodes.json")))
        {
            Assert.Inconclusive("POWERSHARP_SMARTART_EDITS names no folder with nodes.json and the decks of PowerPoint. The step smartart-edits of eng/windows/Run-WindowsTasks.ps1 writes them.");
        }

        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder!, "nodes.json")));
        List<string> faults = [];
        foreach (IGrouping<string, JsonElement> layout in json.RootElement.EnumerateArray().GroupBy(static edit => edit.GetProperty("deck").GetString()!))
        {
            using var deck = Presentation.Load(File.ReadAllBytes(Path.Combine(folder!, layout.Key + ".pptx")));
            foreach (JsonElement edit in layout)
            {
                string name = edit.GetProperty("edit").GetString()!;
                int[] slides = [.. edit.GetProperty("slides").EnumerateArray().Select(static number => number.GetInt32())];
                bool refused = edit.GetProperty("refused").GetString() is { Length: > 0 };
                string? fault = Compare(() => Diagram(deck.Slides.AddCopy(deck.Slides[slides[0] - 1])), Diagram(deck.Slides[slides[1] - 1]), name, refused);
                if (fault is not null)
                {
                    faults.Add($"{layout.Key} {name}: {fault}");
                }
            }
        }

        TestContext.WriteLine(string.Join('\n', faults));
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    // The comparison itself, on a pair that PowerSharp made: it accepts the same edit, sees another one, and finds an edit that PowerPoint refused.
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
        SmartArtDiagram expected = Sample(deck);
        Assert.IsTrue(Apply(expected, edit, NodeRemoval.PromoteChildren), "The edit was refused.");

        Assert.IsNull(Compare(() => Sample(deck), expected, edit, refused: false));
        Assert.IsNotNull(Compare(() => Sample(deck), Sample(deck), edit, refused: false), "A diagram without the edit has to differ.");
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

    // Null when our edit of the first diagram gives the second. PowerPoint's Delete has no mode, so either of ours may be the one that it means; the report says which one is not enough.
    private static string? Compare(Func<SmartArtDiagram> create, SmartArtDiagram after, string edit, bool refused)
    {
        string wanted = Describe(after);
        SmartArtDiagram before = create();
        if (refused)
        {
            // PowerPoint changes nothing when it refuses; ours may refuse, too, or do what PowerPoint cannot.
            return wanted == Describe(before) ? null : "PowerPoint refused the edit and changed the nodes.";
        }

        if (!edit.StartsWith("delete", StringComparison.Ordinal))
        {
            return Apply(before, edit, default) ? Difference(wanted, Describe(before)) : $"PowerSharp refused the edit; PowerPoint gives {wanted}";
        }

        SmartArtDiagram other = create();
        return (Apply(before, edit, NodeRemoval.DeleteSubtree) && Describe(before) == wanted) || (Apply(other, edit, NodeRemoval.PromoteChildren) && Describe(other) == wanted)
            ? null
            : $"PowerPoint {wanted}, PowerSharp {Describe(before)} or {Describe(other)}";
    }

    private static string? Difference(string wanted, string actual)
    {
        return wanted == actual ? null : $"PowerPoint {wanted}, PowerSharp {actual}";
    }

    // The nodes in their order: level, type of the point, text.
    private static string Describe(SmartArtDiagram diagram)
    {
        return string.Join(" | ", diagram.GetAllNodes().Select(static node => string.Create(CultureInfo.InvariantCulture, $"{node.Level} {node.Kind} {node.Text.GetPlainText()}")));
    }

    private static bool Apply(SmartArtDiagram diagram, string edit, NodeRemoval removal)
    {
        IReadOnlyList<SmartArtItem> nodes = diagram.GetAllNodes();
        try
        {
            switch (edit)
            {
                case "add-after":
                    _ = Insert(nodes[1], 1);
                    break;
                case "add-before":
                    _ = Insert(nodes[1], 0);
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
                    nodes[1].Remove(removal);
                    break;
                case "delete-parent":
                    nodes[0].Remove(removal);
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
    }
}
