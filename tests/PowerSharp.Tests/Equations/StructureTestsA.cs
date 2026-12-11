// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of the structures accent, bar, border box, box, delimiter, equation array, fraction, function and group character:
/// their arguments, nullable properties with effective defaults, unknown tokens, character and spacing checks, argument
/// invariants, control properties, clones, and versioning (T19.01.04, FR-MTH-004, FR-MTH-006, FR-MTH-009, FR-MTH-010,
/// FR-MTH-020 to FR-MTH-028, FR-MTH-073, chapter 19 sections 3.2, 3.3 and 5.2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-004")]
[Requirement("FR-MTH-006")]
[Requirement("FR-MTH-009")]
[Requirement("FR-MTH-010")]
[Requirement("FR-MTH-020")]
[Requirement("FR-MTH-021")]
[Requirement("FR-MTH-022")]
[Requirement("FR-MTH-023")]
[Requirement("FR-MTH-024")]
[Requirement("FR-MTH-025")]
[Requirement("FR-MTH-026")]
[Requirement("FR-MTH-027")]
[Requirement("FR-MTH-028")]
[Requirement("FR-MTH-073")]
public sealed class StructureTestsA
{
    private static readonly string[] s_borderBoxFlags =
    [
        nameof(EquationBorderBox.HideTop),
        nameof(EquationBorderBox.HideBottom),
        nameof(EquationBorderBox.HideLeft),
        nameof(EquationBorderBox.HideRight),
        nameof(EquationBorderBox.StrikeHorizontal),
        nameof(EquationBorderBox.StrikeVertical),
        nameof(EquationBorderBox.StrikeBottomLeftToTopRight),
        nameof(EquationBorderBox.StrikeTopLeftToBottomRight),
    ];

    // ---- Fixtures ----

    // One new structure of each kind, with the number of arguments the kind owns.
    private static IEnumerable<(EquationNode Node, int ArgumentCount)> NewStructures()
    {
        yield return (new EquationAccent(), 1);
        yield return (new EquationBar(), 1);
        yield return (new EquationBorderBox(), 1);
        yield return (new EquationBox(), 1);
        yield return (new EquationDelimiter(), 1);
        yield return (new EquationRows(), 1);
        yield return (new EquationFraction(), 2);
        yield return (new EquationFunction(), 2);
        yield return (new EquationGroupCharacter(), 1);
    }

    // The arguments a structure exposes, found through its public properties of type EquationArgument or a list of them.
    private static IEnumerable<EquationArgument> ArgumentsOf(EquationNode node)
    {
        foreach (PropertyInfo property in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            if (property.PropertyType == typeof(EquationArgument))
            {
                yield return (EquationArgument)property.GetValue(node)!;
            }
            else if (property.PropertyType == typeof(IReadOnlyList<EquationArgument>))
            {
                foreach (EquationArgument item in (IReadOnlyList<EquationArgument>)property.GetValue(node)!)
                {
                    yield return item;
                }
            }
        }
    }

    // A change of one declared property to a value that differs from the default, for each property of the structures.
    private static IEnumerable<(string Name, Func<EquationNode> Create, Action<EquationNode> Change)> Mutations()
    {
        yield return ("Accent.Character", () => new EquationAccent(), n => ((EquationAccent)n).Character = "\u0303");
        yield return ("Bar.Position", () => new EquationBar(), n => ((EquationBar)n).Position = EquationVerticalPosition.Top);
        yield return ("BorderBox.HideTop", () => new EquationBorderBox(), n => ((EquationBorderBox)n).HideTop = true);
        yield return ("BorderBox.HideBottom", () => new EquationBorderBox(), n => ((EquationBorderBox)n).HideBottom = true);
        yield return ("BorderBox.HideLeft", () => new EquationBorderBox(), n => ((EquationBorderBox)n).HideLeft = true);
        yield return ("BorderBox.HideRight", () => new EquationBorderBox(), n => ((EquationBorderBox)n).HideRight = true);
        yield return ("BorderBox.StrikeHorizontal", () => new EquationBorderBox(), n => ((EquationBorderBox)n).StrikeHorizontal = true);
        yield return ("BorderBox.StrikeVertical", () => new EquationBorderBox(), n => ((EquationBorderBox)n).StrikeVertical = true);
        yield return ("BorderBox.StrikeBottomLeftToTopRight", () => new EquationBorderBox(), n => ((EquationBorderBox)n).StrikeBottomLeftToTopRight = true);
        yield return ("BorderBox.StrikeTopLeftToBottomRight", () => new EquationBorderBox(), n => ((EquationBorderBox)n).StrikeTopLeftToBottomRight = true);
        yield return ("Box.ActsAsOperator", () => new EquationBox(), n => ((EquationBox)n).ActsAsOperator = true);
        yield return ("Box.NoBreak", () => new EquationBox(), n => ((EquationBox)n).NoBreak = false);
        yield return ("Box.Differential", () => new EquationBox(), n => ((EquationBox)n).Differential = true);
        yield return ("Box.Break", () => new EquationBox(), n => ((EquationBox)n).Break = new EquationBreak(3));
        yield return ("Box.IsAlignmentPoint", () => new EquationBox(), n => ((EquationBox)n).IsAlignmentPoint = true);
        yield return ("Delimiter.BeginCharacter", () => new EquationDelimiter(), n => ((EquationDelimiter)n).BeginCharacter = "[");
        yield return ("Delimiter.SeparatorSign", () => new EquationDelimiter(), n => ((EquationDelimiter)n).SeparatorSign = ";");
        yield return ("Delimiter.EndCharacter", () => new EquationDelimiter(), n => ((EquationDelimiter)n).EndCharacter = "]");
        yield return ("Delimiter.Grow", () => new EquationDelimiter(), n => ((EquationDelimiter)n).Grow = false);
        yield return ("Delimiter.Shape", () => new EquationDelimiter(), n => ((EquationDelimiter)n).Shape = EquationDelimiterShape.Match);
        yield return ("EquationArray.BaselineAlignment", () => new EquationRows(), n => ((EquationRows)n).BaselineAlignment = EquationVerticalAlignment.Top);
        yield return ("EquationArray.MaximumDistribution", () => new EquationRows(), n => ((EquationRows)n).MaximumDistribution = true);
        yield return ("EquationArray.ObjectDistribution", () => new EquationRows(), n => ((EquationRows)n).ObjectDistribution = true);
        yield return ("EquationArray.RowSpacingRule", () => new EquationRows(), n => ((EquationRows)n).RowSpacingRule = EquationSpacingRule.Exactly);
        yield return ("EquationArray.RowSpacing", () => new EquationRows(), n => ((EquationRows)n).RowSpacing = 240);
        yield return ("Fraction.Kind", () => new EquationFraction(), n => ((EquationFraction)n).Kind = EquationFractionKind.Skewed);
        yield return ("GroupCharacter.Character", () => new EquationGroupCharacter(), n => ((EquationGroupCharacter)n).Character = "\u23DE");
        yield return ("GroupCharacter.Position", () => new EquationGroupCharacter(), n => ((EquationGroupCharacter)n).Position = EquationVerticalPosition.Top);
        yield return ("GroupCharacter.VerticalJustification", () => new EquationGroupCharacter(), n => ((EquationGroupCharacter)n).VerticalJustification = EquationVerticalPosition.Bottom);
    }

    // ---- The closed hierarchy (FR-MTH-003) ----

    [TestMethod]
    public void TheStructuresAndTheRun_AreSealedMathNodes()
    {
        Type[] kinds =
        [
            typeof(EquationAccent), typeof(EquationBar), typeof(EquationBorderBox), typeof(EquationBox), typeof(EquationDelimiter), typeof(EquationRows),
            typeof(EquationFraction), typeof(EquationFunction), typeof(EquationGroupCharacter), typeof(EquationLowerLimit), typeof(EquationUpperLimit),
            typeof(EquationMatrix), typeof(EquationNary), typeof(EquationPhantom), typeof(EquationRadical), typeof(EquationPreSubSuperscript),
            typeof(EquationSubscript), typeof(EquationSuperscript), typeof(EquationSubSuperscript), typeof(EquationRun),
        ];

        Assert.HasCount(20, kinds, "The 19 structures and the run are the 20 kinds of FR-MTH-003.");
        foreach (Type kind in kinds)
        {
            Assert.IsTrue(kind.IsSealed, kind.Name + " is sealed.");
            Assert.IsTrue(kind.IsSubclassOf(typeof(EquationNode)), kind.Name + " derives from EquationNode.");
            Assert.AreEqual("PowerSharp.Equations", kind.Namespace);
        }

        var derived = typeof(EquationNode).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(EquationNode))).ToHashSet();
        Assert.IsTrue(derived.IsSupersetOf(kinds), "Every kind is in the assembly.");
    }

    // ---- Arguments (FR-MTH-004) ----

    [TestMethod]
    public void NewStructure_OwnsItsArguments_NeverNull_AndEmpty()
    {
        foreach ((EquationNode node, int count) in NewStructures())
        {
            EquationArgument[] arguments = [.. ArgumentsOf(node)];

            Assert.HasCount(count, arguments, node.GetType().Name);
            foreach (EquationArgument argument in arguments)
            {
                Assert.IsNotNull(argument);
                Assert.AreSame(node, argument.Parent, node.GetType().Name + " owns its arguments.");
                Assert.IsEmpty(argument.Nodes, "An argument may be empty.");
                Assert.IsNull(argument.ArgumentSize);
            }

            Assert.HasCount(arguments.Length, arguments.Distinct().ToArray(), "The arguments are distinct objects.");
            Assert.IsNull(node.Parent);
            Assert.IsNull(node.Presentation);
        }
    }

    [TestMethod]
    public void Argument_ReadTwice_IsTheSameObject_AndTheStructureNeverReplacesIt()
    {
        var fraction = new EquationFraction();
        EquationArgument numerator = fraction.Numerator;
        EquationArgument denominator = fraction.Denominator;

        fraction.Numerator.Add(new EquationRun("a"));
        fraction.Kind = EquationFractionKind.Linear;

        Assert.AreSame(numerator, fraction.Numerator);
        Assert.AreSame(denominator, fraction.Denominator);
        Assert.AreNotSame(fraction.Numerator, fraction.Denominator);
        Assert.IsNull(typeof(EquationFraction).GetProperty(nameof(EquationFraction.Numerator))!.SetMethod, "An argument has no setter.");
    }

    [TestMethod]
    public void ArgumentsOfAStructure_TakeNodes_WithSingleOwnership()
    {
        var accent = new EquationAccent();
        var run = new EquationRun("x");
        accent.Base.Add(run);
        var other = new EquationBar();

        InvalidOperationException owned = Assert.ThrowsExactly<InvalidOperationException>(() => other.Base.Add(run));

        StringAssert.Contains(owned.Message, "EquationArgument");
        Assert.AreSame(accent.Base, run.Parent);
        Assert.IsEmpty(other.Base.Nodes);
    }

    [TestMethod]
    public void Structure_CannotBeInsertedTwice_NorIntoItsOwnArgument()
    {
        var zone = new EquationZone();
        var fraction = new EquationFraction();
        zone.Add(fraction);

        Assert.ThrowsExactly<InvalidOperationException>(() => zone.Add(fraction));
        Assert.ThrowsExactly<InvalidOperationException>(() => fraction.Numerator.Add(fraction));
        Assert.ThrowsExactly<InvalidOperationException>(() => new EquationBar().Base.Add(fraction));
        Assert.AreSame(zone, fraction.Parent);
        Assert.IsEmpty(fraction.Numerator.Nodes);

        var loose = new EquationFraction();
        InvalidOperationException cycle = Assert.ThrowsExactly<InvalidOperationException>(() => loose.Denominator.Add(loose));
        StringAssert.Contains(cycle.Message, "cycle");
        Assert.IsEmpty(loose.Denominator.Nodes);
    }

    // ---- Defaults reported as effective values (FR-MTH-020 to FR-MTH-028, section 5.2) ----

    [TestMethod]
    public void Accent_DeclaresNothing_AndReportsTheDefaultCharacter()
    {
        var accent = new EquationAccent();

        Assert.IsNull(accent.Character);
        Assert.AreEqual("\u0302", accent.EffectiveCharacter);

        accent.Character = "\u00B4";
        Assert.AreEqual("\u00B4", accent.EffectiveCharacter, "A spacing accent is allowed as well as a combining one.");

        accent.Character = string.Empty;
        Assert.AreEqual(string.Empty, accent.Character);
        Assert.AreEqual(string.Empty, accent.EffectiveCharacter, "The empty string declares no accent character at all.");

        accent.Character = null;
        Assert.AreEqual("\u0302", accent.EffectiveCharacter);
    }

    [TestMethod]
    public void Bar_DefaultsToBelowTheBase()
    {
        var bar = new EquationBar();

        Assert.IsNull(bar.Position);
        Assert.AreEqual(EquationVerticalPosition.Bottom, bar.EffectivePosition);
        bar.Position = EquationVerticalPosition.Top;
        Assert.AreEqual(EquationVerticalPosition.Top, bar.EffectivePosition);
    }

    [TestMethod]
    public void BorderBox_HasEightFlags_AllOffByDefault()
    {
        var box = new EquationBorderBox();

        foreach (string flag in s_borderBoxFlags)
        {
            PropertyInfo declared = typeof(EquationBorderBox).GetProperty(flag)!;
            PropertyInfo effective = typeof(EquationBorderBox).GetProperty("Effective" + flag)!;
            Assert.IsNull(declared.GetValue(box), flag);
            Assert.AreEqual(false, effective.GetValue(box), flag);

            declared.SetValue(box, true);

            Assert.AreEqual(true, declared.GetValue(box), flag);
            Assert.AreEqual(true, effective.GetValue(box), flag);
            Assert.AreEqual(
                s_borderBoxFlags.Count(name => typeof(EquationBorderBox).GetProperty(name)!.GetValue(box) is true),
                Array.IndexOf(s_borderBoxFlags, flag) + 1,
                "Each flag is independent of the others.");
        }
    }

    [TestMethod]
    public void Box_NoBreakDefaultsToOn_AndTheOtherFlagsToOff()
    {
        var box = new EquationBox();

        Assert.IsNull(box.NoBreak);
        Assert.IsTrue(box.EffectiveNoBreak);
        Assert.IsFalse(box.EffectiveActsAsOperator);
        Assert.IsFalse(box.EffectiveDifferential);
        Assert.IsFalse(box.EffectiveIsAlignmentPoint);
        Assert.IsNull(box.Break);

        box.NoBreak = false;
        box.ActsAsOperator = true;
        box.Differential = true;
        box.IsAlignmentPoint = true;

        Assert.IsFalse(box.EffectiveNoBreak);
        Assert.IsTrue(box.EffectiveActsAsOperator);
        Assert.IsTrue(box.EffectiveDifferential);
        Assert.IsTrue(box.EffectiveIsAlignmentPoint);
    }

    [TestMethod]
    public void Box_HoldsAManualBreak_WithAlignAtOneTo255()
    {
        var box = new EquationBox();

        box.Break = new EquationBreak(255);
        Assert.AreEqual(255, box.Break!.AlignAt);
        box.Break = new EquationBreak(null);
        Assert.IsNull(box.Break.AlignAt, "A break without m:alnAt is a break.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationBreak(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationBreak(256));
        box.Break = null;
        Assert.IsNull(box.Break);
    }

    [TestMethod]
    public void Delimiter_DefaultsToParenthesesWithABarSeparator_GrowingAndCentered()
    {
        var delimiter = new EquationDelimiter();

        Assert.IsNull(delimiter.BeginCharacter);
        Assert.IsNull(delimiter.SeparatorSign);
        Assert.IsNull(delimiter.EndCharacter);
        Assert.IsNull(delimiter.Grow);
        Assert.IsNull(delimiter.Shape);
        Assert.AreEqual("(", delimiter.EffectiveBeginCharacter);
        Assert.AreEqual("|", delimiter.EffectiveSeparatorSign);
        Assert.AreEqual(")", delimiter.EffectiveEndCharacter);
        Assert.IsTrue(delimiter.EffectiveGrow);
        Assert.AreEqual(EquationDelimiterShape.Centered, delimiter.EffectiveShape);
    }

    [TestMethod]
    public void Delimiter_EmptyStringMeansNoCharacter_AndIsNotTheDefault()
    {
        var delimiter = new EquationDelimiter { BeginCharacter = string.Empty, EndCharacter = string.Empty, SeparatorSign = string.Empty };

        Assert.AreEqual(string.Empty, delimiter.EffectiveBeginCharacter);
        Assert.AreEqual(string.Empty, delimiter.EffectiveSeparatorSign);
        Assert.AreEqual(string.Empty, delimiter.EffectiveEndCharacter);

        delimiter.BeginCharacter = null;
        Assert.AreEqual("(", delimiter.EffectiveBeginCharacter);
    }

    [TestMethod]
    public void EquationArray_DefaultsToCenteredSingleSpacing()
    {
        var array = new EquationRows();

        Assert.IsNull(array.BaselineAlignment);
        Assert.IsNull(array.MaximumDistribution);
        Assert.IsNull(array.ObjectDistribution);
        Assert.IsNull(array.RowSpacingRule);
        Assert.IsNull(array.RowSpacing);
        Assert.AreEqual(EquationVerticalAlignment.Center, array.EffectiveBaselineAlignment);
        Assert.IsFalse(array.EffectiveMaximumDistribution);
        Assert.IsFalse(array.EffectiveObjectDistribution);
        Assert.AreEqual(EquationSpacingRule.Single, array.EffectiveRowSpacingRule);
        Assert.AreEqual(0, array.EffectiveRowSpacing);
    }

    [TestMethod]
    public void EquationArray_RowSpacing_RefusesNegativeValues()
    {
        var array = new EquationRows { RowSpacing = 0 };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.RowSpacing = -1);

        Assert.AreEqual(0, array.RowSpacing);
        array.RowSpacing = int.MaxValue;
        Assert.AreEqual(int.MaxValue, array.EffectiveRowSpacing);
    }

    [TestMethod]
    public void Fraction_HasFourKinds_AndDefaultsToBar()
    {
        var fraction = new EquationFraction();

        Assert.IsNull(fraction.Kind);
        Assert.AreEqual(EquationFractionKind.Bar, fraction.EffectiveKind);
        foreach (EquationFractionKind kind in new[] { EquationFractionKind.Bar, EquationFractionKind.Skewed, EquationFractionKind.Linear, EquationFractionKind.NoBar })
        {
            fraction.Kind = kind;
            Assert.AreEqual(kind, fraction.Kind);
            Assert.AreEqual(kind, fraction.EffectiveKind);
        }
    }

    [TestMethod]
    public void Function_HasANameAndABase_AndNoProperty()
    {
        var function = new EquationFunction();

        function.Name.Add(new EquationRun("sin"));
        function.Base.Add(new EquationRun("x"));

        Assert.AreEqual("sin", ((EquationRun)function.Name.Nodes[0]).Text);
        Assert.AreEqual("x", ((EquationRun)function.Base.Nodes[0]).Text);
        Assert.AreNotSame(function.Name, function.Base);
        Assert.IsEmpty(
            typeof(EquationFunction).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(static property => property.PropertyType != typeof(EquationArgument)),
            "A function declares no property of its own.");
    }

    [TestMethod]
    public void GroupCharacter_DefaultsToABraceBelowWithTheBaseOnTop()
    {
        var group = new EquationGroupCharacter();

        Assert.IsNull(group.Character);
        Assert.IsNull(group.Position);
        Assert.IsNull(group.VerticalJustification);
        Assert.AreEqual("\u23DF", group.EffectiveCharacter);
        Assert.AreEqual(EquationVerticalPosition.Bottom, group.EffectivePosition);
        Assert.AreEqual(EquationVerticalPosition.Top, group.EffectiveVerticalJustification);

        group.Character = "\u23DE";
        group.Position = EquationVerticalPosition.Top;
        group.VerticalJustification = EquationVerticalPosition.Bottom;

        Assert.AreEqual("\u23DE", group.EffectiveCharacter);
        Assert.AreEqual(EquationVerticalPosition.Top, group.EffectivePosition);
        Assert.AreEqual(EquationVerticalPosition.Bottom, group.EffectiveVerticalJustification);
    }

    // ---- Unknown tokens of the enumerations ----

    private static void AssertEnumProperty<TEnum>(
        Func<TEnum?> get,
        Action<TEnum?> set,
        Func<string?> token,
        Action<string> setToken,
        Func<TEnum> effective,
        TEnum defaultValue,
        TEnum other)
        where TEnum : struct, Enum
    {
        TEnum unknown = Enum.GetValues<TEnum>().Last();
        Assert.AreEqual("Unknown", unknown.ToString());
        Assert.IsNull(get());
        Assert.IsNull(token());
        Assert.AreEqual(defaultValue, effective());

        set(other);
        Assert.AreEqual(other, get());
        Assert.AreEqual(other, effective());
        Assert.IsNotNull(token(), "A declared member has its schema token.");

        set(null);
        Assert.IsNull(get());
        Assert.IsNull(token());

        Assert.ThrowsExactly<ArgumentException>(() => set(unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set((TEnum)Enum.ToObject(typeof(TEnum), 99)));
        Assert.IsNull(get(), "A refused value changes nothing.");

        setToken("odd-token");
        Assert.AreEqual(unknown, get());
        Assert.AreEqual("odd-token", token());
        Assert.AreEqual(defaultValue, effective(), "An unknown token is laid out as the default.");

        set(unknown);
        Assert.AreEqual("odd-token", token(), "A copy of the value read from the property can be written back.");

        set(other);
        Assert.AreEqual(other, get());
        Assert.AreNotEqual("odd-token", token());

        Assert.ThrowsExactly<ArgumentException>(() => setToken(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => setToken(null!));
    }

    [TestMethod]
    public void BarPosition_KeepsAnUnknownToken()
    {
        var bar = new EquationBar();

        AssertEnumProperty(() => bar.Position, v => bar.Position = v, () => bar.PositionToken, bar.SetPositionFromToken, () => bar.EffectivePosition, EquationVerticalPosition.Bottom, EquationVerticalPosition.Top);
    }

    [TestMethod]
    public void DelimiterShape_KeepsAnUnknownToken()
    {
        var delimiter = new EquationDelimiter();

        AssertEnumProperty(() => delimiter.Shape, v => delimiter.Shape = v, () => delimiter.ShapeToken, delimiter.SetShapeFromToken, () => delimiter.EffectiveShape, EquationDelimiterShape.Centered, EquationDelimiterShape.Match);
    }

    [TestMethod]
    public void EquationArrayEnumerations_KeepUnknownTokens()
    {
        var array = new EquationRows();

        AssertEnumProperty(() => array.BaselineAlignment, v => array.BaselineAlignment = v, () => array.BaseJustificationToken, array.SetBaseJustificationFromToken, () => array.EffectiveBaselineAlignment, EquationVerticalAlignment.Center, EquationVerticalAlignment.Bottom);
        AssertEnumProperty(() => array.RowSpacingRule, v => array.RowSpacingRule = v, () => array.RowSpacingRuleToken, array.SetRowSpacingRuleFromToken, () => array.EffectiveRowSpacingRule, EquationSpacingRule.Single, EquationSpacingRule.Multiple);
    }

    [TestMethod]
    public void FractionKind_KeepsAnUnknownToken()
    {
        var fraction = new EquationFraction();

        AssertEnumProperty(() => fraction.Kind, v => fraction.Kind = v, () => fraction.KindToken, fraction.SetKindFromToken, () => fraction.EffectiveKind, EquationFractionKind.Bar, EquationFractionKind.NoBar);
    }

    [TestMethod]
    public void GroupCharacterPositions_KeepUnknownTokens()
    {
        var group = new EquationGroupCharacter();

        AssertEnumProperty(() => group.Position, v => group.Position = v, () => group.PositionToken, group.SetPositionFromToken, () => group.EffectivePosition, EquationVerticalPosition.Bottom, EquationVerticalPosition.Top);
        AssertEnumProperty(() => group.VerticalJustification, v => group.VerticalJustification = v, () => group.VerticalJustificationToken, group.SetVerticalJustificationFromToken, () => group.EffectiveVerticalJustification, EquationVerticalPosition.Top, EquationVerticalPosition.Bottom);
    }

    [TestMethod]
    public void Tokens_AreTheSchemaTokens()
    {
        var bar = new EquationBar { Position = EquationVerticalPosition.Bottom };
        var fraction = new EquationFraction { Kind = EquationFractionKind.NoBar };
        var delimiter = new EquationDelimiter { Shape = EquationDelimiterShape.Match };
        var array = new EquationRows { BaselineAlignment = EquationVerticalAlignment.Bottom, RowSpacingRule = EquationSpacingRule.Exactly };

        Assert.AreEqual("bot", bar.PositionToken);
        Assert.AreEqual("noBar", fraction.KindToken);
        Assert.AreEqual("match", delimiter.ShapeToken);
        Assert.AreEqual("bot", array.BaseJustificationToken);
        Assert.AreEqual("3", array.RowSpacingRuleToken);
    }

    // ---- Characters (ST_Char) ----

    [TestMethod]
    public void Characters_AreOneCodePointOrEmpty()
    {
        var accent = new EquationAccent();
        var delimiter = new EquationDelimiter();
        var group = new EquationGroupCharacter();

        accent.Character = "\U0001D6FC";
        Assert.AreEqual("\U0001D6FC", accent.Character, "A character outside the BMP is one code point.");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "ab");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "a\u0301");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "\uD800");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "\uDC00x");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "\u0001");
        Assert.AreEqual("\U0001D6FC", accent.Character, "A refused value changes nothing.");

        Assert.ThrowsExactly<ArgumentException>(() => delimiter.BeginCharacter = "((");
        Assert.ThrowsExactly<ArgumentException>(() => delimiter.SeparatorSign = "||");
        Assert.ThrowsExactly<ArgumentException>(() => delimiter.EndCharacter = "))");
        Assert.ThrowsExactly<ArgumentException>(() => group.Character = "\u23DF\u23DF");
        Assert.IsNull(delimiter.BeginCharacter);
        Assert.IsNull(group.Character);
    }

    // ---- Delimiter and equation array arguments (FR-MTH-073) ----

    [TestMethod]
    public void Delimiter_AlwaysKeepsOneArgument_AddAndRemoveKeepTheOrder()
    {
        var delimiter = new EquationDelimiter();
        EquationArgument first = delimiter.Arguments[0];
        first.Add(new EquationRun("a"));

        EquationArgument second = delimiter.AddArgument();
        EquationArgument third = delimiter.AddArgument();
        second.Add(new EquationRun("b"));

        CollectionAssert.AreEqual(new[] { first, second, third }, delimiter.Arguments.ToArray());
        Assert.IsTrue(delimiter.Arguments.All(argument => ReferenceEquals(argument.Parent, delimiter)));

        delimiter.RemoveArgumentAt(1);

        CollectionAssert.AreEqual(new[] { first, third }, delimiter.Arguments.ToArray());
        Assert.IsNull(second.Parent, "The removed argument is detached.");
        Assert.HasCount(1, second.Nodes, "It keeps its content.");

        delimiter.RemoveArgumentAt(1);
        InvalidOperationException last = Assert.ThrowsExactly<InvalidOperationException>(() => delimiter.RemoveArgumentAt(0));

        StringAssert.Contains(last.Message, "at least one");
        Assert.HasCount(1, delimiter.Arguments);
        Assert.AreSame(first, delimiter.Arguments[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => delimiter.RemoveArgumentAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => delimiter.RemoveArgumentAt(1));
    }

    [TestMethod]
    public void EquationArray_AlwaysKeepsOneRow_InsertAndRemoveKeepTheOrder()
    {
        var array = new EquationRows();
        EquationArgument first = array.Rows[0];

        EquationArgument last = array.InsertRow(1);
        EquationArgument middle = array.InsertRow(1);
        EquationArgument top = array.InsertRow(0);

        CollectionAssert.AreEqual(new[] { top, first, middle, last }, array.Rows.ToArray());
        Assert.IsTrue(array.Rows.All(row => ReferenceEquals(row.Parent, array)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.InsertRow(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.InsertRow(5));

        array.RemoveRowAt(0);
        array.RemoveRowAt(0);
        array.RemoveRowAt(1);

        Assert.HasCount(1, array.Rows);
        Assert.AreSame(middle, array.Rows[0]);
        Assert.ThrowsExactly<InvalidOperationException>(() => array.RemoveRowAt(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.RemoveRowAt(1));
        Assert.IsNull(first.Parent);
    }

    [TestMethod]
    public void DelimiterAndEquationArray_EditingArguments_RecordsOneChangeEach()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var delimiter = new EquationDelimiter();
        var array = new EquationRows();
        zone.Add(delimiter);
        zone.Add(array);

        AssertOneChange(presentation, body, () => delimiter.AddArgument());
        AssertOneChange(presentation, body, () => delimiter.RemoveArgumentAt(0));
        AssertOneChange(presentation, body, () => array.InsertRow(0));
        AssertOneChange(presentation, body, () => array.RemoveRowAt(1));

        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<InvalidOperationException>(() => delimiter.RemoveArgumentAt(0)));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<InvalidOperationException>(() => array.RemoveRowAt(0)));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.InsertRow(9)));
    }

    // ---- Versioning (FR-MTH-010) ----

    [TestMethod]
    public void EveryProperty_RecordsOneChange_AndMarksTheBodyLayoutDirty()
    {
        foreach ((string name, Func<EquationNode> create, Action<EquationNode> change) in Mutations())
        {
            (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
            EquationNode node = create();
            zone.Add(node);

            AssertOneChange(presentation, body, () => change(node));

            // The same value again is not a change.
            AssertNoChange(presentation, body, () => change(node));
            Assert.IsNotNull(name);
        }
    }

    [TestMethod]
    public void EveryProperty_OfADetachedStructure_ChangesWithoutAPresentation()
    {
        foreach ((string name, Func<EquationNode> create, Action<EquationNode> change) in Mutations())
        {
            EquationNode node = create();

            change(node);

            Assert.IsNull(node.Presentation, name);
        }
    }

    [TestMethod]
    public void ChangingAnArgument_OfAStructureInABody_RecordsOneChange()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var fraction = new EquationFraction();
        zone.Add(fraction);

        AssertOneChange(presentation, body, () => fraction.Numerator.Add(new EquationRun("1")));
        AssertOneChange(presentation, body, () => fraction.Denominator.ArgumentSize = -1);
        AssertOneChange(presentation, body, () => fraction.Numerator.RemoveAt(0));
        Assert.AreSame(presentation, fraction.Numerator.Presentation);
    }

    [TestMethod]
    public void RefusedValues_ChangeNothing()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var accent = new EquationAccent();
        var array = new EquationRows();
        var fraction = new EquationFraction();
        zone.Add(accent);
        zone.Add(array);
        zone.Add(fraction);

        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "xy"));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.RowSpacing = -5));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => fraction.Kind = EquationFractionKind.Unknown));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => fraction.Kind = (EquationFractionKind)42));
    }

    // ---- Control properties (FR-MTH-006) ----

    [TestMethod]
    public void ControlProperties_AreCreatedOnDemand_AndStayTheSameObject()
    {
        foreach ((EquationNode node, _) in NewStructures())
        {
            Assert.IsNull(node.ControlPropertiesOrNull, node.GetType().Name + " has none until they are read.");

            RunProperties properties = node.ControlProperties!;

            Assert.IsNotNull(properties);
            Assert.AreSame(node, properties.Parent);
            Assert.AreSame(properties, node.ControlProperties);
            Assert.AreSame(properties, node.ControlPropertiesOrNull);
            Assert.IsNull(properties.Bold, "New control properties declare nothing.");
        }
    }

    [TestMethod]
    public void ControlProperties_OfAnAttachedStructure_AreVersionedWithTheBody()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var delimiter = new EquationDelimiter();
        zone.Add(delimiter);

        AssertNoChange(presentation, body, () => _ = delimiter.ControlProperties);
        AssertOneChange(presentation, body, () => delimiter.ControlProperties!.Bold = true);
        AssertOneChange(presentation, body, () => delimiter.ControlProperties!.Latin = new TextFont("Cambria Math"));
        AssertNoChange(presentation, body, () => delimiter.ControlProperties!.Bold = true);
        Assert.AreSame(presentation, delimiter.ControlProperties!.Presentation);
    }

    [TestMethod]
    public void ControlProperties_OfAnArgument_AreCreatedOnDemandToo()
    {
        var accent = new EquationAccent();

        Assert.IsNull(accent.Base.ControlPropertiesOrNull);
        RunProperties properties = accent.Base.ControlProperties;

        Assert.AreSame(accent.Base, properties.Parent);
        Assert.AreSame(properties, accent.Base.ControlProperties);
        Assert.IsNull(accent.ControlPropertiesOrNull, "The control properties of the argument are not those of the structure.");
    }

    // ---- Clone (FR-MTH-009) ----

    // Compares the declared values of two nodes of one kind: every property the kind declares that holds a string, a break or a value type.
    private static void AssertSameValues(EquationNode original, EquationNode copy)
    {
        Assert.AreEqual(original.GetType(), copy.GetType());
        foreach (PropertyInfo property in original.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            bool isValue = type == typeof(string) || type == typeof(EquationBreak) || type.IsValueType;
            if (!isValue || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            Assert.AreEqual(property.GetValue(original), property.GetValue(copy), original.GetType().Name + "." + property.Name);
        }
    }

    [TestMethod]
    public void Clone_OfEveryStructure_IsADeepDetachedCopy()
    {
        var kinds = new Dictionary<Type, (EquationNode Node, List<Action<EquationNode>> Changes)>();
        foreach ((string _, Func<EquationNode> create, Action<EquationNode> change) in Mutations())
        {
            EquationNode probe = create();
            if (!kinds.TryGetValue(probe.GetType(), out (EquationNode Node, List<Action<EquationNode>> Changes) entry))
            {
                entry = (probe, []);
                kinds[probe.GetType()] = entry;
            }

            entry.Changes.Add(change);
        }

        kinds[typeof(EquationFunction)] = (new EquationFunction(), []);
        Assert.HasCount(9, kinds, "The nine structures of this task.");
        foreach ((EquationNode node, List<Action<EquationNode>> changes) in kinds.Values)
        {
            foreach (Action<EquationNode> change in changes)
            {
                change(node);
            }

            int index = 0;
            foreach (EquationArgument argument in ArgumentsOf(node))
            {
                argument.Add(new EquationRun("n" + index++));
                argument.ArgumentSize = index % 3;
            }

            node.ControlProperties!.Bold = true;
            node.Preserved.Add(Payload("keep"));

            EquationNode copy = node.Clone();

            Assert.AreNotSame(node, copy);
            Assert.AreEqual(node.GetType(), copy.GetType());
            Assert.IsNull(copy.Parent);
            Assert.IsNull(copy.Presentation);
            AssertSameValues(node, copy);

            EquationArgument[] originals = [.. ArgumentsOf(node)];
            EquationArgument[] copies = [.. ArgumentsOf(copy)];
            Assert.HasCount(originals.Length, copies, node.GetType().Name);
            for (int i = 0; i < originals.Length; i++)
            {
                Assert.AreNotSame(originals[i], copies[i]);
                Assert.AreSame(copy, copies[i].Parent);
                Assert.AreEqual(originals[i].ArgumentSize, copies[i].ArgumentSize);
                Assert.HasCount(1, copies[i].Nodes);
                Assert.AreNotSame(originals[i].Nodes[0], copies[i].Nodes[0]);
                Assert.AreEqual(((EquationRun)originals[i].Nodes[0]).Text, ((EquationRun)copies[i].Nodes[0]).Text);
            }

            Assert.IsTrue(copy.ControlProperties!.Bold);
            Assert.AreNotSame(node.ControlProperties, copy.ControlProperties);
            Assert.AreSame(copy, copy.ControlProperties.Parent);
            Assert.AreEqual(1, copy.Preserved.Count);
            Assert.AreSame(node.Preserved[0], copy.Preserved[0], "Payloads are immutable, so the copy shares them.");

            // The copy is independent of the original.
            copy.ControlProperties.Bold = false;
            copies[0].Add(new EquationRun("extra"));
            Assert.IsTrue(node.ControlProperties!.Bold);
            Assert.HasCount(1, originals[0].Nodes);
        }
    }

    [TestMethod]
    public void Clone_OfAStructureWithoutControlProperties_DoesNotCreateThem()
    {
        var bar = new EquationBar();

        EquationBar copy = bar.Clone();

        Assert.IsNull(bar.ControlPropertiesOrNull);
        Assert.IsNull(copy.ControlPropertiesOrNull);
    }

    [TestMethod]
    public void Clone_KeepsUnknownTokens()
    {
        var fraction = new EquationFraction();
        fraction.SetKindFromToken("odd");
        var delimiter = new EquationDelimiter();
        delimiter.SetShapeFromToken("oddShape");
        var array = new EquationRows();
        array.SetRowSpacingRuleFromToken("9");
        array.SetBaseJustificationFromToken("middle");

        Assert.AreEqual("odd", fraction.Clone().KindToken);
        Assert.AreEqual("oddShape", delimiter.Clone().ShapeToken);
        Assert.AreEqual("9", array.Clone().RowSpacingRuleToken);
        Assert.AreEqual("middle", array.Clone().BaseJustificationToken);
        Assert.AreEqual(EquationFractionKind.Unknown, fraction.Clone().Kind);
    }

    [TestMethod]
    public void Clone_OfDelimiterAndEquationArray_CopiesEveryArgument()
    {
        var delimiter = new EquationDelimiter();
        delimiter.Arguments[0].Add(new EquationRun("a"));
        delimiter.AddArgument().Add(new EquationRun("b"));
        delimiter.AddArgument().Add(new EquationRun("c"));
        var array = new EquationRows();
        array.Rows[0].Add(new EquationRun("r1"));
        array.InsertRow(1).Add(new EquationRun("r2"));

        EquationDelimiter delimiterCopy = delimiter.Clone();
        EquationRows arrayCopy = array.Clone();

        Assert.HasCount(3, delimiterCopy.Arguments);
        Assert.AreEqual("c", ((EquationRun)delimiterCopy.Arguments[2].Nodes[0]).Text);
        Assert.HasCount(2, arrayCopy.Rows);
        Assert.AreEqual("r2", ((EquationRun)arrayCopy.Rows[1].Nodes[0]).Text);
        Assert.IsTrue(delimiterCopy.Arguments.All(argument => ReferenceEquals(argument.Parent, delimiterCopy)));
        Assert.IsTrue(arrayCopy.Rows.All(row => ReferenceEquals(row.Parent, arrayCopy)));
    }

    [TestMethod]
    public void Clone_OfAnAttachedStructure_IsDetached_AndNeedsNoPresentation()
    {
        (Presentation _, TextBody _, EquationZone zone) = NewAttachedZone();
        var fraction = new EquationFraction { Kind = EquationFractionKind.Linear };
        fraction.Numerator.Add(new EquationRun("1"));
        zone.Add(fraction);

        EquationFraction copy = fraction.Clone();

        Assert.IsNull(copy.Parent);
        Assert.IsNull(copy.Presentation);
        Assert.IsNull(copy.Numerator.Presentation);
        zone.Add(copy);
        Assert.AreSame(zone, copy.Parent);
    }

    [TestMethod]
    public void Clone_ReturnsTheKindOfTheStructure()
    {
        Assert.AreEqual(typeof(EquationAccent), typeof(EquationAccent).GetMethod(nameof(EquationNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(EquationFraction), typeof(EquationFraction).GetMethod(nameof(EquationNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(EquationRows), typeof(EquationRows).GetMethod(nameof(EquationNode.Clone))!.ReturnType);
    }
}
