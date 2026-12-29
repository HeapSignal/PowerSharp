// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Samples.Localization;
using PowerSharp.Shapes;

namespace PowerSharp.Samples.Tests;

/// <summary>The sample of the localization (T40.39.04).</summary>
[TestClass]
public sealed class LocalizationSampleTests
{
    [TestMethod]
    public void Targets_ComeBackIntoTheDeck()
    {
        using Presentation deck = Deck(width: 600);

        string xliff = Translation.Export(deck, "de-DE");
        XliffImportResult result = Translation.Import(deck, Translation.FillTargets(xliff));

        Assert.Contains("Quarterly report", xliff);
        Assert.IsEmpty(result.Issues);
        Assert.AreEqual(result.UnitCount, result.UpdatedUnitCount);
        Assert.AreEqual("de-DE", result.TargetLanguage);
        Assert.AreEqual(PseudoLocalizer.Transform("Quarterly report"), Box(deck).TextBody!.GetPlainText());
        Assert.Contains(PseudoLocalizer.Transform("Quarterly report"), Translation.Export(deck, "fr-FR"));
    }

    [TestMethod]
    public void ANarrowText_IsARisk_AndAWideOneIsNot()
    {
        using Presentation narrow = Deck(width: 130);
        using Presentation wide = Deck(width: 600);

        Assert.HasCount(1, Translation.FindRisks(narrow));
        Assert.IsEmpty(Translation.FindRisks(wide));
    }

    [TestMethod]
    public void Mirroring_MovesTheTextToTheOtherSide()
    {
        using Presentation deck = Deck(width: 600);
        Length left = Box(deck).Transform!.Offset!.Value.X;

        Assert.IsTrue(Translation.Mirror(deck, "ar-SA").Succeeded);

        Assert.AreEqual(deck.DeckSize.Width - left - Length.FromPoints(600), Box(deck).Transform!.Offset!.Value.X);
        Assert.IsFalse(Translation.Mirror(deck, "de-DE").Succeeded);
    }

    private static VectorShape Box(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<VectorShape>().Single();
    }

    private static Presentation Deck(double width)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(60), Length.FromPoints(40), Length.FromPoints(width), Length.FromPoints(30)), "Quarterly report");
        return deck;
    }
}
