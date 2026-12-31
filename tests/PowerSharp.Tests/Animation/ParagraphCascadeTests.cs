// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.RichText.Markdown;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Animation.BuildDeck;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class ParagraphCascadeTests
{
    // The slides hold the text after the edit, so that the new paragraph is taken out first.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-093")]
    public void ANewParagraph_GetsTheEffectThatPowerPointGivesIt()
    {
        Compare(36, static words => words switch
        {
            ["insert", { } at, "level", _, "of", { } kind] => (slide, _) => Insert(slide, Number(at) - 1, () => Add(slide, 2, Number(kind))),
            ["insert", { } at, "of", "mixed"] => (slide, _) => Insert(slide, Number(at) - 1, () => Mix(slide)),
            ["insert", "2", "of", "custom"] => static (slide, _) => Insert(slide, 1, () =>
            {
                AnimationEffect effect = Add(slide, 2, 2);
                slide.Timing!.MainSequence.RemoveEffect(effect.TextBuild!.Effects[1]);
            }),
            ["switch", "mixed", "to", "0", "by", _] => static (slide, _) =>
            {
                Mix(slide);
                slide.Timing!.TextBuilds[0].ShowAsOneObject();
            }
            ,
            _ => null,
        });

        static void Insert(Slide slide, int at, Action animate)
        {
            // The object model gave the level to the paragraph that was at the place before, so that every level is set again.
            TextBody body = Shape(slide).TextBody!;
            int?[] levels = [.. body.Paragraphs.Select(static paragraph => paragraph.Properties.Level)];
            Assert.AreEqual("New", body.Paragraphs[at].Text);
            body.RemoveParagraphAt(at);
            for (int i = 0; i < 3; i++)
            {
                body.Paragraphs[i].Properties.Level = i == 1 ? 1 : null;
            }

            animate();
            _ = body.InsertParagraph(at, "New");
            for (int i = 0; i < 4; i++)
            {
                body.Paragraphs[i].Properties.Level = levels[i];
            }
        }

        static void Mix(Slide slide)
        {
            ShapeTextBuild build = Add(slide, 2, 3).TextBuild!;
            build.Effects[1].Trigger = EffectTrigger.AfterPrevious;
            build.Effects[1].Timing.Duration = TimeSpan.FromSeconds(2);

            // The object model changed the type of the third effect; here a new one takes its place.
            MainSequence sequence = slide.Timing!.MainSequence;
            AnimationEffect wipe = sequence.InsertEffect(2, Shape(slide), EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom), EffectTrigger.OnClick);
            AnimationEffect old = sequence.Effects[3];
            EffectNodes.SetTarget(wipe.Node, 2, old.Target!);
            uint group = wipe.Node.Timing.GroupId!.Value;
            wipe.Node.Timing.GroupId = old.Node.Timing.GroupId;
            _ = BuildListMaintenance.RemoveUnused(slide.Timing, 2, group);
            sequence.RemoveEffect(old);
        }
    }

    [TestMethod]
    [Requirement("FR-ANI-093")]
    public void AnEmptyParagraph_GetsItsEffectWithItsText()
    {
        using Presentation presentation = Built(out TextBody body);

        Paragraph added = body.InsertParagraph(4);
        Assert.AreEqual("0-0 1-1 2-2 3-3", TargetDeck.Ranges(presentation));
        _ = added.AppendRun("New");
        Assert.AreEqual("0-0 1-1 2-2 3-3 4-4", TargetDeck.Ranges(presentation));

        added.Text = "Other";
        body.Paragraphs[1].Text = "";
        body.Paragraphs[1].Text = "Again";
        Assert.AreEqual("0-0 1-1 2-2 3-3 4-4", TargetDeck.Ranges(presentation));

        _ = body.Paragraphs[0].SplitAt(1);
        Assert.AreEqual("0-0 1-1 2-2 3-3 4-4 5-5", TargetDeck.Ranges(presentation));
        body.SetText("A\nB\nC\nD\nE\nF\nG\nH", TextSetMode.ClearFormatting);
        Assert.AreEqual("0-0 1-1 2-2 3-3 4-4 5-5 6-6 7-7", TargetDeck.Ranges(presentation));
    }

    [TestMethod]
    [Requirement("FR-ANI-191")]
    public void ANewLevel_ChangesWhatAParagraphComesWith()
    {
        using Presentation presentation = Built(out TextBody body);
        IReadOnlyList<AnimationEffect> effects = presentation.Slides[0].Timing!.TextBuilds[0].Effects;

        body.Paragraphs[2].Level = 1;
        Assert.AreEqual(EffectTrigger.WithPrevious, effects[2].Trigger);
        body.Paragraphs[0].Level = 1;
        Assert.AreEqual(EffectTrigger.OnClick, effects[0].Trigger, "The first one has nothing to come with.");
        body.Paragraphs[2].DecreaseLevel();
        Assert.AreEqual(EffectTrigger.OnClick, effects[2].Trigger);
    }

    [TestMethod]
    [Requirement("FR-ANI-196")]
    public void EffectsOfRemovedParagraphs_AreReported()
    {
        using Presentation presentation = Built(out TextBody body);
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);

        body.RemoveParagraphAt(1);
        body.SetText("One");

        Assert.AreEqual("0-0", TargetDeck.Ranges(presentation));
        Assert.AreEqual("1 2", string.Join(' ', sink.Diagnostics.Where(static one => one.Code == DiagnosticDescriptors.AnimationEffectsRemoved.Code).Select(static one => one.Arguments.Single().Value)));
        Assert.HasCount(1, presentation.Slides[0].Timing!.Builds);
    }

    private static Presentation Built(out TextBody body)
    {
        Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick).TextBuild!.ShowByLevel();
        body = TargetDeck.Text(presentation);
        return presentation;
    }

    // Measured in PowerPoint 16.0 build 20625: in a text in which only the third paragraph has an effect, a new paragraph gets one when it comes directly before that one.
    [TestMethod]
    [Requirement("FR-ANI-093")]
    [DataRow(0, "3-3")]
    [DataRow(1, "3-3")]
    [DataRow(2, "2-2 3-3")]
    [DataRow(4, "2-2")]
    public void ABuildOfSomeParagraphs_GrowsOnlyBesideThem(int index, string expected)
    {
        using Presentation presentation = TargetDeck.Create();
        AnimationEffect effect = presentation.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(TargetDeck.Text(presentation).Paragraphs[2], EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);

        _ = TargetDeck.Text(presentation).InsertParagraph(index, "New");

        Assert.AreEqual(expected, TargetDeck.Ranges(presentation));
        Assert.AreEqual((TextBuildKind.Custom, (int?)null), (effect.TextBuild!.Kind, effect.TextBuild.Level));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => effect.TextBuild.Reverse = true);
    }

    [TestMethod]
    [Requirement("FR-ANI-093")]
    public void TextThatIsReplacedAsMarkdown_KeepsTheEffectsOfItsParagraphs()
    {
        using Presentation presentation = Built(out TextBody body);
        AnimationEffect second = presentation.Slides[0].Timing!.MainSequence.Effects[1];

        body.SetMarkdown("- One\n- Two\n- Three");
        Assert.AreEqual("0-0 1-1 2-2", TargetDeck.Ranges(presentation));
        Assert.AreEqual(second, presentation.Slides[0].Timing!.MainSequence.Effects[1]);

        body.SetMarkdown("One\n\nTwo\n\nThree\n\nFour\n\nFive");
        Assert.AreEqual("0-0 1-1 2-2 3-3 4-4", TargetDeck.Ranges(presentation));
    }

    [TestMethod]
    [Requirement("FR-ANI-093")]
    [DataRow("{ \"op\": \"setText\", \"target\": \"@\", \"paragraphs\": [ { \"text\": \"A\" }, { \"text\": \"B\" } ] }", "0-0 1-1")]
    [DataRow("{ \"op\": \"setText\", \"target\": \"@\", \"markdown\": \"A\\n\\nB\", \"keepFormatting\": false }", "0-0 1-1")]
    [DataRow("{ \"op\": \"setText\", \"target\": \"@/para:1\", \"paragraphs\": [ { \"text\": \"A\" }, { \"text\": \"B\" }, { \"text\": \"C\" } ] }", "0-0 1-1 2-2 3-3 4-4 5-5")]
    [DataRow("{ \"op\": \"setText\", \"target\": \"@/para:1\", \"markdown\": \"A\" }", "0-0 1-1 2-2 3-3")]
    public void SetText_KeepsTheEffectsOfTheParagraphs(string operation, string expected)
    {
        using Presentation presentation = Built(out TextBody body);
        string batch = "{ \"ops\": [ " + operation.Replace("@", ElementRef.Of(body).ToString(), StringComparison.Ordinal) + " ] }";

        RequestReadResult read = RequestReader.Read(batch, OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, string.Join("; ", read.Errors));
        Assert.AreEqual(ApplyStatus.Applied, presentation.Apply(read.Request!.Operations).Status);

        Assert.AreEqual(expected, TargetDeck.Ranges(presentation));
    }

    // The characters behind a paragraph that gets longer or shorter are the same ones as before.
    [TestMethod]
    [Requirement("FR-ANI-093")]
    [DataRow("A", "One\n[Two]\nThree")]
    [DataRow("A much longer text\n\nwith a second paragraph", "One\n[Two]\nThree")]
    public void ACharacterRange_StaysOnItsTextWhenAParagraphBeforeItIsReplaced(string markdown, string text)
    {
        using Presentation presentation = TargetDeck.Create();
        TextBody body = TargetDeck.Text(presentation);
        string[] parts = text.Split('[', ']');
        body.SetText(string.Concat(parts));
        AnimationEffect effect = presentation.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(body.Paragraphs[1], EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
        EffectNodes.SetTarget(effect.Node, 2, new ShapeTarget(2, new CharacterRangeSubTarget((uint)parts[0].Length, (uint)(parts[0].Length + parts[1].Length - 1))));

        MarkdownTextMapper.Apply(body, 0, 1, body.Paragraphs[0], markdown);

        var range = (CharacterRangeSubTarget)((ShapeTarget)effect.Target!).Sub!;
        Assert.AreEqual(parts[1], body.GetRange((int)range.Start, (int)(range.End - range.Start + 1)).Text);
    }
}
