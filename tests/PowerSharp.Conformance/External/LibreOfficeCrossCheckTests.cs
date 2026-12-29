// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Conversion;
using PowerSharp.Conformance.Pdf;
using PowerSharp.Conversion;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Testing;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Conformance.External;

/// <summary>
/// The decks of the cross-check subset, written as PPTX, ODP and PPT, in LibreOffice (T36.13.02, T36.13.03, FR-TST-340). The decks are made here, so the job needs no corpus;
/// <c>tools/LibreOfficeCheck</c> does the same for the round-tripped files of the corpus. With <c>POWERSHARP_HARNESS_LOGS</c> the results go to the dashboard.
/// </summary>
[TestClass]
[TestCategory(TestCategories.External)]
[Requirement("FR-TST-340")]
public sealed class LibreOfficeCrossCheckTests
{
    private const string Subset = "cross-check";
    private const string LogVariable = "POWERSHARP_HARNESS_LOGS";

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(1_200_000, CooperativeCancellation = true)]
    [DoNotParallelize]
    public async Task WrittenDecks_OpenInLibreOffice()
    {
        CancellationToken ct = TestContext.CancellationToken;
        var runner = LibreOfficeRunner.Require();
        var comparison = new LibreOfficeComparison(runner, ViewerProgram.Find("POWERSHARP_PDFTOPPM", "pdftoppm"));
        string version = await runner.GetVersionAsync(ct);
        var files = new List<LibreOfficeFile>();
        foreach ((string name, Func<Presentation> build) in Decks())
        {
            using Presentation deck = build();
            foreach (DocumentFormat format in (DocumentFormat[])[DocumentFormat.Pptx, DocumentFormat.Odp, DocumentFormat.Ppt])
            {
                files.Add(await comparison.CheckAsync("generated/" + name, ConversionDecks.Save(deck, format), format.ToString().ToLowerInvariant(), ct: ct));
            }
        }

        string report = LibreOfficeComparison.ToMarkdown(files, version);
        TestContext.WriteLine(report);
        if (Environment.GetEnvironmentVariable(LogVariable) is { Length: > 0 } folder)
        {
            SarifLog.Create(LibreOfficeComparison.ToSarif(files, Subset, version)).WriteTo(Path.Combine(folder, "libreoffice.sarif"));
            await File.WriteAllTextAsync(Path.Combine(folder, "libreoffice.md"), report, ct);
        }

        Assert.IsTrue(files.All(static file => file.IsConverted), report);

        // A blank page would be "opened" as well: every deck has something on its first page.
        Assert.IsTrue(files.All(static file => file.Pages.Count > 0), report);
    }

    private static IEnumerable<(string Name, Func<Presentation> Build)> Decks()
    {
        yield return ("rich", PdfUaTests.RichDeck);
        yield return ("accessible", AccessibleDeck.Create);
        yield return ("conversion", ConversionDecks.Build);
    }
}
