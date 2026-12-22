// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>The choice of the presentation-wide text style (T11.03.02), as measured with PowerPoint 2019.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-134")]
[Requirement("FR-TXT-135")]
public sealed class MasterStyleSelectorTests
{
    [TestMethod]
    [DataRow(PlaceholderRole.Title, TextStyleSelection.Title)]
    [DataRow(PlaceholderRole.CenteredTitle, TextStyleSelection.Title)]
    [DataRow(PlaceholderRole.Subtitle, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.Body, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.Object, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.Chart, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.Table, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.ClipArt, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.Diagram, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.Media, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.Picture, TextStyleSelection.Body)]
    [DataRow(PlaceholderRole.DateTime, TextStyleSelection.PresentationDefault)]
    [DataRow(PlaceholderRole.Footer, TextStyleSelection.PresentationDefault)]
    [DataRow(PlaceholderRole.SlideNumber, TextStyleSelection.PresentationDefault)]
    [DataRow(PlaceholderRole.Header, TextStyleSelection.PresentationDefault)]
    [DataRow(null, TextStyleSelection.PresentationDefault)]
    public void APlaceholderType_SelectsItsStyle(PlaceholderRole? type, object expected)
    {
        foreach (PageKind page in new[] { PageKind.Slide, PageKind.Layout, PageKind.Master })
        {
            Assert.AreEqual((TextStyleSelection)expected, MasterStyleSelector.Select(page, type, isTableCell: false));
        }

        Assert.AreEqual(TextStyleSelection.PresentationDefault, MasterStyleSelector.Select(PageKind.HandoutMaster, type, isTableCell: false));
        TextStyleSelection onNotes = (TextStyleSelection)expected == TextStyleSelection.PresentationDefault ? TextStyleSelection.PresentationDefault : TextStyleSelection.Notes;
        Assert.AreEqual(onNotes, MasterStyleSelector.Select(PageKind.NotesPage, type, isTableCell: false));
        Assert.AreEqual(onNotes, MasterStyleSelector.Select(PageKind.NotesMaster, type, isTableCell: false));
    }

    [TestMethod]
    public void ATableCell_UsesTheOtherStyle()
    {
        Assert.AreEqual(TextStyleSelection.Other, MasterStyleSelector.Select(PageKind.Slide, null, isTableCell: true));
    }

    // Exactly one of the styles applies: the text of a title does not fall back to the default text style.
    [TestMethod]
    public void OneStyleApplies()
    {
        var deck = new TextDeck();
        deck.MasterStyles.Title.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(17);
        deck.MasterStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(20);
        deck.MasterStyles.Other.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(19);
        deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(22);
        deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties.Bold = true;
        var table = new PowerSharp.Tables.Table([new Length(1000)], [new Length(500)]);
        deck.Slide.Shapes.Shapes.Add(table);

        EffectiveRunProperties title = RunOf(Add(deck.Slide, PlaceholderRole.Title)).GetEffective();
        EffectiveRunProperties body = RunOf(Add(deck.Slide, PlaceholderRole.Body)).GetEffective();
        EffectiveRunProperties footer = RunOf(Add(deck.Slide, PlaceholderRole.Footer)).GetEffective();
        EffectiveRunProperties box = RunOf(Add(deck.Slide)).GetEffective();
        EffectiveRunProperties cell = table[0, 0].EnsureTextBody().Paragraphs[0].GetEffectiveEndProperties();

        Assert.AreEqual((Points(17), false), (title.Size, title.Bold));
        Assert.AreEqual((Points(20), false), (body.Size, body.Bold));
        Assert.AreEqual((Points(22), true), (footer.Size, footer.Bold));
        Assert.AreEqual((Points(22), true), (box.Size, box.Bold));
        Assert.AreEqual((Points(19), false), (cell.Size, cell.Bold));
        Assert.AreEqual(SourceLevel.PresentationDefault, box.Explain(RunProperty.Size).Source);
    }

    [TestMethod]
    public void ANotesBody_UsesTheNotesStyle()
    {
        var deck = new TextDeck();
        _ = deck.Presentation.SetNotesMaster(new NotesMaster(deck.Presentation));
        var notes = new NotesPage(deck.Presentation);
        deck.Slide.Notes = notes;
        deck.NotesStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(21);
        deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(22);

        Assert.AreEqual(Points(21), RunOf(Add(notes, PlaceholderRole.Body)).GetEffective().Size);
        Assert.AreEqual(Points(22), RunOf(Add(notes, PlaceholderRole.SlideNumber)).GetEffective().Size);
        Assert.AreEqual(Points(22), RunOf(Add(notes)).GetEffective().Size);
    }

    [TestMethod]
    public void MissingLinks_AreSkipped()
    {
        var deck = new TextDeck();
        deck.MasterStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(20);
        VectorShape alone = Add(deck.Slide, PlaceholderRole.Body);
        Assert.AreEqual(Points(20), RunOf(alone).GetEffective().Size);

        deck.Slide.Layout = null;

        Assert.AreEqual(Points(18), RunOf(alone).GetEffective().Size);
    }
}
