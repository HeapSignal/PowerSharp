// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// The round trip of comment fixtures and the units of the comment positions (T07.16.07; TR-DOM-005, TR-DOM-012, FR-DOM-175). Legacy, threaded legacy and modern decks made by PowerPoint
/// (corpus/fixtures/comments/New-CommentDecks.ps1) come from the corpus; the other modern fixture, with every anchor kind, is written by the library.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-DOM-005")]
[Requirement("FR-DOM-175")]
public sealed class CommentRoundTripTests
{
    [TestMethod]
    [DataRow(CommentStorage.Legacy)]
    [DataRow(CommentStorage.Modern)]
    public void GeneratedFixture_RoundTripsWithoutSemanticDiff(CommentStorage storage)
    {
        byte[] package = Fixture(storage);

        using (Presentation presentation = FixtureRoundTrip.Load(package))
        {
            Comment[] comments = [.. presentation.Slides[0].Comments];
            Assert.AreEqual(storage == CommentStorage.Modern ? 4 : 1, comments.Length);
            Assert.AreEqual(2, comments[0].Replies.Count);
            if (storage == CommentStorage.Modern)
            {
                CollectionAssert.AreEquivalent(
                    new[] { typeof(SlideAnchor), typeof(ShapeAnchor), typeof(TextRangeAnchor), typeof(UnknownAnchor) },
                    comments.Select(static c => c.Anchor.GetType()).ToArray());
                Assert.AreEqual(CommentStatus.Resolved, comments[0].Status);
            }
        }

        FixtureRoundTrip.AssertNoSemanticDiff("comments-" + storage, package);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void PowerPointFixtures_LoadAndRoundTrip()
    {
        foreach (CorpusFile file in FixtureRoundTrip.PowerPointFixtures("feature:fixture-comment"))
        {
            byte[] package = file.ReadAllBytes();
            using (Presentation presentation = FixtureRoundTrip.Load(package))
            {
                Comment first = presentation.Slides[0].Comments[0];

                // New-CommentDecks.ps1 adds the first comment at 72 pt, 36 pt.
                Assert.AreEqual(At(72, 36), first.Position, file.Id);
                if (file.Id.Contains("threaded", StringComparison.Ordinal))
                {
                    Assert.AreEqual("First reply|Second reply", string.Join('|', first.Replies.Select(static r => r.Text)));
                }
            }

            FixtureRoundTrip.AssertNoSemanticDiff(file.Id, package);
        }
    }

    // On the second slide the script puts the comments on objects, 20 by 10 points from their corner; PowerPoint said where it sees them on the slide.
    [TestMethod]
    [Requirement("TR-DOM-012")]
    [Requirement("SR-DOM-056")]
    public void PowerPointModernFixture_HasPositionsInEmuFromTheAnchoredObject()
    {
        CorpusFile? file = FixtureRoundTrip.PowerPointFixtures("feature:fixture-comment").SingleOrDefault(static file => file.Id == "team-authored/comments-modern");
        if (file is null)
        {
            Assert.Inconclusive("The corpus has no deck team-authored/comments-modern.");
        }

        using Presentation presentation = FixtureRoundTrip.Load(file.ReadAllBytes());
        Assert.AreSequenceEqual(
            [At(72, 36), At(0, 0), At(300, 200), new Point2D(new Length(6_356_350), new Length(1_273_175))],
            presentation.Slides[0].Comments.Select(static comment => comment.Position!.Value));
        Assert.IsTrue(presentation.Slides[0].Comments.All(static comment => comment.Anchor is SlideAnchor && comment.Storage == CommentStorage.Modern));

        Slide slide = presentation.Slides[1];
        var seen = new Dictionary<string, Point2D> { ["On the shape"] = At(220, 160), ["On words"] = At(220, 160), ["On the table"] = At(520, 310), ["On the line"] = At(120, 410), ["Resolved"] = At(220, 160) };
        foreach (Comment comment in slide.Comments.Where(static comment => comment.Position is not null))
        {
            uint id = comment.Anchor is TextRangeAnchor range ? range.ShapeId : ((ShapeAnchor)comment.Anchor).ShapeId;
            Rect2D frame = slide.Shapes.FindById(id)!.GetSlideBounds(BoundsKind.Frame);
            Point2D place = comment.Position!.Value;
            Assert.AreEqual(seen[comment.Text], new Point2D(frame.X + place.X, frame.Y + place.Y), comment.Text);
        }

        Assert.AreEqual(new TextRangeAnchor(((ShapeAnchor)slide.Comments[0].Anchor).ShapeId, ((ShapeAnchor)slide.Comments[0].Anchor).CreationId, 2, 5), slide.Comments[1].Anchor);
        Assert.AreEqual("Without a position", slide.Comments.Single(static comment => comment.Position is null).Text);
        Assert.AreEqual("Resolved", slide.Comments.Single(static comment => comment.Status == CommentStatus.Resolved).Text);
    }

    [TestMethod]
    [Requirement("TR-DOM-012")]
    public void ModernPosition_IsWrittenInEmu()
    {
        byte[] package = Fixture(CommentStorage.Modern);

        XNamespace p188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using Stream part = zip.Entries.Single(static entry => entry.FullName.StartsWith("ppt/comments/modernComment", StringComparison.Ordinal)).Open();
        XElement position = XDocument.Load(part).Root!.Elements(p188 + "cm").First().Element(p188 + "pos")!;

        Assert.AreEqual("914400", position.Attribute("x")!.Value);
        Assert.AreEqual("457200", position.Attribute("y")!.Value);
    }

    // PowerPoint 16.0 build 20625 writes a comment added at (72 pt, 36 pt) as p:pos x="576" y="288": eighth points.
    [TestMethod]
    public void LegacyPosition_IsWrittenInEighthPoints()
    {
        byte[] package = Fixture(CommentStorage.Legacy);

        XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
        XElement position = XDocument.Parse(FixtureRoundTrip.Part(package, "ppt/comments/comment1.xml")).Root!.Element(p + "cm")!.Element(p + "pos")!;

        Assert.AreEqual("576", position.Attribute("x")!.Value);
        Assert.AreEqual("288", position.Attribute("y")!.Value);
        using Presentation again = FixtureRoundTrip.Load(package);
        Assert.AreEqual(At(72, 36), again.Slides[0].Comments[0].Position);
    }

    // 1 pt is 12700 EMU.
    private static Point2D At(int xPoints, int yPoints)
    {
        return new Point2D(new Length(xPoints * 12_700L), new Length(yPoints * 12_700L));
    }

    internal static byte[] Fixture(CommentStorage storage)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        _ = FixtureRoundTrip.Replace(
            builder,
            MinimalPptx.SlidePartName,
            "</p:spTree>",
            "<p:sp><p:nvSpPr><p:cNvPr id=\"10\" name=\"Box\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Commented text</a:t></a:r></a:p></p:txBody></p:sp></p:spTree>");
        using Presentation presentation = FixtureRoundTrip.Load(builder.Build());
        Commenter author = presentation.Commenters.Add("PowerSharp team", "PT");
        SlideCommentList comments = presentation.Slides[0].Comments;
        var created = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var options = new CommentOptions { Storage = storage, Position = At(72, 36), Created = created };

        Comment first = comments.Add(author, "Parent", options);
        _ = first.AddReply(author, "First reply", created);
        _ = first.AddReply(author, "Second reply", created);
        if (storage == CommentStorage.Modern)
        {
            first.Status = CommentStatus.Resolved;
            comments.Add(author, "On the shape", options).Anchor = new ShapeAnchor(10, null);
            comments.Add(author, "On text", options).Anchor = new TextRangeAnchor(10, null, 0, 9);
            comments.Add(author, "Elsewhere", options).Anchor = new UnknownAnchor(
                "<p188:unknownAnchor xmlns:p188=\"http://schemas.microsoft.com/office/powerpoint/2018/8/main\"/>");
        }

        return FixtureRoundTrip.Save(presentation);
    }
}
