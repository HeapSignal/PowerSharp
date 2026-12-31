// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Lint.ThemeRuleDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL0801 (contrast of the theme pairs) and PSL0802 (accents that look alike) (T08.09.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-202")]
public sealed class ThemeContrastRulesTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PaleText_IsReportedAndTheFixClearsIt()
    {
        Verify("PSL0801", static () => Deck(static deck => SetSlot(deck, ThemeColorSlot.Dark1, "BBBBBB")), static () => Deck(), fixes: true);

        // #BBBBBB on white: (1.05) / (0.4969 + 0.05) is 1.92.
        using Presentation pale = Deck(static deck => SetSlot(deck, ThemeColorSlot.Dark1, "BBBBBB"));
        LintFinding finding = Run(pale, "PSL0801").Single();

        Assert.Contains("tx1/bg1", finding.Message);
        Assert.Contains("1.92", finding.Message);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void MinRatio_MovesTheLimitOfTheContrast()
    {
        // #767676 on white has 4.54, #BBBBBB has 1.92.
        using Presentation gray = Deck(static deck => SetSlot(deck, ThemeColorSlot.Dark1, "767676"));
        using Presentation pale = Deck(static deck => SetSlot(deck, ThemeColorSlot.Dark1, "BBBBBB"));

        Assert.DoesNotContain(static finding => finding.Message.Contains("tx1/bg1", StringComparison.Ordinal), Run(gray, "PSL0801"));
        Assert.Contains(static finding => finding.Message.Contains("tx1/bg1", StringComparison.Ordinal), Run(gray, "PSL0801", ("minRatio", 7)));
        Assert.DoesNotContain(static finding => finding.Message.Contains("tx1/bg1", StringComparison.Ordinal), Run(pale, "PSL0801", ("minRatio", 1.5)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AccentsThatLookAlike_AreReportedWithoutAFix()
    {
        Verify(
            "PSL0802",
            static () => Deck(static deck =>
            {
                SetSlot(deck, ThemeColorSlot.Accent1, "4F81BD");
                SetSlot(deck, ThemeColorSlot.Accent2, "4F81BE");
            }),
            static () => Deck(static deck =>
            {
                string[] apart = ["FF0000", "00FF00", "0000FF", "FFFF00", "FF00FF", "00FFFF"];
                for (int i = 0; i < apart.Length; i++)
                {
                    SetSlot(deck, ThemeColorSlot.Accent1 + i, apart[i]);
                }
            }),
            fixes: false);

        using Presentation alike = Deck(static deck =>
        {
            SetSlot(deck, ThemeColorSlot.Accent1, "4F81BD");
            SetSlot(deck, ThemeColorSlot.Accent2, "4F81BE");
        });
        Assert.Contains("accent1 and accent2", Run(alike, "PSL0802")[0].Message);
    }
}
