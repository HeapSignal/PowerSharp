// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effective;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-205")]
[Requirement("FR-FMT-206")]
[Requirement("FR-FMT-210")]
public sealed class StyleReferenceTests
{
    [TestMethod]
    public void TheReferenceColor_ReplacesPhClr_WithBothTransforms()
    {
        var deck = new FormatDeck();
        PowerSharp.Themes.ShapeStyleReference style = FormatDeck.Style(0, 2, 0);
        style.Fill = new(2, FormatDeck.Blue.Lighter(Ratio.FromPercent(10)));
        deck.Slide.Style = style;

        var fill = (SolidFill)deck.Slide.GetEffectiveFormat().Fill.Value;

        Assert.AreEqual(FormatDeck.Blue.Lighter(Ratio.FromPercent(10)).Darker(Ratio.FromPercent(25)), fill.Color);
    }

    [TestMethod]
    public void BackgroundFillStyles_StartAt1001()
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(0, 1002, 0);

        Assert.AreEqual(Fill.Solid(FormatDeck.Blue), deck.Slide.GetEffectiveFormat().Fill.Value);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1000)]
    public void ZeroAndTheNoFillIndex_DeclareNoFill(int index)
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(0, index, 0);

        EffectiveValue<Fill> fill = deck.Slide.GetEffectiveFormat().Fill;

        Assert.AreEqual(Fill.None, fill.Value);
        Assert.AreEqual(SourceLevel.ShapeStyle, fill.Source);
        Assert.IsFalse(deck.Pages.Sink.Diagnostics.Any(static d => d.Code.ToString() == "PS1006"));
    }

    // What PowerPoint draws (chapter 10 open question 42).
    [TestMethod]
    [DataRow(99, 3)]
    [DataRow(1099, 1003)]
    public void AnIndexPastTheEndOfAList_GivesItsLastEntry(int index, int last)
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(0, last, 0);
        Fill expected = deck.Slide.GetEffectiveFormat().Fill.Value;
        deck.Slide.Style = FormatDeck.Style(0, index, 0);

        Assert.AreEqual(expected, deck.Slide.GetEffectiveFormat().Fill.Value);
        Assert.IsTrue(deck.Pages.Sink.Diagnostics.Any(static d => d.Code.ToString() == "PS1006"));
    }

    // What PowerPoint draws (chapter 08 open question 3).
    [TestMethod]
    public void AReferenceWithoutAColor_MakesPhClrBlack()
    {
        var deck = new FormatDeck();
        PowerSharp.Themes.ShapeStyleReference style = FormatDeck.Style(0, 1, 0);
        style.Fill = new(1, null);
        deck.Slide.Style = style;
        PowerSharp.Themes.ThemeFormats formats = deck.Pages.Master.Theme.Formats;
        formats.SetFillStyle(0, Fill.Solid(ColorSpec.FromScheme(ThemeColorName.PlaceholderColor)));

        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), deck.Slide.GetEffectiveFormat().Fill.Value);
    }
    [TestMethod]
    public void APlaceholderWithoutStyle_UsesTheNearestInItsChain()
    {
        var deck = new FormatDeck();
        deck.Master.Style = FormatDeck.Style(0, 1002, 0);
        deck.Layout.Style = FormatDeck.Style(0, 2, 0);

        var fill = (SolidFill)deck.Slide.GetEffectiveFormat().Fill.Value;

        Assert.AreEqual(FormatDeck.Blue.Darker(Ratio.FromPercent(25)), fill.Color);
    }

    // Measured with PowerPoint 16.118.1 for macOS (corpus/formatting/inheritance): "layout 1, nothing: body 14" and "layout 1, own style".
    [TestMethod]
    public void AStyle_WinsOverWhatTheNextPlaceholdersDeclare()
    {
        var deck = new FormatDeck();
        deck.Master.Format.Fill = Fill.Solid(FormatDeck.Red);
        deck.Master.Format.Line = new LineProperties(new Length(76_200), fill: Fill.Solid(FormatDeck.Red));
        deck.Layout.Style = FormatDeck.Style(2, 2, 2);

        EffectiveShapeFormat format = deck.Slide.GetEffectiveFormat();

        Assert.AreEqual((SourceLevel.ShapeStyle, SourceLevel.ShapeStyle), (format.Fill.Source, format.Line.Width.Source));
        Assert.AreEqual(new Length(25_400), format.Line.Width.Value);

        deck.Layout.Format.Fill = Fill.Solid(FormatDeck.Green);
        Assert.AreEqual(Fill.Solid(FormatDeck.Green), deck.Slide.GetEffectiveFormat().Fill.Value);
    }

    // "layout 4, nothing: body 13" has no line, and "layout 4, own line color: body 13" has the width and the dashes of the master's style.
    [TestMethod]
    public void IndexZero_TakesTheLineAwayAndLeavesItsOtherProperties()
    {
        var deck = new FormatDeck();
        deck.Master.Style = FormatDeck.Style(2, 2, 2);
        deck.Layout.Style = FormatDeck.Style(0, 0, 0);

        EffectiveShapeFormat none = deck.Slide.GetEffectiveFormat();
        Assert.AreEqual((Fill.None, false, (EffectProperties)EffectList.Empty), (none.Fill.Value, none.Line.IsVisible, none.Effects.Value));

        deck.Slide.Format.Line = new LineProperties(fill: Fill.Solid(FormatDeck.Red));
        EffectiveLine line = deck.Slide.GetEffectiveFormat().Line;
        Assert.AreEqual((true, new Length(25_400), (LineDash)LineDash.Preset(PresetLineDash.Dash)), (line.IsVisible, line.Width.Value, line.Dash.Value));
    }

    [TestMethod]
    public void TheDrawnPage_SuppliesTheStyles()
    {
        var deck = new FormatDeck();
        deck.Master.Style = FormatDeck.Style(0, 2, 0);
        PowerSharp.Themes.ThemeFormats overridden = deck.Pages.Master.Theme.Formats.Clone();
        overridden.SetFillStyle(1, Fill.Solid(ColorSpec.FromScheme(ThemeColorName.Accent6)));
        deck.Pages.Slide.ThemeOverride = new() { Formats = overridden };

        Assert.AreEqual(Fill.Solid(ColorSpec.FromScheme(ThemeColorName.Accent6)), deck.Master.GetEffectiveFormat(deck.Pages.Slide).Fill.Value);
        Assert.AreNotEqual(Fill.Solid(ColorSpec.FromScheme(ThemeColorName.Accent6)), deck.Master.GetEffectiveFormat().Fill.Value);
    }
}
