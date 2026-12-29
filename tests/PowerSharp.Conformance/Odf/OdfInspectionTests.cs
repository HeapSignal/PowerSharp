// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Odf;

/// <summary>What <see cref="Presentation.Inspect(Stream, InspectOptions?)"/> says of the ODF files of the corpus is what a load finds in them (T23.26.06, FR-DOM-305, FR-DOM-306, FR-DOM-309).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-DOM-305")]
[Requirement("FR-DOM-306")]
public sealed class OdfInspectionTests
{
    /// <summary>The manifest ID of each OpenDocument file that a consumer opens without a repair and without a password.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("(format:odp or format:otp or format:fodp) and not encrypted and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void FileOfTheCorpus_IsInspectedAsItIsLoaded(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        byte[] input = file.ReadAllBytes();
        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(input), new InspectOptions { IncludeContentSummary = true });

        using var loaded = Presentation.Load(input);
        Assert.AreEqual(loaded.SourceFormat, info.Format);
        Assert.HasCount(info.SlideCount!.Value, loaded.Slides);
        Assert.AreEqual(loaded.DeckSize, info.DeckSize);
        Assert.AreEqual(loaded.OdfSource!.Macros.IsPresent, info.HasMacros);
        Assert.AreEqual(loaded.OdfSource.SignatureFiles > 0, info.HasDigitalSignatures);
        Assert.IsFalse(info.IsEncrypted);
        PresentationContentSummary content = info.Content!;
        Assert.AreEqual(loaded.Slides.Count(static slide => slide.Hidden), content.HiddenSlideCount);
        Assert.AreEqual(loaded.Slides.Count(static slide => slide.Notes is not null), content.NotesPageCount);
        Assert.AreEqual(loaded.EnumerateComments().Count(), content.CommentCount);
        AssertSame(loaded.Properties, info.ReadProperties());
    }

    private static void AssertSame(PresentationMetadata expected, PresentationMetadata actual)
    {
        Assert.AreEqual(Describe(expected), Describe(actual));
    }

    private static string Describe(PresentationMetadata properties)
    {
        CoreProperties core = properties.Core;
        ExtendedProperties extended = properties.Extended;
        object?[] values =
        [
            core.Title, core.Subject, core.Creator, core.Keywords, core.Description, core.LastModifiedBy, core.Revision, core.Language, core.Created, core.Modified, core.LastPrinted, core.Category,
            extended.Application, extended.AppVersion, extended.Template, extended.TotalEditingTime,
            .. properties.Custom.Select(static property => (object)(property.Name + "=" + property.Value)),
        ];
        return string.Join('\n', values);
    }
}
