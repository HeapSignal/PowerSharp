// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Masters;

/// <summary>Main masters (T22.04.01, FR-PPT-064, FR-PPT-065, FR-PPT-074).</summary>
[TestClass]
public sealed class MainMasterReaderTests
{
    [TestMethod]
    public void Load_Master_HasShapesStylesThemeAndBackground()
    {
        byte[] titleStyle = PptRecords.Atom(0x0FA3, new ByteWriter().U16(1).U32(0x800).U16(1).U32(0x30000).U16(1, 44).ToArray(), 0);
        byte[] bodyStyle = PptRecords.Atom(0x0FA3, new ByteWriter().U16(2).U32(0).U32(0x30000).U16(0, 32).U32(0).U32(0x20000).U16(28).ToArray(), 1);
        byte[] fonts = PptRecords.Container(0x03F2, 0, PptRecords.Container(0x07D5, 0, Font(0, "Arial"), Font(1, "Georgia")));
        var deck = new PptDeck(titleStyle, bodyStyle, PptRecords.CString(3, "Harbor"));
        deck.DocumentRecords.Add(fonts);

        using Presentation presentation = deck.Load();

        SlideMaster master = presentation.Masters.Single();
        Assert.AreEqual(PptDeck.MasterId, master.Id);
        Assert.AreEqual("Harbor", master.Name);
        Assert.AreEqual("Harbor", master.Theme.Name);
        Assert.AreEqual("Georgia", master.Theme.Fonts.Major.Latin.Typeface);
        Assert.AreEqual("Arial", master.Theme.Fonts.Minor.Latin.Typeface);
        Assert.AreEqual(ColorSpec.FromSrgb(0x50, 0x50, 0x50), master.Theme.Colors[ThemeColorSlot.Accent1]);
        Assert.AreEqual(ParagraphAlignment.Center, master.TitleStyle.GetLevel(0)!.Alignment);
        Assert.AreEqual(Length.FromPoints(32), master.BodyStyle.GetLevel(0)!.DefaultRunProperties.Size);
        Assert.AreEqual(Length.FromPoints(28), master.BodyStyle.GetLevel(1)!.DefaultRunProperties.Size);
        Assert.AreEqual("Arial", master.BodyStyle.GetLevel(1)!.DefaultRunProperties.Latin!.Typeface, "Level 2 holds differences from level 1.");
        PptText.AssertSequence(
            [.. master.Shapes.Shapes.Select(static s => s.Placeholder!.Value.Type)],
            PlaceholderRole.Title,
            PlaceholderRole.Body,
            PlaceholderRole.DateTime,
            PlaceholderRole.Footer,
            PlaceholderRole.SlideNumber);
        Assert.HasCount(1, master.Layouts, "A master without slides has a blank layout.");
        CollectionAssert.Contains(deck.Codes, "PS2213");
    }

    [TestMethod]
    public void Load_TwoMastersWithOneId_KeepsBoth()
    {
        var deck = new PptDeck();
        deck.AddMaster(PptDeck.MasterId, PptDeck.Scheme(1, 2, 3, 4, 5, 6, 7, 8));

        using Presentation presentation = deck.Load();

        Assert.HasCount(2, presentation.Masters);
        Assert.AreNotEqual(presentation.Masters[0].Id, presentation.Masters[1].Id);
    }

    [TestMethod]
    public void Load_FooterFormatting_IsInheritedByLayoutsAndSlides()
    {
        // The footer of the master is centered with 12 points; the text itself carries that in the file.
        byte[] style = PptRecords.Atom(PptText.StyleType, new ByteWriter().U32(2).U16(0).U32(0x800).U16(1).U32(2).U32(0x20000).U16(12).ToArray());
        var deck = new PptDeck();
        deck.AddMaster(
            PptDeck.MasterId + 1,
            PptDeck.Drawing(PptDeck.Shape(1028, 1968, 3934, 3792, 4234, PptDeck.MasterFooter, 3, 2, [PptText.Header(4), PptText.Bytes("*"), style, PptDeck.Meta(0x0FFA, 0)])));
        deck.DocumentRecords.Add(PptDeck.HeadersFooters(3, 0, 32, null, null, "Note"));
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId + 1, 7));

        using Presentation presentation = deck.Load();

        TextBody master = ((VectorShape)presentation.Masters[1].Shapes.Shapes[0]).TextBody!;
        Assert.AreEqual(ParagraphAlignment.Center, master.ListStyle.GetLevel(0)!.Alignment);
        Assert.IsNull(master.Paragraphs[0].Properties.Alignment);
        Paragraph footer = ((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0];
        Assert.AreEqual("Note", footer.Text);
        Assert.AreEqual(ParagraphAlignment.Center, footer.GetEffective().Alignment);
        Assert.AreEqual(Length.FromPoints(12), footer.Runs.Single().GetEffective().Size);
    }

    /// <summary>
    /// PowerPoint draws text of the type "other" with the style of the document environment: 18 points and its indents in ppt-shape-types.ppt, whose master says 13 points (measured with
    /// PowerPoint for macOS 16). Text of the other types follows the master.
    /// </summary>
    [TestMethod]
    public void Load_FreeText_FollowsTheDocumentOrTheStyleOfTheMasterForItsType()
    {
        // The document gives other text 18 points, right aligned, and the master 20 points, centered; its body text is bold.
        byte[] other = PptRecords.Atom(0x0FA3, new ByteWriter().U16(1).U32(0x800).U16(1).U32(0x20000).U16(20).ToArray(), 4);
        byte[] body = PptRecords.Atom(0x0FA3, new ByteWriter().U16(1).U32(0).U32(1).U16(1).ToArray(), 1);
        var deck = new PptDeck(other, body);
        deck.DocumentRecords.Add(PptRecords.Container(
            PptRecords.EnvironmentType, 0, PptRecords.Atom(0x0FA3, new ByteWriter().U16(1).U32(0x800).U16(2).U32(0x20000).U16(18).ToArray(), 4)));
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7),
            null,
            PptDeck.Drawing(
                PptDeck.Shape(2050, 0, 0, 500, 500, text: [PptText.Header(4), PptText.Bytes("other")]),
                PptDeck.Shape(2051, 0, 0, 500, 500, text: [PptText.Header(1), PptText.Bytes("body")])));

        using Presentation presentation = deck.Load();

        TextBody[] bodies = [.. presentation.Slides[0].Shapes.Shapes.Select(static s => ((VectorShape)s).TextBody!)];
        EffectiveParagraphProperties first = bodies[0].Paragraphs[0].GetEffective();
        Assert.AreEqual(ParagraphAlignment.Right, first.Alignment);
        Assert.AreEqual(Length.FromPoints(18), first.DefaultRun.Size);
        Assert.IsNull(bodies[0].ListStyle.GetLevel(0), "The text inherits the default text style of the presentation.");
        Assert.AreEqual(Length.FromPoints(20), presentation.Masters[0].TextStyles.Other.GetLevel(0)!.DefaultRunProperties.Size);
        Assert.IsTrue(bodies[1].Paragraphs[0].GetEffective().DefaultRun.Bold);
    }

    private static byte[] Font(ushort instance, string name)
    {
        byte[] body = new byte[68];
        _ = System.Text.Encoding.Unicode.GetBytes(name, 0, name.Length, body, 0);
        return PptRecords.Atom(0x0FB7, body, instance);
    }
}
