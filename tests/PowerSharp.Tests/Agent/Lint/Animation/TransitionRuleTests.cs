// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.SecurityScanning;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Lint.Animations;

[TestClass]
public sealed class TransitionRuleTests
{
    [TestMethod]
    public void Consistency_ReportsASlideWithoutATransition()
    {
        using var deck = new AnimationViewDeck();
        Assert.IsEmpty(AnimationLints.Run(deck.Presentation, "PSL2003"));

        _ = deck.Presentation.Slides.Add(deck.Presentation.Masters[0].Layouts[6]);

        Assert.HasCount(1, AnimationLints.Run(deck.Presentation, "PSL2003"));
    }

    [TestMethod]
    [DataRow(9, 5, 0)]
    [DataRow(10, 5, 1)]
    public void ReadingTime_IsThreeWordsASecondAndTwoSeconds(int words, int seconds, int findings)
    {
        using var deck = new AnimationViewDeck();
        deck.First.TextBody!.Paragraphs[0].Text = string.Join(' ', Enumerable.Repeat("word", words - 2));
        deck.Slide.Transition!.AdvanceAfter = TimeSpan.FromSeconds(seconds);

        Assert.HasCount(findings, AnimationLints.Run(deck.Presentation, "PSL2004"));
    }

    /// <summary>A table of four cells with ten words each needs more than the ten seconds that the slide stays.</summary>
    [TestMethod]
    [Requirement("FR-ANI-950")]
    public void ReadingTime_CountsTheCellsOfATable()
    {
        using var deck = new AnimationViewDeck();
        deck.Slide.Transition!.AdvanceAfter = TimeSpan.FromSeconds(10);
        Assert.IsEmpty(AnimationLints.Run(deck.Presentation, "PSL2004"));

        Table table = deck.Slide.Shapes.Shapes.AddTable(2, 2, ScanDecks.Box);
        foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
        {
            cell.TextBody!.SetText(string.Join(' ', Enumerable.Repeat("word", 10)));
        }

        Assert.HasCount(1, AnimationLints.Run(deck.Presentation, "PSL2004"));
    }
}
