// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The automated part of the acceptance of Strict output (T21.07.05, FR-PPTX-186): what a caller gets who saves as Strict with no other option, in each format of the PPTX family. Every part is
/// valid against the Strict schemas of ISO/IEC 29500-1 and the extension schemas, no part names a Transitional namespace that has a Strict form, and the file loads again as Strict without a repair. docs/testing/manual/strict-output.md is
/// the other part: PowerPoint opens the files. <see cref="StrictSchemaTests"/> validates the same decks with every part written from the model.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-PPTX-186")]
public sealed partial class StrictAcceptanceTests
{
    /// <summary>The built decks and the files of the PPTX family.</summary>
    public static IEnumerable<string> Files()
    {
        return PackageSchemaTests.Files();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void StrictFile_IsValid_AndLoadsWithoutRepair(string id)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] input = PackageSchemaTests.Read(id);
        var validator = new SchemaValidator(sets);
        HashSet<SchemaFindingKey> known = PackageSchemaTests.IsBuilt(id) ? [] : [.. validator.Validate(new MemoryStream(input)).Findings.Select(SchemaFindingKey.Of)];
        using var output = new MemoryStream();
        DocumentFormat format;
        int slides;
        string[] repairsOfTheInput;
        using (Presentation presentation = Load(input, out repairsOfTheInput))
        {
            format = presentation.SourceFormat ?? DocumentFormat.Pptx;
            slides = presentation.Slides.Count;
            presentation.Save(output, format, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });
        }

        PowerPointDecks.Write("strict", id + "." + format.ToString().ToLowerInvariant(), output.ToArray());

        // The schema has a percent string for the percentages of charts, and PowerPoint refuses it. A part of a Strict file that nobody changed is copied as it is.
        SchemaValidationResult result = validator.Validate(new MemoryStream(StrictChartPercentages.ToSchemaForm(output.ToArray())));
        string[] errors = [.. result.Findings.Where(finding => !known.Contains(SchemaFindingKey.Of(finding))).Select(static finding => finding.ToString())];
        using Presentation loaded = Load(output.ToArray(), out string[] repairs);

        if (StrictChartPercentages.FindRefused(input).Count == 0)
        {
            Assert.IsEmpty(StrictChartPercentages.FindRefused(output.ToArray()), id);
        }

        Assert.AreEqual(ConformanceClass.Strict, result.Conformance, id);
        Assert.IsEmpty(errors, $"{id}: {errors.Length} schema errors that the input does not have:\n{string.Join('\n', errors.Take(15))}");
        string[] namesOfTheInput = IsStrict(input) ? TransitionalNames(input) : [];
        CollectionAssert.IsSubsetOf(TransitionalNames(output.ToArray()), namesOfTheInput, id);
        CollectionAssert.IsSubsetOf(repairs.Distinct().ToArray(), repairsOfTheInput, $"{id}: the Strict file needs a repair that the input does not need: {string.Join(' ', repairs)}");
        Assert.AreEqual(format, loaded.SourceFormat ?? DocumentFormat.Pptx, id);
        Assert.AreEqual(slides, loaded.Slides.Count, id);
    }

    // PS21xx is the catalog of the package repairs (spec 21 section 6.10); a repair of the model has the code of its area.
    private static Presentation Load(byte[] package, out string[] repairs)
    {
        var sink = new RecordingDiagnosticsSink();
        var presentation = Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx, Diagnostics = new DiagnosticsOptions { Sink = sink, MinimumSeverity = DiagnosticSeverity.Info } });
        repairs = [.. sink.Codes.Where(static code => code.StartsWith("PS21", StringComparison.Ordinal))];
        return presentation;
    }

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Comments();

    // The parts that declare a namespace of Transitional; a part of the package layer has none.
    // PowerPoint writes the fallbacks of a Strict file with Transitional names, and they are kept (FR-PPTX-183).
    private static bool IsStrict(byte[] package)
    {
        using var presentation = Presentation.Load(new MemoryStream(package));
        return presentation.SourceConformance == OoxmlConformance.Strict;
    }

    private static string[] TransitionalNames(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        List<string> parts = [];
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static e => e.FullName.StartsWith("ppt/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            string xml = Comments().Replace(reader.ReadToEnd(), string.Empty);
            foreach (string name in new[] { "presentationml/2006/main", "drawingml/2006/main", "officeDocument/2006/relationships\"" })
            {
                // PowerPoint refuses an extended chart with the Strict DrawingML namespace, and writes its r:id Transitional too.
                bool isKept = !name.StartsWith("presentationml", StringComparison.Ordinal) && entry.FullName.StartsWith("ppt/charts/chartEx", StringComparison.Ordinal);
                if (!isKept && xml.Contains("=\"http://schemas.openxmlformats.org/" + name, StringComparison.Ordinal))
                {
                    parts.Add(entry.FullName + ": " + name);
                }
            }
        }

        return [.. parts];
    }
}
