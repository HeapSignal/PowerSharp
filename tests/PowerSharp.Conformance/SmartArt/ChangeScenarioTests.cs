// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// Changes of whole diagrams and formats of a node that a script made in PowerPoint, made again by PowerSharp (T18.27.03, TR-SMA-007): another layout, the reversal, colors, quick styles and formats,
/// each alone and together with an edit that has to keep it or take it away. The presentation points have the same tree, style numbers, variables and overrides afterwards. The decks
/// <c>team-authored/smartart-changes-&lt;layout&gt;</c> of the corpus have a slide before and a slide after each change, and <c>docs/research/windows/smartart-changes.json</c> has the list. The step
/// <c>smartart-edits</c> of <c>eng/windows/Run-WindowsTasks.ps1</c> makes both; <c>POWERSHARP_SMARTART_EDITS</c> names the folder of a new run. The decks hold definitions of Microsoft and stay out of
/// Git. They are also where the definitions come from that the changes ask for.
/// </summary>
[TestClass]
[Requirement("TR-SMA-007")]
public sealed class ChangeScenarioTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryChange_GivesThePointsOfPowerPoint()
    {
        string? folder = Environment.GetEnvironmentVariable("POWERSHARP_SMARTART_EDITS") is { Length: > 0 } named ? named : null;
        string list = folder is null ? Path.Combine(CorpusApi.Default.RepositoryRoot, "docs", "research", "windows", "smartart-changes.json") : Path.Combine(folder, "changes.json");
        using var json = JsonDocument.Parse(File.ReadAllBytes(list));
        List<string> faults = [];
        int compared = 0;
        int refusals = 0;
        int left = 0;
        foreach (IGrouping<string, JsonElement> layout in json.RootElement.EnumerateArray().GroupBy(static change => change.GetProperty("deck").GetString()!))
        {
            using var deck = Presentation.Load(Read(folder, layout.Key));
            var changes = layout.Select(static change => (
                Name: change.GetProperty("change").GetString()!,
                Before: change.GetProperty("slides")[0].GetInt32() - 1,
                After: change.GetProperty("slides")[1].GetInt32() - 1,
                Refused: change.GetProperty("refused").GetString() is { Length: > 0 })).ToList();

            // The definitions that a single change brought into the deck are those that the others ask for.
            var definitions = changes.Where(static change => !change.Refused && !change.Name.Contains(' ', StringComparison.Ordinal))
                .ToDictionary(static change => change.Name, change => Diagram(deck.Slides[change.After]).Definitions!, StringComparer.Ordinal);
            definitions["to-" + layout.Key[(layout.Key.LastIndexOf('-') + 1)..]] = Diagram(deck.Slides[changes[0].Before]).Definitions!;
            var scenarios = new List<(string Name, string Wanted, int Slide)>();
            foreach ((string name, int before, int after, bool refused) in changes)
            {
                if (refused)
                {
                    refusals++;
                    continue;
                }

                // PowerSharp has no edit of a shape between nodes, and so no reset of one. What else follows one is made on the slide that PowerPoint left.
                string[] steps = name.Split(' ');
                bool isLink = steps[0] == "link";
                if (isLink && (steps.Length == 1 || steps[1] == "reset"))
                {
                    left++;
                    continue;
                }

                SmartArtDiagram diagram = Diagram(deck.Slides.AddCopy(deck.Slides[isLink ? changes.Single(static change => change.Name == "link").After : before]));
                foreach (string step in isLink ? steps[1..] : steps)
                {
                    Apply(diagram, step, definitions);
                }

                scenarios.Add((name, Describe(Diagram(deck.Slides[after])), deck.Slides.Count - 1));
            }

            // What the file has counts: a save writes the presentation points of the changed diagrams.
            using var saved = Presentation.Load(SmartArtRoundTripTests.Save(deck, forceRewrite: false));
            foreach ((string name, string wanted, int slide) in scenarios)
            {
                compared++;
                if (Difference(wanted, Describe(Diagram(saved.Slides[slide]))) is { } fault)
                {
                    faults.Add($"{layout.Key} {name}: {fault}");
                }
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{compared} changes, {refusals} refused by PowerPoint, {left} left out, {faults.Count} differ"));
        Assert.IsGreaterThan(0, compared);
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    private static byte[] Read(string? folder, string deck)
    {
        if (folder is not null)
        {
            return File.ReadAllBytes(Path.Combine(folder, deck + ".pptx"));
        }

        string id = "team-authored/" + deck.ToLowerInvariant();
        CorpusFile? file = CorpusApi.Default.Query("feature:smartart-changes").FirstOrDefault(file => file.Id == id);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive($"{id} is not in the cache; run: {CorpusApi.FetchCommand}");
        }

        return file.ReadAllBytes();
    }

    private static SmartArtDiagram Diagram(Slide slide)
    {
        return slide.Shapes.Shapes.OfType<DiagramShape>().Single().Diagram;
    }

    private static string? Difference(string wanted, string actual)
    {
        string[] first = wanted.Split('\n');
        string[] second = actual.Split('\n');
        var all = new List<string>();
        for (int i = 0; i < Math.Max(first.Length, second.Length); i++)
        {
            string one = i < first.Length ? first[i] : "nothing";
            string other = i < second.Length ? second[i] : "nothing";
            // In a round shape PowerPoint freezes the text beside that of the edit at 1 pt, which nobody can read, although its own drawing has another size. PowerSharp takes that of the drawing.
            if (one != other && one != Regex.Replace(other, "size=[0-9.]+", "size=1"))
            {
                all.Add($"line {i + 1} of {first.Length} and {second.Length}:\n   PowerPoint {one}\n   PowerSharp {other}");
            }
        }

        return all.Count == 0 ? null : string.Join("\n ", all.Take(6));
    }

    // The type IDs of the document point, the nodes with the format of their text, then the presentation points in the order of their tree with all that they declare.
    private static string Describe(SmartArtDiagram diagram)
    {
        SmartArtDataModel data = diagram.Data;
        PointPropertySet document = diagram.Document.Point.PropertySet!;
        var lines = new List<string> { $"ids {document.LayoutTypeId} {document.LayoutCategoryId} {document.ColorsTypeId} {document.ColorsCategoryId} {document.QuickStyleTypeId} {document.QuickStyleCategoryId}" };
        lines.AddRange(diagram.GetAllNodes().Select(node => string.Create(
            CultureInfo.InvariantCulture,
            $"node {node.Level} {node.Position} {node.Kind} {(IsShown(node) ? Text(node) : "hidden")} {Shape(node.Point)} parent {Shape(Of(node.ParentTransition))} sibling {Shape(Of(node.SiblingTransition))}")));
        foreach (SmartArtPoint root in data.Points.Where(point => point.Type == PointType.Presentation && !data.GetConnectionsTo(point.ModelId).Any(static connection => connection.Type == ConnectionType.PresentationParentOf)))
        {
            Add(root, 0);
        }

        return string.Join('\n', lines);

        void Add(SmartArtPoint point, int depth)
        {
            PointPropertySet set = point.PropertySet!;
            string shown = string.Join(", ", data.GetConnectionsTo(point.ModelId).Where(static connection => connection.Type == ConnectionType.PresentationOf)
                .OrderBy(static connection => connection.DestinationOrder).Select(connection => Name(connection.Source)));
            string variables = set.LayoutVariables is null ? "-" : string.Join(',', set.LayoutVariables.Variables.Select(static variable => variable.Name + "=" + variable.Value));
            lines.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{set.PresentationName} {depth} for {Name(data.FindPoint(set.PresentationAssociationId!))} shows [{shown}] {set.StyleLabel} {set.StyleIndex}/{set.StyleCount} {variables} {Shape(point)}"));
            foreach (SmartArtConnection connection in data.GetConnectionsFrom(point.ModelId).Where(static connection => connection.Type == ConnectionType.PresentationParentOf).OrderBy(static connection => connection.SourceOrder))
            {
                Add(connection.Destination!, depth + 1);
            }
        }

        static string Text(SmartArtItem node)
        {
            return node.Text.GetPlainText() + string.Concat(node.Text.Paragraphs.SelectMany(static paragraph => paragraph.Runs)
                .Select(static run => string.Create(CultureInfo.InvariantCulture, $" size={run.Properties.Size?.ToPoints()} bold={run.Properties.Bold} color={run.Properties.Fill is not null}")));
        }

        // PowerPoint writes no text of a node that its layout has no place for.
        bool IsShown(SmartArtItem node)
        {
            return data.GetConnectionsFrom(node.ModelId).Any(static connection => connection.Type == ConnectionType.PresentationOf);
        }

        SmartArtPoint? Of(SmartArtTransition? transition)
        {
            return transition is null ? null : data.FindPoint(transition.ModelId);
        }

        // The sign of a text with a size of its own is on the node. PowerSharp has it on the presentation point too, where its layout engine looks for it.
        static string Shape(SmartArtPoint? point)
        {
            SmartArtShapeProperties? shape = point?.ShapeProperties;
            PointCustomPlacement? place = point?.PropertySet?.CustomPlacement;
            string fill = shape?.Fill is SolidFill solid ? solid.Color.ToString()! : shape?.Fill?.GetType().Name ?? string.Empty;
            return string.Create(
                CultureInfo.InvariantCulture,
                $"[{fill}|{shape?.Line?.Width?.ToPoints()}|{(shape?.Effects is null ? string.Empty : "effects")}|{(shape?.Shape3D is null ? string.Empty : "3D")}|{(shape?.Geometry is null ? string.Empty : "geometry")}|{place?.Angle}|{place?.ScaleX}|{place?.ScaleY}|{(place?.CustomText == true && point!.Type != PointType.Presentation ? "text" : string.Empty)}]");
        }

        // A transition has the text of the node that its connection leads to.
        static string Name(SmartArtPoint? point)
        {
            return point is null ? "nothing" : $"{point.Type} {(point.OwningConnection?.Destination ?? point).TextBody?.GetPlainText()}";
        }
    }

    private static void Apply(SmartArtDiagram diagram, string step, Dictionary<string, SmartArtDefinitions> definitions)
    {
        IReadOnlyList<SmartArtItem> nodes = diagram.GetAllNodes();
        SmartArtItem node = nodes[0];
        switch (step)
        {
            case "reverse":
                diagram.SetReversed(true);
                break;
            case "forward":
                diagram.SetReversed(false);
                break;
            case "color":
                diagram.SetColors(definitions[step].Colors!);
                break;
            case "style":
                diagram.SetQuickStyle(definitions[step].QuickStyle!);
                break;
            case "fill":
                node.Format.Primary.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
                break;
            case "line":
                node.Format.Primary.Line = new LineProperties(Length.FromPoints(3));
                break;
            case "turn":
                node.Format.Primary.Placement = node.Format.Primary.Placement with { Angle = Angle.FromDegrees(30) };
                break;
            case "larger":
                node.Format.Primary.Placement = node.Format.Primary.Placement with { ScaleX = new Ratio(110_000), ScaleY = new Ratio(110_000) };
                break;
            case "smaller":
                node.Format.Primary.Placement = node.Format.Primary.Placement with { ScaleX = new Ratio(90_909), ScaleY = new Ratio(90_909) };
                break;
            case "shadow":
                node.Format.Primary.Effects = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(255, 0, 0), Length.FromPoints(5)));
                break;
            case "bevel":
                node.Format.Primary.Shape3D = new Shape3D(null, null, null, null, new Bevel3D(null, null, null), null, null, null);
                break;
            case "textfill":
                node.Text.Paragraphs[0].Runs.First().Properties.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
                break;
            case "second":
                // The shape that only belongs to the node, such as the plate behind its text.
                diagram.Data.GetPresentationPoints(node.ModelId).Select(static point => new SmartArtShapeFormat(point))
                    .First(shape => shape.StyleLabel is not null && !node.Format.Shapes.Any(shown => shown.PresentationName == shape.PresentationName)).Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
                break;
            case "textsize":
                node.Text.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(20);
                break;
            case "bold":
                node.Text.Paragraphs[0].Runs.First().Properties.Bold = true;
                break;
            case "reset":
                // PowerPoint resets a whole diagram in one call: its nodes, the color and size of their text, the colors, the style and the direction.
                foreach (SmartArtItem each in nodes)
                {
                    each.Format.Reset();
                    foreach (Run run in each.Text.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
                    {
                        (run.Properties.Size, run.Properties.Fill) = (null, null);
                    }
                }

                diagram.SetReversed(false);
                if (diagram.Definitions!.Colors!.UniqueId != definitions["reverse"].Colors!.UniqueId)
                {
                    diagram.SetColors(definitions["reverse"].Colors!);
                }

                break;
            case "hang":
                node.SetBranchStyle(OrgChartBranchStyle.LeftHanging);
                break;
            case "both":
                node.SetBranchStyle(OrgChartBranchStyle.BothHanging);
                break;
            case "down":
                _ = node.MoveDown();
                break;
            case "demote":
                nodes[4].Demote();
                break;
            case "add":
                _ = diagram.InsertNode(node.Position + 1, "New");
                break;
            default:
                diagram.SetLayout(definitions[step].Layout!);
                break;
        }
    }
}
