// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>What layouts are good for (T38.07.04): the table of spec 07 section 12.1, and the rules for layouts without a type.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-121")]
public sealed class UsageHintRulesTests
{
    [TestMethod]
    [DataRow(SlideLayoutKind.Title, SlideKind.Title)]
    [DataRow(SlideLayoutKind.SectionHeader, SlideKind.Section)]
    [DataRow(SlideLayoutKind.SingleObject, SlideKind.Bullets)]
    [DataRow(SlideLayoutKind.Text, SlideKind.Bullets)]
    [DataRow(SlideLayoutKind.ObjectOnly, SlideKind.Bullets)]
    [DataRow(SlideLayoutKind.TwoObjects, SlideKind.TwoColumn)]
    [DataRow(SlideLayoutKind.TwoColumnText, SlideKind.TwoColumn)]
    [DataRow(SlideLayoutKind.TwoTextAndTwoObjects, SlideKind.Comparison)]
    [DataRow(SlideLayoutKind.PictureWithCaption, SlideKind.Picture)]
    [DataRow(SlideLayoutKind.Chart, SlideKind.Chart)]
    [DataRow(SlideLayoutKind.TextAndChart, SlideKind.Chart)]
    [DataRow(SlideLayoutKind.ChartAndText, SlideKind.Chart)]
    [DataRow(SlideLayoutKind.Table, SlideKind.Table)]
    [DataRow(SlideLayoutKind.ObjectWithCaption, SlideKind.Quote)]
    [DataRow(SlideLayoutKind.Blank, SlideKind.Blank)]
    [DataRow(SlideLayoutKind.TitleOnly, SlideKind.Closing)]
    [DataRow(SlideLayoutKind.VerticalTitleAndText, SlideKind.Bullets)]
    public void AType_HasItsHint(SlideLayoutKind type, SlideKind expected)
    {
        // The placeholders do not count when the type is known.
        Assert.AreEqual(expected, UsageHintRules.GetHint(type, [PlaceholderRole.Table]));
    }

    [TestMethod]
    [DataRow("", SlideKind.Blank)]
    [DataRow("DateTime Footer SlideNumber", SlideKind.Blank)]
    [DataRow("Title Footer", SlideKind.Closing)]
    [DataRow("CenteredTitle Subtitle", SlideKind.Title)]
    [DataRow("Title Body", SlideKind.Bullets)]
    [DataRow("Title Object SlideNumber", SlideKind.Bullets)]
    [DataRow("Title Body Body", SlideKind.TwoColumn)]
    [DataRow("Title Body Object Body Object", SlideKind.Comparison)]
    [DataRow("Title Body Picture", SlideKind.Picture)]
    [DataRow("Title Chart Picture", SlideKind.Chart)]
    [DataRow("Title Table", SlideKind.Table)]
    public void ALayoutWithoutAType_IsJudgedByItsPlaceholders(string roles, SlideKind expected)
    {
        PlaceholderRole[] types = [.. roles.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<PlaceholderRole>)];

        Assert.AreEqual(expected, UsageHintRules.GetHint(SlideLayoutKind.Custom, types));
        Assert.AreEqual(expected, UsageHintRules.GetHint(SlideLayoutKind.Unknown, types));
    }
}
