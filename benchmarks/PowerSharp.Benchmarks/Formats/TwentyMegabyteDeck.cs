// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.CorpusGen;
using PowerSharp.Pictures;

namespace PowerSharp.Benchmarks.Formats;

/// <summary>The deck of the budgets of the PPT and ODP chapters: 50 slides with texts and shapes and 40 pictures of about half a megabyte, 20 MB in all (NFR-PPT-001, NFR-ODP-001).</summary>
internal static class TwentyMegabyteDeck
{
    public const string Id = "built/50-slides-40-pictures";

    private const int Slides = 50;
    private const int Pictures = 40;

    public static Presentation Create()
    {
        Presentation presentation = CorpusGenerator.CreateEmpty(1);
        var random = new CorpusRandom(1);
        ImageReference[] pictures = [.. Enumerable.Range(0, Pictures).Select(_ => presentation.Images.Add(CorpusGenerator.Jpeg(random.NextUInt64(), 1632, 1224, 40)).Reference)];
        for (int i = 0; i < Slides; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
            TypicalSlide.Fill(slide, random, [pictures[2 * i % Pictures], pictures[((2 * i) + 1) % Pictures]], new SlideContent(Table: false, Chart: false));
        }

        return presentation;
    }

    public static byte[] Save(DocumentFormat format)
    {
        using Presentation presentation = Create();
        return CorpusGenerator.Save(presentation, format);
    }
}
