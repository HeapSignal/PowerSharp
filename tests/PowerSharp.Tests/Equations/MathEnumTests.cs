// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>Tests of the OMML enumerations, their token tables and <see cref="EquationBreak"/> (T19.01.01, FR-MTH-003, IR-MTH-001, chapter 19 section 3.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-003")]
[Requirement("IR-MTH-001")]
public sealed class MathEnumTests
{
    // ---- Every enumeration: members, tokens, Unknown ----

    [TestMethod]
    public void MathJustification_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.Justifications,
            [(EquationJustification.Left, "left"), (EquationJustification.Right, "right"), (EquationJustification.Center, "center"), (EquationJustification.CenterGroup, "centerGroup")],
            EquationJustification.Unknown);
    }

    [TestMethod]
    public void MathFractionKind_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.FractionKinds,
            [(EquationFractionKind.Bar, "bar"), (EquationFractionKind.Skewed, "skw"), (EquationFractionKind.Linear, "lin"), (EquationFractionKind.NoBar, "noBar")],
            EquationFractionKind.Unknown);
    }

    [TestMethod]
    public void MathDelimiterShape_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.DelimiterShapes,
            [(EquationDelimiterShape.Centered, "centered"), (EquationDelimiterShape.Match, "match")],
            EquationDelimiterShape.Unknown);
    }

    [TestMethod]
    public void MathLimitLocation_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.LimitLocations,
            [(EquationLimitLocation.UnderOver, "undOvr"), (EquationLimitLocation.SubSuperscript, "subSup")],
            EquationLimitLocation.Unknown);
    }

    [TestMethod]
    public void MathVerticalPosition_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.VerticalPositions,
            [(EquationVerticalPosition.Top, "top"), (EquationVerticalPosition.Bottom, "bot")],
            EquationVerticalPosition.Unknown);
    }

    [TestMethod]
    public void MathVerticalAlignment_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.VerticalAlignments,
            [(EquationVerticalAlignment.Top, "top"), (EquationVerticalAlignment.Center, "center"), (EquationVerticalAlignment.Bottom, "bot")],
            EquationVerticalAlignment.Unknown);
    }

    [TestMethod]
    public void MathHorizontalAlignment_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.HorizontalAlignments,
            [(EquationHorizontalAlignment.Left, "left"), (EquationHorizontalAlignment.Center, "center"), (EquationHorizontalAlignment.Right, "right")],
            EquationHorizontalAlignment.Unknown);
    }

    [TestMethod]
    public void MathSpacingRule_TokensAreTheSchemaIntegers()
    {
        AssertTable(
            MathTokens.SpacingRules,
            [
                (EquationSpacingRule.Single, "0"),
                (EquationSpacingRule.OneAndHalf, "1"),
                (EquationSpacingRule.Double, "2"),
                (EquationSpacingRule.Exactly, "3"),
                (EquationSpacingRule.Multiple, "4"),
            ],
            EquationSpacingRule.Unknown);
    }

    [TestMethod]
    public void MathScript_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.Scripts,
            [
                (EquationScript.Roman, "roman"),
                (EquationScript.Script, "script"),
                (EquationScript.Fraktur, "fraktur"),
                (EquationScript.DoubleStruck, "double-struck"),
                (EquationScript.SansSerif, "sans-serif"),
                (EquationScript.Monospace, "monospace"),
            ],
            EquationScript.Unknown);
    }

    [TestMethod]
    public void MathStyle_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.Styles,
            [(MathStyle.Plain, "p"), (MathStyle.Bold, "b"), (MathStyle.Italic, "i"), (MathStyle.BoldItalic, "bi")],
            MathStyle.Unknown);
    }

    // ---- Schema defaults sit on the first member where the schema default is that member ----

    [TestMethod]
    public void SchemaDefaults_AreTheDocumentedMembers()
    {
        Assert.AreEqual(EquationFractionKind.Bar, MathTokens.FractionKinds.Parse("bar"));
        Assert.AreEqual(EquationDelimiterShape.Centered, MathTokens.DelimiterShapes.Parse("centered"));
        Assert.AreEqual(EquationVerticalAlignment.Center, MathTokens.VerticalAlignments.Parse("center"));
        Assert.AreEqual(EquationHorizontalAlignment.Center, MathTokens.HorizontalAlignments.Parse("center"));
    }

    // ---- Unknown handling ----

    [TestMethod]
    public void Parse_DifferentCaseOrWhitespaceOrEmpty_IsUnknown()
    {
        Assert.AreEqual(EquationJustification.Unknown, MathTokens.Justifications.Parse("centergroup"));
        Assert.AreEqual(EquationJustification.Unknown, MathTokens.Justifications.Parse("CenterGroup"));
        Assert.AreEqual(MathStyle.Unknown, MathTokens.Styles.Parse(" p"));
        Assert.AreEqual(MathStyle.Unknown, MathTokens.Styles.Parse(string.Empty));
        Assert.AreEqual(EquationSpacingRule.Unknown, MathTokens.SpacingRules.Parse("5"));
        Assert.AreEqual(EquationSpacingRule.Unknown, MathTokens.SpacingRules.Parse("01"));
        Assert.AreEqual(EquationScript.Unknown, MathTokens.Scripts.Parse("double_struck"));
    }

    [TestMethod]
    public void TryParse_UnknownToken_ReturnsFalseAndUnknown()
    {
        Assert.IsFalse(MathTokens.FractionKinds.TryParse("diagonal", out EquationFractionKind kind));
        Assert.AreEqual(EquationFractionKind.Unknown, kind);
        Assert.IsTrue(MathTokens.FractionKinds.TryParse("lin", out kind));
        Assert.AreEqual(EquationFractionKind.Linear, kind);
    }

    [TestMethod]
    public void Parse_NullToken_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => MathTokens.Styles.Parse(null!));
        Assert.Throws<ArgumentNullException>(() => MathTokens.Styles.TryParse(null!, out _));
    }

    [TestMethod]
    public void ToToken_UnknownOrUndefinedValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MathTokens.Scripts.ToToken(EquationScript.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathTokens.Scripts.ToToken((EquationScript)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathTokens.Scripts.ToToken((EquationScript)(-1)));
    }

    [TestMethod]
    public void IsKnown_IsFalseForUnknownAndForUndefinedValues()
    {
        Assert.IsTrue(MathTokens.Styles.IsKnown(MathStyle.BoldItalic));
        Assert.IsFalse(MathTokens.Styles.IsKnown(MathStyle.Unknown));
        Assert.IsFalse(MathTokens.Styles.IsKnown((MathStyle)99));
        Assert.IsFalse(MathTokens.Styles.IsUnknown((MathStyle)99));
    }

    [TestMethod]
    public void EveryEnumeration_EndsWithUnknownAfterTheTokens()
    {
        Assert.AreEqual(4, MathTokens.Justifications.Count);
        Assert.AreEqual((int)EquationJustification.Unknown, MathTokens.Justifications.Count);
        Assert.AreEqual((int)EquationFractionKind.Unknown, MathTokens.FractionKinds.Count);
        Assert.AreEqual((int)EquationDelimiterShape.Unknown, MathTokens.DelimiterShapes.Count);
        Assert.AreEqual((int)EquationLimitLocation.Unknown, MathTokens.LimitLocations.Count);
        Assert.AreEqual((int)EquationVerticalPosition.Unknown, MathTokens.VerticalPositions.Count);
        Assert.AreEqual((int)EquationVerticalAlignment.Unknown, MathTokens.VerticalAlignments.Count);
        Assert.AreEqual((int)EquationHorizontalAlignment.Unknown, MathTokens.HorizontalAlignments.Count);
        Assert.AreEqual((int)EquationSpacingRule.Unknown, MathTokens.SpacingRules.Count);
        Assert.AreEqual((int)EquationScript.Unknown, MathTokens.Scripts.Count);
        Assert.AreEqual((int)MathStyle.Unknown, MathTokens.Styles.Count);
    }

    // ---- EquationBreak ----

    [TestMethod]
    public void MathBreak_AbsentAlignAt_IsNull()
    {
        EquationBreak value = new(null);

        Assert.IsNull(value.AlignAt);
        Assert.AreEqual(new EquationBreak(null), value);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(128)]
    [DataRow(255)]
    public void MathBreak_AlignAtInRange_IsKept(int alignAt)
    {
        EquationBreak value = new(alignAt);

        Assert.AreEqual(alignAt, value.AlignAt);
    }

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(256)]
    [DataRow(int.MaxValue)]
    public void MathBreak_AlignAtOutOfRange_Throws(int alignAt)
    {
        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new EquationBreak(alignAt));

        Assert.AreEqual("alignAt", exception.ParamName);
    }

    [TestMethod]
    public void MathBreak_RangeConstants_AreTheSchemaBounds()
    {
        Assert.AreEqual(1, EquationBreak.MinimumAlignAt);
        Assert.AreEqual(255, EquationBreak.MaximumAlignAt);
    }

    [TestMethod]
    public void MathBreak_HasValueEqualityAndDeconstructs()
    {
        EquationBreak a = new(7);
        EquationBreak b = new(7);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, new EquationBreak(8));
        Assert.AreNotEqual(a, new EquationBreak(null));
        a.Deconstruct(out int? alignAt);
        Assert.AreEqual(7, alignAt);
    }

    [TestMethod]
    public void MathBreak_CopyWithEmptyWithExpression_KeepsTheValue()
    {
        EquationBreak copy = new EquationBreak(5) with { };

        Assert.AreEqual(5, copy.AlignAt);
    }

    private static void AssertTable<TEnum>(MathTokenTable<TEnum> table, (TEnum Member, string Token)[] expected, TEnum unknown)
        where TEnum : unmanaged, Enum
    {
        Assert.AreEqual(expected.Length, table.Count);
        Assert.AreEqual(unknown, table.Unknown);
        Assert.IsTrue(table.IsUnknown(unknown));
        Assert.IsFalse(table.IsKnown(unknown));
        Assert.AreEqual(expected.Length, Convert.ToInt32(unknown, CultureInfo.InvariantCulture), "Unknown follows the last token.");

        HashSet<string> tokens = [];
        for (int i = 0; i < expected.Length; i++)
        {
            (TEnum member, string token) = expected[i];
            Assert.AreEqual(i, Convert.ToInt32(member, CultureInfo.InvariantCulture), "Members are numbered in token order: " + token);
            Assert.IsTrue(table.IsKnown(member), token);
            Assert.IsFalse(table.IsUnknown(member), token);
            Assert.AreEqual(token, table.ToToken(member), token);
            Assert.AreEqual(member, table.Parse(token), token);
            Assert.IsTrue(table.TryParse(token, out TEnum parsed), token);
            Assert.AreEqual(member, parsed, token);
            Assert.IsTrue(tokens.Add(token), "Duplicate token " + token);
        }

        Assert.AreEqual(expected.Length + 1, Enum.GetValues<TEnum>().Length, "Every member has a token except Unknown.");
        Assert.AreEqual(unknown, table.Parse("not-a-token"));
    }
}
