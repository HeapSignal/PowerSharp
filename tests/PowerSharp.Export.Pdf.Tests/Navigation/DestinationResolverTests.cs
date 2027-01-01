// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class DestinationResolverTests
{
    [TestMethod]
    [Requirement("FR-PDF-253")]
    public void Handouts_ShowSeveralSlidesOnAPage()
    {
        var destinations = new DestinationResolver([0, 2, 3, 4, 5, 6, 7], 6);

        Assert.IsTrue(destinations.TryGetPage(6, out int first));
        Assert.IsTrue(destinations.TryGetPage(7, out int second));
        Assert.IsFalse(destinations.TryGetPage(1, out _));
        Assert.AreEqual((0, 1), (first, second));
    }

    /// <summary>The last page of a handout is seldom full, and pages with comments come after it.</summary>
    [TestMethod]
    [Requirement("FR-PDF-253")]
    [DataRow(HandoutKind.NineHorizontal, 10, false, "0 0 0 0 0 0 0 0 0 1")]
    [DataRow(HandoutKind.SixVertical, 8, false, "0 0 0 0 0 0 1 1")]
    [DataRow(HandoutKind.Three, 4, true, "0 0 0 1")]
    public void OutlineOfAHandout_LeadsToThePageThatShowsTheSlide(HandoutKind kind, int slides, bool comments, string pages)
    {
        using Presentation deck = TestDeck.Create(slides);
        _ = deck.Slides[0].Comments.Add(deck.Commenters.Add("Ada", "A"), "A comment");

        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Layout = new HandoutPageLayout { Kind = kind, IncludeCommentPages = comments } });

        string text = TestDeck.ExportedPdfText(file);
        string[] kids = [.. Regex.Match(text, @"/Kids\[([^\]]*)\]").Groups[1].Value.Split(" 0 R", StringSplitOptions.RemoveEmptyEntries).Select(static kid => kid.Trim())];
        Assert.AreEqual(pages, string.Join(' ', Regex.Matches(text, @"/Title\(Slide \d+\)[^\n]*?/Dest\[(\d+) 0 R").Select(match => Array.IndexOf(kids, match.Groups[1].Value))));
    }

    [TestMethod]
    [Requirement("FR-PDF-232")]
    [Requirement("FR-PDF-233")]
    public void SlideJumpsAreDestinations_AndShowActionsAreNamed()
    {
        using Presentation deck = TestDeck.Create(3);
        Add(deck, Hyperlink.ToSlide(deck.Slides[2]));
        Add(deck, Hyperlink.NextSlide);
        Add(deck, Hyperlink.LastSlide);

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck);

        string text = TestDeck.ExportedPdfText(file);
        Assert.AreEqual(3, result.Statistics.LinkAnnotations);
        Assert.Contains("/F 4/Dest[", text);
        Assert.Contains("/A<</S/Named/N/NextPage>>", text);
        Assert.Contains("/A<</S/Named/N/LastPage>>", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-232")]
    [Requirement("FR-PDF-004")]
    public void JumpToAHiddenSlide_IsDropped()
    {
        using Presentation deck = TestDeck.Create(3);
        deck.Slides[2].Hidden = true;
        Add(deck, Hyperlink.ToSlide(deck.Slides[2]));

        (_, PdfExportResult result) = TestDeck.Export(deck);

        Assert.AreEqual(0, result.Statistics.LinkAnnotations);
        Assert.IsTrue(result.Summary.Diagnostics.Any(static d => d.Code.ToString() == "PS2721"));
    }

    private static void Add(Presentation deck, Hyperlink link)
    {
        deck.Slides[0].Shapes.Shapes.AddGeometry(PresetShape.Rectangle, TestDeck.Box(50, 60, 100, 40)).ClickAction = link;
    }
}
