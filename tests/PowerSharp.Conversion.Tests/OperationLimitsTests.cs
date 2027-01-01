// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Merging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

/// <summary>The limits of operations over several inputs or outputs (spec 34 section 8.2) are those of the options: what a caller sets counts, in both directions.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-130")]
public sealed class OperationLimitsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("FR-LOW-040")]
    public void Merge_HasTheSourcesThatItsLimitsAllow()
    {
        using Presentation one = MergeDecks.Deck("A", 1);
        using Presentation two = MergeDecks.Deck("B", 1);
        MergeSource[] sources = [new(Presentation: one), new(Presentation: two)];
        var sink = new CollectingDiagnosticsSink();
        MergeOptions options = new() { Load = Load(ResourceLimits.Server with { MaxMergeSources = 1 }), Output = new ConvertOptions { Diagnostics = sink } };

        AssertExceeded(LimitIds.MaxMergeSources, 1, 2, () => PresentationMerger.Merge(sources, Stream.Null, options));
        AssertExceeded(LimitIds.MaxMergeSources, 1, 2, () => PresentationMerger.Merge(sources, "out.pptx", options));
        AssertExceeded(LimitIds.MaxMergeSources, 1, 2, () => PresentationMerger.MergeToPresentation(sources, options).Dispose());
        Assert.AreEqual(3, sink.Diagnostics.Count(static item => item.Code.ToString() == "PS0511"));
        using Presentation merged = PresentationMerger.MergeToPresentation(sources, options with { Load = Load(ResourceLimits.Server with { MaxMergeSources = 2 }) });
        Assert.HasCount(2, merged.Slides);
    }

    [TestMethod]
    [Requirement("FR-LOW-040")]
    public void Merge_MayHaveMoreSourcesThanTheDefault_WhenItsLimitsSaySo()
    {
        MergeSource[] sources = [.. Enumerable.Repeat(new MergeSource("missing.pptx"), PresentationMerger.MaxMergeSources + 1)];

        AssertExceeded(LimitIds.MaxMergeSources, 1000, 1001, () => PresentationMerger.Merge(sources, Stream.Null));

        // It goes on to the first source, which does not exist.
        _ = Assert.Throws<IOException>(() => PresentationMerger.Merge(sources, Stream.Null, new MergeOptions { Load = Load(ResourceLimits.TrustedDesktop) }));
    }

    [TestMethod]
    [Requirement("FR-LOW-032")]
    public void Batch_HasTheInputsThatItsLimitsAllow()
    {
        using var folder = new TestTempDirectory();
        var sink = new CollectingDiagnosticsSink();
        var options = new ConvertOptions { Format = ExportFormat.Pdf, Diagnostics = sink, Load = Load(ResourceLimits.Server with { MaxBatchInputs = 2 }) };

        AssertExceeded(LimitIds.MaxBatchInputs, 2, 3, () => Converter.ConvertBatch(["a.pptx", "b.pptx", "c.pptx"], folder.Path, options));
        Assert.AreEqual("PS0511", Assert.ContainsSingle(sink.Diagnostics).Code.ToString());
        Assert.HasCount(2, Converter.ConvertBatch(["a.pptx", "b.pptx"], folder.Path, options).Items);
    }

    [TestMethod]
    [DataRow(ExportFormat.Png)]
    [DataRow(ExportFormat.Svg)]
    [DataRow(ExportFormat.Emf)]
    [DataRow(ExportFormat.Xaml)]
    [Requirement("FR-LOW-025")]
    public void Conversion_WritesTheOutputsThatItsLimitsAllow(ExportFormat format)
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = FormatDispatchTests.Deck(3);
        string output = Path.Combine(folder.Path, "deck" + ExportFormats.GetDefaultExtension(format));
        ConvertOptions options = new() { Format = format, Load = Load(ResourceLimits.Server with { MaxPerSlideOutputs = 2 }) };

        AssertExceeded(LimitIds.MaxPerSlideOutputs, 2, 3, () => Converter.Convert(deck, output, options, TestContext.CancellationToken));
        Assert.IsEmpty(Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories));
        ConversionResult two = Converter.Convert(deck, output, options with { Slides = SlideSelection.Parse("1-2") }, TestContext.CancellationToken);
        Assert.AreEqual(2, two.PageCount);
    }

    [TestMethod]
    [Requirement("FR-LOW-025")]
    public void Conversion_WithoutLimits_HasThoseOfThePresentation()
    {
        using var folder = new TestTempDirectory();
        using var saved = new MemoryStream();
        using (Presentation deck = FormatDispatchTests.Deck(3))
        {
            deck.Save(saved, DocumentFormat.Pptx);
        }

        saved.Position = 0;
        using var loaded = Presentation.Load(saved, Load(ResourceLimits.Server with { MaxPerSlideOutputs = 2 }));

        AssertExceeded(LimitIds.MaxPerSlideOutputs, 2, 3, () => Converter.ConvertPerSlide(loaded, ExportFormat.Png, folder.Path, static slide => slide.Number + ".png"));

        // One file for all slides is no output for each of them.
        Assert.AreEqual(3, Converter.Convert(loaded, Path.Combine(folder.Path, "deck.pdf"), new ConvertOptions(), TestContext.CancellationToken).PageCount);
    }

    [TestMethod]
    [Requirement("FR-LOW-025")]
    public void Handout_CountsItsPagesAndNotItsSlides()
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = FormatDispatchTests.Deck(3);
        string output = Path.Combine(folder.Path, "deck.png");
        ConvertOptions options = new() { Load = Load(ResourceLimits.Server with { MaxPerSlideOutputs = 1 }), Rendering = new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Three } } };

        Assert.AreEqual(1, Converter.Convert(deck, output, options, TestContext.CancellationToken).PageCount);
        AssertExceeded(
            LimitIds.MaxPerSlideOutputs, 1, 2, () => Converter.Convert(deck, output, options with { Overwrite = true, Rendering = new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Two } } }, TestContext.CancellationToken));
    }

    private static LoadOptions Load(ResourceLimits limits)
    {
        return new LoadOptions { Limits = limits };
    }

    private static void AssertExceeded(LimitId limit, long configured, long observed, Action action)
    {
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(action);
        Assert.AreEqual(limit, exception.LimitId);
        Assert.AreEqual(configured, exception.ConfiguredValue);
        Assert.AreEqual(observed, exception.ObservedValue);
        Assert.AreEqual("PS0511", exception.Code.ToString());
    }
}
