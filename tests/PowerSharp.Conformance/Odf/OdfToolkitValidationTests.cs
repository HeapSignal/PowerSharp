// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Odf;

/// <summary>
/// The ODP, OTP and FODP files that PowerSharp writes, judged by the validator of the ODF Toolkit (T36.25.02, spec 36 FR-TST-196): a deck that is built here and the decks of the corpus whose files are
/// present. It is inconclusive without the validator; <see cref="OdfSchemaValidationTests"/> checks the same files everywhere with the RELAX NG code of the harness.
/// </summary>
[TestClass]
[TestCategory(TestCategories.External)]
[Requirement("FR-TST-196")]
public sealed class OdfToolkitValidationTests
{
    /// <summary>Gets or sets the context.</summary>
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [DataRow(DocumentFormat.Odp, OdfVersion.Odf12)]
    [DataRow(DocumentFormat.Odp, OdfVersion.Odf13)]
    [DataRow(DocumentFormat.Odp, OdfVersion.Odf14)]
    [DataRow(DocumentFormat.Otp, OdfVersion.Odf13)]
    [DataRow(DocumentFormat.Fodp, OdfVersion.Odf13)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public async Task WrittenFiles_AreValid(DocumentFormat format, OdfVersion version)
    {
        OdfValidation.RequireValidator();
        var files = new List<OdfValidationFile>();
        using (Presentation built = ConversionDecks.Build())
        {
            Add(files, ConversionDecks.Built, built, format, version);
        }

        foreach (CorpusFile file in CorpusApi.Query("format:pptx and not hostile and not malformed").Where(static file => file.IsCached))
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            using var deck = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
            Add(files, file.Id, deck, format, version);
        }

        TestContext.WriteLine(FormattableString.Invariant($"{files.Count} files."));
        await OdfValidation.AssertValidAsync(files, TestContext.CancellationToken);
    }

    private static void Add(List<OdfValidationFile> files, string name, Presentation deck, DocumentFormat format, OdfVersion version)
    {
        foreach (OdfExtensions extensions in (OdfExtensions[])[OdfExtensions.None, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip])
        {
            using var output = new MemoryStream();
            deck.Save(output, format, new SaveOptions { Odp = new OdpSaveOptions { Version = version, Extensions = extensions } });
            files.Add(new OdfValidationFile(name + (extensions == OdfExtensions.None ? " strict" : " extended"), output.ToArray(), extensions != OdfExtensions.None));
        }
    }
}
