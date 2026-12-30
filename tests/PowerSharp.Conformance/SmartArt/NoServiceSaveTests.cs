// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// An edited diagram of each P0 layout that is saved without the rendering package: PS1806, no drawing, and a file that PowerPoint opens and lays out (T18.27.06, TR-SMA-017).
/// </summary>
/// <remarks>That PowerPoint lays the diagrams out was measured with PowerPoint for macOS 16.118.1; docs/smartart/engine-notes.md has the result, and <see cref="PowerPointDecks"/> hands the files out.</remarks>
[TestClass]
[Requirement("TR-SMA-017")]
public sealed class NoServiceSaveTests
{
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<SmartArtLayout> Layouts => SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.Priority == "P0").Select(static info => info.Layout);

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [DynamicData(nameof(Layouts))]
    public void EditedDiagram_IsSavedWithoutADrawing_AndTheSaveSaysSo(SmartArtLayout layout)
    {
        (byte[] package, IReadOnlyList<Diagnostic> found) = Save(layout);
        PowerPointDecks.Write("smartart-no-service", layout + ".pptx", package);

        Assert.AreEqual("PS1806", string.Join(' ', found.Select(static one => one.Code.ToString()).Where(static code => code.StartsWith("PS18", StringComparison.Ordinal))));
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        string[] parts = [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => name.StartsWith("ppt/diagrams/", StringComparison.Ordinal))];
        Assert.HasCount(4, parts, string.Join(' ', parts));
        Assert.IsFalse(parts.Any(static name => name.Contains("drawing", StringComparison.Ordinal)), string.Join(' ', parts));
        Assert.DoesNotContain("dataModelExt", FixtureRoundTrip.Part(package, parts.Single(static name => name.Contains("data", StringComparison.Ordinal))));
    }

    /// <summary>The same files in PowerPoint, on the reference runner of the nightly workflow.</summary>
    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [DoNotParallelize]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void EveryLayout_OpensInPowerPoint()
    {
        if (Environment.GetEnvironmentVariable(PowerPointOpenCheck.CommandVariable) is not { Length: > 0 } tool)
        {
            Assert.Inconclusive($"Set {PowerPointOpenCheck.CommandVariable} to powersharp-reference-render.dll on a computer with PowerPoint (the nightly workflow does on the reference runner).");
            return;
        }

        using var folder = new TestTempDirectory();
        _ = PowerPointOpenCheck.Write([.. Layouts.Select(static layout => new RoundTripOutput("no-service-" + layout, "pptx", Save(layout).Package, 1, IsGenerated: true))], folder.Path);

        RoundTripReport report = PowerPointOpenCheck.Judge(PowerPointOpenCheck.Run(tool, CorpusApi.Default.RepositoryRoot, folder.Path));

        TestContext.WriteLine(report.ToString());
        Assert.IsTrue(report.Results.All(static result => result.Outcome == RoundTripOutcome.Passed), report.ToString());
    }

    // The deck comes with a fresh drawing. The edits make it stale, and no service can draw a new one.
    private static (byte[] Package, IReadOnlyList<Diagnostic> Found) Save(SmartArtLayout layout)
    {
        using var presentation = Presentation.Load(new MemoryStream(SmartArtDecks.Build(layout), writable: false));
        SmartArtDiagram diagram = SmartArtDecks.Frames(presentation).Single().Diagram;
        Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
        diagram.Nodes[0].SetText("Edited");
        _ = diagram.Nodes[0].AddChild("Added");
        var sink = new CollectingDiagnosticsSink();
        return (FixtureRoundTrip.Save(presentation, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } }), sink.Diagnostics);
    }
}
