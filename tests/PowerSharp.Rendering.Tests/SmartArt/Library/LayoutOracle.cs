// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>
/// Compares what the presentation tree builder makes of a layout of the library with the shapes that PowerPoint drew for the same nodes
/// (corpus/smartart/oracle/README.md): how many shapes there are, their style labels, geometries and texts, and with the layout engine also their places and font
/// sizes. That the definitions give the same in PowerPoint was checked with tools/SmartArtIdentity/LayoutOracle.cs.
/// </summary>
internal static class LayoutOracle
{
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    /// <summary>Gets a value indicating whether this computer has the font that the oracle was measured with.</summary>
    public static bool HasFont => SharedFonts.Provider.Resolve(new FontRequest("Calibri")).Face?.FamilyName == "Calibri";

    public static IEnumerable<object[]> Cases(string family, string layout)
    {
        using JsonDocument document = Read(family, layout);
        return [.. document.RootElement.GetProperty("cases").EnumerateArray().Select(static test => new object[] { test.GetProperty("name").GetString()! })];
    }

    /// <summary>Lays a case out and compares the places, geometries and font sizes with those of PowerPoint (TR-SMA-005).</summary>
    public static void AssertPositions(string family, SmartArtLayout layout, string name)
    {
        if (!HasFont)
        {
            Assert.Inconclusive("The oracle holds for Calibri, which this computer does not have.");
        }

        OracleReport report = CheckPositions(family, layout, name);
        Assert.IsTrue(report.Passes, name + ": " + report);
    }

    /// <summary>Gives every node a picture and compares the places again: a picture fills its placeholder and moves nothing.</summary>
    public static void AssertPictures(string family, SmartArtLayout layout, string name)
    {
        using JsonDocument document = Read(family, layout.ToString());
        using var deck = new FitTestDeck();
        (DiagramShape frame, _, JsonElement test) = Create(deck, document, layout, name);
        IReadOnlyList<SmartArtItem> nodes = layout == SmartArtLayout.TitledPictureAccentList ? [.. frame.Diagram.Nodes.SelectMany(static node => node.Children)] : frame.Diagram.Nodes;
        int pictures = layout == SmartArtLayout.SpiralPicture ? 5 : nodes.Count;
        string empty = Boxes(frame, test, pictures);
        PresentationImage image = deck.Presentation.Images.Add(s_png);
        foreach (SmartArtItem node in nodes)
        {
            node.SetPicture(image);
        }

        Assert.AreEqual(empty, Boxes(frame, test, pictures));
        Assert.IsTrue(nodes.All(node => node.Picture?.Image?.Id == image.Id));
    }

    private static string Boxes(DiagramShape frame, JsonElement test, int pictures)
    {
        IReadOnlyList<OutputShape> shapes = Run(frame, test).Shapes;
        Assert.AreEqual(pictures, shapes.Count(static shape => shape.IsPicturePlaceholder));
        return string.Join('|', shapes.Select(static shape => shape.Bounds));
    }

    public static OracleReport CheckPositions(string family, SmartArtLayout layout, string name)
    {
        using JsonDocument document = Read(family, layout.ToString());
        using var deck = new FitTestDeck();
        (DiagramShape frame, _, JsonElement test) = Create(deck, document, layout, name);
        return CheckPositions(frame, test);
    }

    public static void Check(string family, SmartArtLayout layout, string name)
    {
        using JsonDocument document = Read(family, layout.ToString());
        using var deck = new FitTestDeck();
        (DiagramShape frame, LayoutDefinition definition, JsonElement test) = Create(deck, document, layout, name);
        PresentationBuild build = PresentationTreeBuilder.Build(frame.Diagram.Data, definition);
        Assert.AreEqual((null, 0), (build.Limit, build.StoppedCycles));
        Assert.IsNotNull(build.Root);

        // A point of the document below the root makes PowerPoint save a damaged tree (docs/smartart/engine-notes.md).
        Assert.IsFalse(build.Instances.Any(static instance => instance.Parent is not null && instance.PresentationOf.Any(static point => point.Type == PointType.Document)));
        Assert.AreSequenceEqual(Expected(test).ToArray(), Actual(build).ToArray());
    }

    private static OracleReport CheckPositions(DiagramShape frame, JsonElement test)
    {
        long[] box = FrameOf(test);
        return Oracle.LayoutOracle.Compare(Oracle.LayoutOracle.Read(test), Oracle.LayoutOracle.Read(Run(frame, test).Shapes), Math.Max(box[2], box[3]));
    }

    private static SmartArtLayoutEngine.Result Run(DiagramShape frame, JsonElement test)
    {
        long[] box = FrameOf(test);
        return SmartArtLayoutEngine.Run(
            frame.Diagram, new Length(box[2]), new Length(box[3]), static () => SharedFonts.Provider, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    private static long[] FrameOf(JsonElement test)
    {
        return [.. test.GetProperty("frame").EnumerateArray().Select(static value => value.GetInt64())];
    }

    private static (DiagramShape Frame, LayoutDefinition Definition, JsonElement Test) Create(FitTestDeck deck, JsonDocument document, SmartArtLayout layout, string name)
    {
        JsonElement test = document.RootElement.GetProperty("cases").EnumerateArray().Single(test => test.GetProperty("name").GetString() == name);
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetLayout(layout, out LayoutDefinition? definition));
        Assert.AreEqual(document.RootElement.GetProperty("uniqueId").GetString(), definition.UniqueId);

        // The font of the oracle.
        deck.Presentation.Masters[0].Theme.Fonts.Minor.Latin = new ThemeFont("Calibri");
        var frame = new DiagramShape();
        deck.Slide.Shapes.Shapes.Add(frame);
        SmartArtDiagram diagram = frame.Diagram;
        diagram.Data.PointList.Items.AttachLastForRead(new SmartArtPoint("{00000000-0000-4000-8000-000000000001}", PointType.Document));
        diagram.Definitions = new SmartArtDefinitions(() => definition, static () => null, static () => null);
        diagram.SetNodes([.. test.GetProperty("nodes").EnumerateArray().Select(Node)]);
        Assert.IsTrue(diagram.RebuildPresentation());
        if (test.TryGetProperty("branch", out JsonElement branch))
        {
            // Two passes, as in PowerPoint: the first makes the point that keeps the branch style.
            SmartArtItem node = diagram.GetAllNodes()[branch.GetProperty("node").GetInt32() - 1];
            PointLayoutVariable variable = diagram.Data.GetPresentationPoints(node.ModelId).Select(static point => point.PropertySet?.LayoutVariables?.Find("hierBranch")).OfType<PointLayoutVariable>().First();
            variable.Value = branch.GetProperty("style").GetString();
        }

        if (test.TryGetProperty("reversed", out _) && definition.Root.Children.OfType<VariableListElement>().Any(static list => list.Variables.Direction is not null))
        {
            diagram.SetReversed(true);
        }

        return (frame, definition, test);
    }

    private static IEnumerable<string> Expected(JsonElement test)
    {
        return test.GetProperty("shapes").EnumerateArray().Select(static shape => Describe(
            shape.GetProperty("label").GetString(),
            shape.TryGetProperty("paragraphs", out JsonElement paragraphs) ? string.Join('|', paragraphs.EnumerateArray().Select(static paragraph => paragraph.GetProperty("text").GetString())) : string.Empty)).Order(StringComparer.Ordinal);
    }

    // The shapes that show: those with a visible geometry, and those without one that have a text. A hidden text goes into the last visible space before it that shows
    // the same nodes (docs/smartart/engine-notes.md).
    private static IEnumerable<string> Actual(PresentationBuild build)
    {
        var shapes = new List<(PresentationInstance Instance, string Text, bool IsFilled)>();
        foreach (PresentationInstance instance in build.Instances.Where(static instance => instance.HasShape))
        {
            string text = Text(instance);
            bool isHidden = instance.Shape!.HideGeometry;
            int target = !isHidden || instance.Algorithm?.Type != AlgorithmType.Text ? -1 : shapes.FindLastIndex(shape =>
                !shape.IsFilled && shape.Instance is { Shape.HideGeometry: false, Algorithm.Type: AlgorithmType.Space } && shape.Instance.PresentationOf.SequenceEqual(instance.PresentationOf));
            if (target >= 0)
            {
                shapes[target] = (shapes[target].Instance, text, true);
            }
            else if (!isHidden || text.Length > 0)
            {
                shapes.Add((instance, text, false));
            }
        }

        return shapes.Select(static shape => Describe(shape.Instance.StyleLabel, shape.Text)).Order(StringComparer.Ordinal);
    }

    private static string Text(PresentationInstance instance)
    {
        return instance.Algorithm?.Type == AlgorithmType.Text ? string.Join('|', instance.PresentationOf.Select(static point => point.TextBody?.GetPlainText() ?? string.Empty)) : string.Empty;
    }

    private static string Describe(string? label, string text)
    {
        return label + ":" + text;
    }

    private static SmartArtNodeSpec Node(JsonElement node)
    {
        return node.ValueKind == JsonValueKind.String
            ? new SmartArtNodeSpec(node.GetString())
            : new SmartArtNodeSpec(
                node.GetProperty("text").GetString(),
                node.TryGetProperty("nodes", out JsonElement children) ? [.. children.EnumerateArray().Select(Node)] : null,
                node.TryGetProperty("assistant", out JsonElement assistant) && assistant.GetBoolean());
    }

    private static JsonDocument Read(string family, string layout)
    {
        return JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(string.Create(CultureInfo.InvariantCulture, $"corpus/smartart/oracle/{family}/{layout}.json"))));
    }
}
