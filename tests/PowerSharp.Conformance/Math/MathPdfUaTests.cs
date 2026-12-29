// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Charts;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.Pdf;
using PowerSharp.Export.Pdf;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.EquationDecks;

/// <summary>The equation deck as tagged PDF: each equation is a formula with a description, and veraPDF, where it is installed, finds no fault (T19.21.04, TR-MTH-012).</summary>
[TestClass]
[TestCategory(TestCategories.External)]
[Requirement("TR-MTH-012")]
public sealed class MathPdfUaTests
{
    [TestMethod]
    [DataRow("pdfua-1", "ua1")]
    [DataRow("pdfua-2", "ua2")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void EquationDeck_PassesVeraPdf(string compliance, string flavour)
    {
        using var deck = Presentation.Load(MathDecks.Structures());
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, new PdfExportOptions { Compliance = PdfStandard.Parse(compliance), Metadata = new PdfMetadataOptions { Title = "Equations", Language = "en-US" } });

        string[] formulas = [.. ChartPdfUaTests.ReadObjects(output.ToArray()).Values.Where(static body => ChartPdfUaTests.TypeOf(body) == "Formula")];
        Assert.HasCount(MathDecks.Groups().Sum(static group => group.Length), formulas);
        Assert.IsTrue(formulas.All(static body => body.Contains("/Alt", StringComparison.Ordinal)), "A formula has no description.");
        if (!VeraPdf.IsAvailable)
        {
            Assert.Inconclusive("Set " + VeraPdf.CommandVariable + " to the veraPDF command to validate.");
        }

        IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), flavour, "equations-" + flavour);
        Assert.IsEmpty(failed, string.Join("; ", failed));
    }
}
