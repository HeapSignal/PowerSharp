// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.RichText;

/// <summary>Members of the text model that spec 11 sections 3.1 and 3.4 name, and the check of language tags.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextShortcutTests
{
    private static readonly ColorSpec s_red = ColorSpec.FromHex("#FF0000");

    [TestMethod]
    [Requirement("FR-TXT-320")]
    public void GetAgentText_JoinsParagraphsAndCountsLikeRanges()
    {
        (_, TextBody body) = Body("one\ntwo\vthree");

        Assert.AreEqual(AgentText.GetText(body), body.GetAgentText());
        Assert.AreEqual(AgentText.GetLength(body), body.GetAgentText().Length);
    }

    [TestMethod]
    [Requirement("FR-TXT-087")]
    public void SetHighlight_MarksTheRangeInOneChange_AndNullRemovesIt()
    {
        (Presentation deck, TextBody body) = Body("one two");
        long version = deck.Version;

        body.GetRange(4, 3).SetHighlight(s_red);

        Assert.AreEqual(version + 1, deck.Version);
        Assert.AreEqual("one :False,two:True", Describe(body));
        body.GetRange(0, 7).SetHighlight(null);
        Assert.IsTrue(body.Paragraphs[0].Runs.All(static run => run.Properties.Highlight is null));

        static string Describe(TextBody body)
        {
            return string.Join(',', body.Paragraphs[0].Runs.Select(static run => run.Text + ":" + (run.Properties.Highlight == s_red)));
        }
    }

    [TestMethod]
    [Requirement("FR-TXT-235")]
    public void APatchWithFillAndOutline_SetsBoth_AndLeavesThemWhenTheyAreNull()
    {
        (_, TextBody body) = Body("one");
        Fill fill = Fill.Solid(s_red);
        var outline = LineProperties.Solid(s_red, Length.FromPoints(2));

        body.ApplyRunFormat(new RunFormatPatch { Fill = fill, Outline = outline });
        body.ApplyRunFormat(new RunFormatPatch { Bold = true });

        RunProperties properties = body.Paragraphs[0].Runs.First().Properties;
        Assert.AreEqual((fill, outline, true), (properties.Fill, properties.Outline, properties.Bold));
    }

    [TestMethod]
    [Requirement("FR-TXT-210")]
    public void AFileWithATagThatIsNoLanguage_IsToldOnceAndKept()
    {
        (Presentation deck, TextBody body) = Body("one");
        body.Paragraphs[0].Runs.First().Properties.Language = "en-US";
        _ = body.Paragraphs[0].AppendRun("two");
        body.Paragraphs[0].Runs.Last().Properties.Language = "en-US";
        byte[] file = ObjectDecks.Edit(ObjectDecks.Save(deck), static xml => xml.Replace("lang=\"en-US\"", "lang=\"no language\"", StringComparison.Ordinal));
        var sink = new CollectingDiagnosticsSink();

        var loaded = Presentation.Load(file, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.AreEqual("PS1108", sink.Diagnostics.Single().Code.Value);
        Assert.AreEqual("no language", ((VectorShape)loaded.Slides[0].Shapes.Shapes[^1]).TextBody!.Paragraphs[0].Runs.First().Properties.Language);
    }

    private static (Presentation Deck, TextBody Body) Body(string text)
    {
        var deck = Presentation.Create();
        VectorShape box = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(300), Length.FromPoints(100)), text);
        return (deck, box.TextBody!);
    }
}
