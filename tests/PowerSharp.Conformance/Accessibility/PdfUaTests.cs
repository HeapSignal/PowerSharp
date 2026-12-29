// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Accessibility;
using PowerSharp.Conformance.Pdf;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PdfProfile = PowerSharp.Testing.Conformance.PdfProfile;

namespace PowerSharp.Conformance.Accessibility;

/// <summary>
/// The accessible deck of <c>corpus/accessibility</c> as tagged PDF (T35.13.01, NFR-NFR-211): it declares PDF/UA-1 or PDF/UA-2, and veraPDF finds nothing. For PDF/UA-2 the run also reports how
/// the file meets WCAG 2.2 (T36.14.04). The checkpoints of the Matterhorn Protocol and the decks of the corpus are in <see cref="Pdf.PdfUaTests"/> and <see cref="VeraPdfTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-NFR-211")]
public sealed class PdfUaTests
{
    private const string Name = "accessible-deck";

    [TestMethod]
    [DataRow("pdfua-1")]
    [DataRow("pdfua-2")]
    [DataRow("pdfua-2+wtpdf-accessibility")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void AccessibleDeck_DeclaresWhatWasAsked(string compliance)
    {
        using Presentation deck = AccessibleDeck.Create();

        byte[] file = Export(deck, compliance);

        CollectionAssert.AreEqual(PdfProfiles.FromCompliance(compliance).ToArray(), PdfProfiles.FromMetadata(file)!.ToArray());
    }

    [TestMethod]
    [DataRow("pdfua-1")]
    [DataRow("pdfua-2+wtpdf-accessibility")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void AccessibleDeck_PassesVeraPdf(string compliance)
    {
        using Presentation deck = AccessibleDeck.Create();
        byte[] file = Export(deck, compliance);
        foreach (PdfProfile profile in PdfProfiles.FromCompliance(compliance))
        {
            IReadOnlyList<string> failed = VeraPdf.Validate(file, profile.Flavour, Name);
            Assert.IsEmpty(failed, profile + ": " + string.Join('\n', failed));
        }
    }

    // What the deck itself lacks is a note of the report; what the export breaks fails the test.
    [TestMethod]
    [Requirement("FR-TST-344")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void ExportOfTheAccessibleDeck_BreaksNoSuccessCriterion()
    {
        using Presentation deck = AccessibleDeck.Create();
        VeraPdfReport? pdf = VeraPdf.IsAvailable ? VeraPdf.ValidateAnyFile(Export(deck, "pdfua-2"), "ua2", Name) : null;

        var report = ExportAccessibilityReport.Create(Name, new AccessibilityReporter().Create(deck), pdf);
        AccessibilityLog.Add(report);

        Assert.IsEmpty(report.Criteria.Where(static row => row.Evidence.Any(static item => item.Source == "veraPDF")), report.ToMarkdown());
        Assert.IsEmpty(report.Technical, report.ToMarkdown());
        Assert.AreEqual(pdf is not null, report.IsValidated);
        if (pdf is null)
        {
            Assert.Inconclusive("Only the checks of the library ran. Set " + VeraPdf.CommandVariable + " to the veraPDF command.");
        }
    }

    private static byte[] Export(Presentation deck, string compliance)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, new PdfExportOptions { Compliance = PdfStandard.Parse(compliance), Metadata = new PdfMetadataOptions { Title = AccessibleDeck.Title, Language = "en-US" } });
        return output.ToArray();
    }
}
