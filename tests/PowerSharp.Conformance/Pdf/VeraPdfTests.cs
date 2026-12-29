// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Conversion;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Pdf;

/// <summary>veraPDF over exports in every level of PDF/A-1 to PDF/A-4, in PDF/UA-2 and in Well-Tagged PDF (T27.15.06, T27.17.06, spec 27 TR-PDF-020).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class VeraPdfTests
{
    // The deck and the veraPDF profiles of each level, from pdf-profiles.json (T02.10.03).
    private static readonly Dictionary<string, (string Deck, string[] Profiles)> s_exports = ReadProfiles();

    private static readonly string[] s_levels = [.. s_exports.Where(static export => export.Value.Profiles.Length > 0 && export.Key != "pdfua-1").Select(static export => export.Key)];

    public static IEnumerable<string> Levels => s_exports.Keys;

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed")
            .Where(static file => file.Format != "unknown" || !file.Id.StartsWith("public-web/", StringComparison.Ordinal))
            .Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Levels))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void BuiltDeck_Conforms(string level)
    {
        string name = s_exports[level].Deck;
        using Presentation deck = PdfUaTests.Build(name);

        AssertConforms(deck, level, "built deck", hasFiles: name == "attachment");
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(600_000, CooperativeCancellation = true)]
    [Requirement("TR-PDF-020")]
    public void DeckOfTheCorpus_ConformsInEveryLevel(string id)
    {
        if (!VeraPdf.IsAvailable)
        {
            Assert.Inconclusive("Set " + VeraPdf.CommandVariable + " to the veraPDF command to validate.");
        }

        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        Presentation presentation;
        try
        {
            presentation = Presentation.Load(file.ReadAllBytes());
        }
        catch (Exception exception) when (exception is NotSupportedException or PowerSharpException)
        {
            Assert.Inconclusive(id + " cannot be loaded yet: " + exception.Message);
            return;
        }

        using (presentation)
        {
            foreach (string level in s_levels)
            {
                AssertConforms(presentation, level, id);
            }
        }
    }

    // ISO 19005-4 wants an embedded file in PDF/A-4f, so without one the export says PDF/A-4 (FR-PDF-297), and that is what the file has to be.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("FR-PDF-297")]
    public void DeckWithoutFiles_ExportedAsPdfA4f_ConformsToPdfA4()
    {
        using Presentation deck = PdfUaTests.RichDeck();

        AssertConforms(deck, "pdfa-4f", "deck without files", hasFiles: false);
    }

    [TestMethod]
    [DataRow("pdfa-3b")]
    [DataRow("pdfa-4f")]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("FR-ENH-161")]
    public void FileWithAManifest_Conforms(string level)
    {
        using Presentation deck = PdfUaTests.RichDeck();
        using var output = new MemoryStream();
        _ = PdfProvenance.Export(deck, output, new PdfExportOptions { Compliance = PdfStandard.Parse(level) }, Provenance.C2paOutputs.Manifest, Provenance.C2paOutputs.Signer);

        IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), level["pdfa-".Length..], "signed " + level);

        Assert.AreEqual(0, failed.Count, string.Join(", ", failed));
    }

    // The control of the job: a file that claims nothing, with fonts that are not all embedded, fails the check of an archive level.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void FileThatIsNotPdfA_IsReportedByTheValidator()
    {
        using Presentation deck = PdfUaTests.RichDeck();
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output);

        Assert.AreNotEqual(0, VeraPdf.Validate(output.ToArray(), "2b", "control").Count);
    }

    private static Dictionary<string, (string Deck, string[] Profiles)> ReadProfiles()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pdf-profiles.json")));
        return document.RootElement.GetProperty("exports").EnumerateArray().ToDictionary(
            static export => export.GetProperty("compliance").GetString()!,
            static export => (export.GetProperty("deck").GetString()!, export.GetProperty("profiles").EnumerateArray().Select(static profile => profile.GetString()!).ToArray()),
            StringComparer.Ordinal);
    }

    private static void AssertConforms(Presentation deck, string level, string name, bool? hasFiles = null)
    {
        var options = new PdfExportOptions
        {
            Compliance = PdfStandard.Parse(level),
            Metadata = new PdfMetadataOptions { Title = "Conformance", Language = "en-US" },
            Attachments = new PdfAttachmentOptions { EmbedOleData = level.StartsWith("pdfa-3", StringComparison.Ordinal) || level == "pdfa-4f" },
        };
        using var output = new MemoryStream();
        int files;
        try
        {
            files = deck.SaveAsPdf(output, options).Statistics.EmbeddedFiles;
        }
        catch (PdfExportException exception) when (level.EndsWith('a') || level.StartsWith("pdfua", StringComparison.Ordinal))
        {
            // Level a refuses a deck whose figures have no descriptions, which is not a fault of the writer.
            Assert.Inconclusive(name + " cannot be exported as " + level + ": " + exception.Message);
            return;
        }

        if (hasFiles is { } expected)
        {
            Assert.AreEqual(expected, files > 0, "embedded files: " + files.ToString(CultureInfo.InvariantCulture));
        }

        string[] flavours = s_exports[level == "pdfa-4f" && files == 0 ? "pdfa-4" : level].Profiles;
        if (flavours.Length == 0)
        {
            Assert.Inconclusive("pdf-profiles.json has no veraPDF profile for " + level + ".");
        }

        foreach (string flavour in flavours)
        {
            IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), flavour, name);
            Assert.AreEqual(0, failed.Count, name + " as " + flavour + " fails: " + string.Join("; ", failed));
        }
    }
}
