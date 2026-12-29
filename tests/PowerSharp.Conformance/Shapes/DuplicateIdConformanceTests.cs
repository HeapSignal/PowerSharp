// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Conformance.Conversion;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Shapes;

/// <summary>
/// The decks of the corpus with duplicate shape identifiers have unique ones after they were loaded and saved, and they are valid (T09.07.05, SR-SHP-082). <see cref="PowerPointDecks"/> hands the saved decks
/// to the check in PowerPoint; <c>corpus/shapes/README.md</c> has its record.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SHP-082")]
public sealed partial class DuplicateIdConformanceTests
{
    private static readonly XNamespace s_mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Gets the decks.</summary>
    public static IEnumerable<string> Files => ShapeDecks.Corpus.Ids().Where(static id => id.Contains("duplicate-ids", StringComparison.Ordinal));

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void RepairedDeck_HasUniqueIdentifiers_AndIsValid(string id)
    {
        byte[] input = ShapeDecks.Corpus.ReadAllBytes(id);
        Assert.IsTrue(Trees(input).Any(static ids => ids.Distinct().Count() < ids.Length), "The deck has no duplicate identifier.");
        using var deck = Presentation.Load(input);
        using var output = new MemoryStream();

        deck.Save(output, DocumentFormat.Pptx);

        byte[] content = output.ToArray();
        PowerPointDecks.Write("repaired-ids", id + ".pptx", content);
        foreach (string[] ids in Trees(content))
        {
            CollectionAssert.AllItemsAreUnique(ids);
        }

        using var again = Presentation.Load(content);
        Assert.IsEmpty(again.LoadReport.Repairs);
        _ = SchemaAssert.RequireSchemas();
        string[] faults = [.. OutputValidators.PackageFindings(content).Select(static finding => finding.ToString())];
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    // The identifiers of each slide. The branches of an alternative stand for the same shape, so only the first one counts.
    private static List<string[]> Trees(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        List<string[]> trees = [];
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => SlidePart().IsMatch(entry.FullName)))
        {
            using Stream part = entry.Open();
            var slide = XElement.Load(part);
            slide.Descendants(s_mc + "Fallback").Remove();
            trees.Add([.. slide.Descendants().Where(static element => element.Name.LocalName == "cNvPr").Select(static element => (string)element.Attribute("id")!)]);
        }

        return trees;
    }

    [GeneratedRegex(@"^ppt/slides/slide\d+\.xml$")]
    private static partial Regex SlidePart();
}
