// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.DocsSite.Slides;

namespace PowerSharp.DocsSite.Tests;

/// <summary>The slides of the first page that answer the visitor (T35.16.08).</summary>
[TestClass]
[TestCategory("FR-PLT-079")]
public sealed class FrontSlidesTests
{
    [TestMethod]
    public void TheHouse_HasASlideForEachTime_AndEveryStoryCanBeFound()
    {
        using Presentation deck = HouseSlides.Build();

        Assert.HasCount(HouseSlides.Times.Count, deck.Slides);
        CollectionAssert.AllItemsAreUnique(HouseSlides.Times.ToArray());
        CollectionAssert.AllItemsAreUnique(HouseSlides.Stories.Select(static s => s.Name).ToArray());
        foreach (HouseStory story in HouseSlides.Stories)
        {
            Assert.IsTrue(story.From >= 0 && story.From <= story.To && story.To < deck.Slides.Count, $"{story.Name} is on slides that exist");
            Assert.IsTrue(story.X >= 0 && story.Y >= 0 && story.X + story.Width <= 1280 && story.Y + story.Height <= 720, $"{story.Name} is on the slide");
            Assert.IsTrue(story.Width >= 24 && story.Height >= 24, $"{story.Name} is large enough to click");
        }
    }

    [TestMethod]
    public void TheMixer_DrawsEveryChoice_AndNoTwoAreTheSame()
    {
        string[] pictures = [.. Enumerable.Range(0, MixSlides.Topics.Count * MixSlides.Tellers.Count * MixSlides.Looks.Count).AsParallel().Select(static i =>
        {
            (int rest, int look) = Math.DivRem(i, MixSlides.Looks.Count);
            (int topic, int teller) = Math.DivRem(rest, MixSlides.Tellers.Count);
            return MixSlides.Picture(topic, teller, look);
        })];

        Assert.HasCount(48, pictures);
        CollectionAssert.AllItemsAreUnique(pictures);
    }

    [TestMethod]
    public void TheMeeting_HasNoSlideThatNobodyCanLeave()
    {
        using Presentation deck = MeetingGame.Build();

        Assert.IsTrue(deck.Slides.Count > 5);
        foreach (Slide slide in deck.Slides)
        {
            Assert.IsTrue(slide.Shapes.Shapes.Any(static s => s.ClickAction is not null), $"slide {slide.Number} has something to click");
        }
    }

    /// <summary>Everything that the first page shows or offers: each slide is drawn, and each file is one that opens.</summary>
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(240_000)] // It draws more than a hundred slides and writes their files.
    public void TheFirstPage_HasAPictureOfEachSlide_AndFilesThatOpen()
    {
        using var folder = new TempRepository();

        FrontData page = new FrontPage(Path.Combine(Repository.Root, "docs", "site", "assets"), folder.Root, static name => "guides/" + name).Write();

        Assert.HasCount(GallerySlides.All.Count, page.Sheet);
        foreach (SheetData item in page.Sheet)
        {
            string svg = File.ReadAllText(Path.Combine(folder.Root, item.Picture));
            Assert.StartsWith("<svg", svg, item.Name);
            Assert.Contains("data-shape=", svg, item.Name);
        }

        using (var gallery = Presentation.Load(Path.Combine(folder.Root, "files", "gallery.pptx")))
        {
            Assert.HasCount(GallerySlides.All.Count, gallery.Slides);
            Assert.IsTrue(gallery.Slides.All(static slide => slide.Transition is not null), "each slide of the show comes with a transition");
        }

        using (var mix = Presentation.Load(Path.Combine(folder.Root, "files", "mix.pptx")))
        {
            Assert.HasCount(page.Mix.Pictures.Count, mix.Slides);
        }

        Assert.HasCount(8, page.Files);
        Assert.Contains("expectText", page.Request);
        Assert.AreNotEqual(File.ReadAllText(Path.Combine(folder.Root, "slides", "harbor.svg")), File.ReadAllText(Path.Combine(folder.Root, "slides", "harbor-changed.svg")));
    }
}
