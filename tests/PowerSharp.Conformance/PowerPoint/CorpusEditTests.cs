// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Conformance.Conversion;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Decks of the corpus after edits of their structure: slides that are copied, removed and moved, slides that go to another deck, masters and layouts that are replaced, shapes that are removed. The package that is written
/// has no fault that the file did not have before (TR-PPTX-003).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-PPTX-003")]
public sealed partial class CorpusEditTests
{
    private static readonly SortedDictionary<string, Func<Presentation, Presentation>> s_edits = new(StringComparer.Ordinal)
    {
        ["shuffle"] = Shuffle,
        ["masters"] = Masters,
        ["strip"] = Strip,
        ["import"] = Import,
        ["match"] = Match,
    };

    /// <summary>Gets each edit with each deck of the PPTX format that is neither hostile nor malformed.</summary>
    public static IEnumerable<(string Edit, string Id)> Cases =>
        from edit in s_edits.Keys
        from file in CorpusApi.Query("not hostile and not malformed")
        where file.Format == "pptx"
        select (edit, file.Id);

    [TestMethod]
    [DynamicData(nameof(Cases))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void EditedDeck_HasNoNewFault(string edit, string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive($"The file {id} is not in the cache of the corpus.");
        }

        byte[] input = file.ReadAllBytes();
        byte[] written;
        using (var deck = Presentation.Load(input))
        {
            Presentation edited = s_edits[edit](deck);
            using var output = new MemoryStream();
            edited.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = PowerSharp.Rendering.RenderingLayoutServices.Default });
            written = output.ToArray();
            if (!ReferenceEquals(edited, deck))
            {
                edited.Dispose();
            }
        }

        PowerPointDecks.Write("edits", $"{edit}-{id.Replace('/', '_')}.pptx", written);
        HashSet<string> known = [.. PackageIntegrity.Find(input).Select(Key)];
        string[] faults = [.. PackageIntegrity.Find(written).Where(fault => !known.Contains(Key(fault)))];
        Assert.IsEmpty(faults, $"{faults.Length} faults:\n{string.Join('\n', faults.Take(20))}");
        using (var loaded = Presentation.Load(written))
        {
            string[] repairs = [.. loaded.LoadReport.Repairs.Where(static repair => repair.Code.ToString() != "PS2110").Select(static repair => repair.Code + " " + repair.Description)];
            Assert.IsTrue(repairs.Length == 0 || HasRepairs(input), string.Join('\n', repairs));
        }

        _ = SchemaAssert.RequireSchemas();
        HashSet<string> errors = [.. Schema(input).Select(static finding => Key(finding.Message))];
        string[] findings = [.. Schema(written).Where(finding => !errors.Contains(Key(finding.Message))).Select(static finding => finding.ToString())];
        Assert.IsEmpty(findings, $"{findings.Length} schema errors:\n{string.Join('\n', findings.Take(15))}");
    }

    private static bool HasRepairs(byte[] input)
    {
        using var deck = Presentation.Load(input);
        return deck.LoadReport.Repairs.Count > 0;
    }

    private static IEnumerable<SchemaFinding> Schema(byte[] content)
    {
        return OutputValidators.PackageFindings(PrintedChartSchema.Convert(content));
    }

    // A fault without the numbers of parts and shapes, which change with an edit.
    private static string Key(string fault)
    {
        return Numbers().Replace(fault, "#");
    }

    private static Presentation Shuffle(Presentation deck)
    {
        foreach (Slide slide in deck.Slides.ToArray())
        {
            _ = deck.Slides.InsertCopy(slide.Index + 1, slide, new CloneOptions { IncludeComments = true });
        }

        for (int i = deck.Slides.Count - 1; i >= 0; i -= 3)
        {
            deck.Slides.RemoveAt(i);
        }

        if (deck.Slides.Count > 1)
        {
            deck.Slides.Move(deck.Slides[^1], 0);
        }

        return deck;
    }

    private static Presentation Masters(Presentation deck)
    {
        SlideMaster first = deck.Masters[0];
        SlideMaster copy = deck.Masters.AddCopy(first);
        Slide? slide = deck.Slides.Count > 0 ? deck.Slides[0] : null;
        if (slide is { Layout: { } layout } && layout.Master is { } own)
        {
            slide.ApplyLayout(copy.Layouts.FirstOrDefault(other => other.LayoutType == SlideLayoutKind.Blank) ?? copy.Layouts[0]);
            _ = own.Layouts.AddCopy(layout);
        }

        deck.Masters.Remove(first, copy);
        _ = deck.Masters.RemoveUnused(ignorePreserve: true);
        foreach (SlideMaster master in deck.Masters)
        {
            _ = master.Layouts.RemoveUnused();
        }

        return deck;
    }

    private static Presentation Strip(Presentation deck)
    {
        foreach (Slide slide in deck.Slides.ToArray())
        {
            Slide copy = deck.Slides.AddCopy(slide);
            for (int i = slide.Shapes.Shapes.Count - 1; i >= 0; i--)
            {
                (i % 2 == 0 ? slide : copy).Shapes.Shapes.RemoveAt(i);
            }

            slide.RemoveNotes();
            if (deck.Slides.Count > 60)
            {
                break;
            }
        }

        return deck;
    }

    private static Presentation Import(Presentation deck)
    {
        return ImportInto(deck, ImportLayoutPolicy.KeepSourceFormatting);
    }

    private static Presentation Match(Presentation deck)
    {
        return ImportInto(deck, ImportLayoutPolicy.MatchDestination);
    }

    private static Presentation ImportInto(Presentation deck, ImportLayoutPolicy policy)
    {
        var target = Presentation.Create();
        _ = target.Slides.Add(target.Layouts[0]).EnsureNotes().Text = "Own notes";
        Slide[] slides = [.. deck.Slides.Take(25)];
        if (slides.Length > 0)
        {
            _ = target.Importer.ImportSlides(deck, slides, 0, new CloneOptions { Layout = policy, IncludeComments = true });
            _ = target.Importer.ImportSlides(deck, [slides[^1]], 1, new CloneOptions { Layout = policy, IncludeComments = true });
            target.Slides.Move(target.Slides[^1], 0);
            target.Slides.RemoveAt(1);
        }

        return target;
    }

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Numbers();
}
