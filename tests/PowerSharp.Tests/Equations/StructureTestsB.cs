// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of the structures lower and upper limit, matrix, n-ary operator, phantom, radical and the four script structures: their
/// arguments, nullable properties with effective defaults, the rectangular matrix grid and its column properties, the limit location
/// that depends on the operator, unknown tokens, clones and versioning (T19.01.05, FR-MTH-004, FR-MTH-007, FR-MTH-009, FR-MTH-010,
/// FR-MTH-029 to FR-MTH-034, FR-MTH-071, chapter 19 sections 3.2, 3.3, 5.2 and 6.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-004")]
[Requirement("FR-MTH-007")]
[Requirement("FR-MTH-009")]
[Requirement("FR-MTH-010")]
[Requirement("FR-MTH-029")]
[Requirement("FR-MTH-030")]
[Requirement("FR-MTH-031")]
[Requirement("FR-MTH-032")]
[Requirement("FR-MTH-033")]
[Requirement("FR-MTH-034")]
[Requirement("FR-MTH-071")]
public sealed class StructureTestsB
{
    // ---- Fixtures ----

    private static IEnumerable<(EquationNode Node, string[] ArgumentNames)> NewStructures()
    {
        yield return (new EquationLowerLimit(), ["Base", "Limit"]);
        yield return (new EquationUpperLimit(), ["Base", "Limit"]);
        yield return (new EquationNary(), ["Subscript", "Superscript", "Base"]);
        yield return (new EquationPhantom(), ["Base"]);
        yield return (new EquationRadical(), ["Degree", "Base"]);
        yield return (new EquationPreSubSuperscript(), ["Subscript", "Superscript", "Base"]);
        yield return (new EquationSubscript(), ["Base", "Subscript"]);
        yield return (new EquationSuperscript(), ["Base", "Superscript"]);
        yield return (new EquationSubSuperscript(), ["Base", "Subscript", "Superscript"]);
    }

    private static EquationArgument ArgumentNamed(EquationNode node, string name)
    {
        return (EquationArgument)node.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!.GetValue(node)!;
    }

    // A change of one declared property to a value that differs from the default, for each property of the structures.
    private static IEnumerable<(string Name, Func<EquationNode> Create, Action<EquationNode> Change)> Mutations()
    {
        yield return ("Matrix.BaselineAlignment", () => new EquationMatrix(2, 2), n => ((EquationMatrix)n).BaselineAlignment = EquationVerticalAlignment.Top);
        yield return ("Matrix.HidePlaceholders", () => new EquationMatrix(2, 2), n => ((EquationMatrix)n).HidePlaceholders = true);
        yield return ("Matrix.RowSpacingRule", () => new EquationMatrix(2, 2), n => ((EquationMatrix)n).RowSpacingRule = EquationSpacingRule.Double);
        yield return ("Matrix.RowSpacing", () => new EquationMatrix(2, 2), n => ((EquationMatrix)n).RowSpacing = 120);
        yield return ("Matrix.ColumnGapRule", () => new EquationMatrix(2, 2), n => ((EquationMatrix)n).ColumnGapRule = EquationSpacingRule.Exactly);
        yield return ("Matrix.ColumnGap", () => new EquationMatrix(2, 2), n => ((EquationMatrix)n).ColumnGap = 80);
        yield return ("Matrix.MinColumnWidth", () => new EquationMatrix(2, 2), n => ((EquationMatrix)n).MinColumnWidth = 400);
        yield return ("Matrix.ColumnAlignment", () => new EquationMatrix(2, 3), n => ((EquationMatrix)n).SetColumnAlignment(1, EquationHorizontalAlignment.Left));
        yield return ("Nary.Operator", () => new EquationNary(), n => ((EquationNary)n).Operator = "\u2211");
        yield return ("Nary.LimitLocation", () => new EquationNary(), n => ((EquationNary)n).LimitLocation = EquationLimitLocation.UnderOver);
        yield return ("Nary.Grow", () => new EquationNary(), n => ((EquationNary)n).Grow = true);
        yield return ("Nary.HideSubscript", () => new EquationNary(), n => ((EquationNary)n).HideSubscript = true);
        yield return ("Nary.HideSuperscript", () => new EquationNary(), n => ((EquationNary)n).HideSuperscript = true);
        yield return ("Phantom.Show", () => new EquationPhantom(), n => ((EquationPhantom)n).Show = false);
        yield return ("Phantom.ZeroWidth", () => new EquationPhantom(), n => ((EquationPhantom)n).ZeroWidth = true);
        yield return ("Phantom.ZeroAscent", () => new EquationPhantom(), n => ((EquationPhantom)n).ZeroAscent = true);
        yield return ("Phantom.ZeroDescent", () => new EquationPhantom(), n => ((EquationPhantom)n).ZeroDescent = true);
        yield return ("Phantom.Transparent", () => new EquationPhantom(), n => ((EquationPhantom)n).Transparent = true);
        yield return ("Radical.HideDegree", () => new EquationRadical(), n => ((EquationRadical)n).HideDegree = true);
        yield return ("SubSuperscript.AlignScripts", () => new EquationSubSuperscript(), n => ((EquationSubSuperscript)n).AlignScripts = true);
    }

    // ---- Arguments (FR-MTH-004, FR-MTH-029, FR-MTH-033, FR-MTH-034) ----

    [TestMethod]
    public void NewStructure_OwnsItsArguments_NeverNull_AndEmpty()
    {
        foreach ((EquationNode node, string[] names) in NewStructures())
        {
            string kind = node.GetType().Name;
            EquationArgument[] arguments = [.. names.Select(name => ArgumentNamed(node, name))];

            Assert.HasCount(names.Length, arguments, kind);
            foreach (EquationArgument argument in arguments)
            {
                Assert.IsNotNull(argument, kind);
                Assert.AreSame(node, argument.Parent, kind + " owns its arguments.");
                Assert.IsEmpty(argument.Nodes, kind);
                Assert.IsNull(argument.ArgumentSize, kind);
            }

            Assert.HasCount(arguments.Length, arguments.Distinct().ToArray(), kind + ": the arguments are distinct objects.");
            Assert.AreSame(arguments[0], ArgumentNamed(node, names[0]), kind + ": an argument is the same object every time.");
            Assert.IsNull(node.Parent, kind);
        }
    }

    [TestMethod]
    public void EachStructure_DeclaresExactlyItsArguments()
    {
        foreach ((EquationNode node, string[] names) in NewStructures())
        {
            string[] declared =
            [
                .. node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(static property => property.PropertyType == typeof(EquationArgument))
                    .Select(static property => property.Name)
                    .Order(StringComparer.Ordinal),
            ];

            CollectionAssert.AreEqual(names.Order(StringComparer.Ordinal).ToArray(), declared, node.GetType().Name);
        }
    }

    [TestMethod]
    public void Limits_HoldABaseAndALimit_AndDeclareNoProperty()
    {
        var lower = new EquationLowerLimit();
        var upper = new EquationUpperLimit();

        lower.Base.Add(new EquationRun("lim"));
        lower.Limit.Add(new EquationRun("n"));
        upper.Base.Add(new EquationRun("a"));
        upper.Limit.Add(new EquationRun("b"));

        Assert.AreEqual("lim", ((EquationRun)lower.Base.Nodes[0]).Text);
        Assert.AreEqual("n", ((EquationRun)lower.Limit.Nodes[0]).Text);
        Assert.AreEqual("b", ((EquationRun)upper.Limit.Nodes[0]).Text);
        foreach (Type type in new[] { typeof(EquationLowerLimit), typeof(EquationUpperLimit) })
        {
            Assert.IsEmpty(
                type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(EquationArgument)),
                type.Name);
        }
    }

    [TestMethod]
    public void Scripts_HoldTheirArguments_AndOnlySubSuperscriptHasAFlag()
    {
        var sub = new EquationSubscript();
        var sup = new EquationSuperscript();
        var pre = new EquationPreSubSuperscript();
        var both = new EquationSubSuperscript();

        sub.Base.Add(new EquationRun("x"));
        sub.Subscript.Add(new EquationRun("i"));
        sup.Base.Add(new EquationRun("x"));
        sup.Superscript.Add(new EquationRun("2"));
        pre.Base.Add(new EquationRun("C"));
        pre.Subscript.Add(new EquationRun("n"));
        pre.Superscript.Add(new EquationRun("m"));
        both.Base.Add(new EquationRun("x"));
        both.Subscript.Add(new EquationRun("i"));
        both.Superscript.Add(new EquationRun("2"));

        Assert.AreEqual("i", ((EquationRun)sub.Subscript.Nodes[0]).Text);
        Assert.AreEqual("2", ((EquationRun)sup.Superscript.Nodes[0]).Text);
        Assert.AreEqual("m", ((EquationRun)pre.Superscript.Nodes[0]).Text);
        Assert.AreEqual("2", ((EquationRun)both.Superscript.Nodes[0]).Text);
        Assert.IsNull(both.AlignScripts);
        Assert.IsFalse(both.EffectiveAlignScripts);
        both.AlignScripts = true;
        Assert.IsTrue(both.EffectiveAlignScripts);
        Assert.IsEmpty(typeof(EquationSubscript).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(EquationArgument)));
        Assert.IsEmpty(typeof(EquationSuperscript).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(EquationArgument)));
        Assert.IsEmpty(typeof(EquationPreSubSuperscript).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(EquationArgument)));
    }

    [TestMethod]
    public void Radical_HasADegreeAndABase_AndTheDegreeFlagDefaultsToOff()
    {
        var radical = new EquationRadical();

        Assert.IsNull(radical.HideDegree);
        Assert.IsFalse(radical.EffectiveHideDegree);
        radical.Degree.Add(new EquationRun("3"));
        radical.Base.Add(new EquationRun("x"));
        radical.HideDegree = true;

        Assert.IsTrue(radical.EffectiveHideDegree);
        Assert.AreEqual("3", ((EquationRun)radical.Degree.Nodes[0]).Text, "A hidden degree is kept.");
        radical.HideDegree = null;
        Assert.IsFalse(radical.EffectiveHideDegree);
    }

    [TestMethod]
    public void Phantom_ShowsByDefault_AndTheOtherFlagsAreOff()
    {
        var phantom = new EquationPhantom();

        Assert.IsNull(phantom.Show);
        Assert.IsTrue(phantom.EffectiveShow);
        Assert.IsFalse(phantom.EffectiveZeroWidth);
        Assert.IsFalse(phantom.EffectiveZeroAscent);
        Assert.IsFalse(phantom.EffectiveZeroDescent);
        Assert.IsFalse(phantom.EffectiveTransparent);

        phantom.Show = false;
        phantom.ZeroWidth = true;
        phantom.ZeroAscent = true;
        phantom.ZeroDescent = true;
        phantom.Transparent = true;

        Assert.IsFalse(phantom.EffectiveShow);
        Assert.IsTrue(phantom.EffectiveZeroWidth);
        Assert.IsTrue(phantom.EffectiveZeroAscent);
        Assert.IsTrue(phantom.EffectiveZeroDescent);
        Assert.IsTrue(phantom.EffectiveTransparent);
        phantom.Show = null;
        Assert.IsTrue(phantom.EffectiveShow);
    }

    // ---- N-ary operators and the limit location by operator (FR-MTH-031, section 6.1) ----

    [TestMethod]
    public void Nary_DefaultsToTheIntegralWithItsLimitsAsScripts()
    {
        var nary = new EquationNary();

        Assert.IsNull(nary.Operator);
        Assert.IsNull(nary.LimitLocation);
        Assert.IsNull(nary.Grow);
        Assert.IsNull(nary.HideSubscript);
        Assert.IsNull(nary.HideSuperscript);
        Assert.AreEqual("\u222B", nary.EffectiveOperator);
        Assert.AreEqual(EquationLimitLocation.SubSuperscript, nary.EffectiveLimitLocation);
        Assert.IsFalse(nary.EffectiveGrow);
        Assert.IsFalse(nary.EffectiveHideSubscript);
        Assert.IsFalse(nary.EffectiveHideSuperscript);
    }

    [TestMethod]
    [DataRow("\u222B", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u222C", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u222D", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u222E", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u222F", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u2230", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u2231", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u2232", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u2233", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u2A0B", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u2A0F", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u2A1C", EquationLimitLocation.SubSuperscript)]
    [DataRow("\u222A", EquationLimitLocation.UnderOver)]
    [DataRow("\u2234", EquationLimitLocation.UnderOver)]
    [DataRow("\u2A0A", EquationLimitLocation.UnderOver)]
    [DataRow("\u2A1D", EquationLimitLocation.UnderOver)]
    [DataRow("\u2211", EquationLimitLocation.UnderOver)]
    [DataRow("\u220F", EquationLimitLocation.UnderOver)]
    [DataRow("\u2210", EquationLimitLocation.UnderOver)]
    [DataRow("\u22C0", EquationLimitLocation.UnderOver)]
    [DataRow("\u22C1", EquationLimitLocation.UnderOver)]
    [DataRow("\u22C2", EquationLimitLocation.UnderOver)]
    [DataRow("\u22C3", EquationLimitLocation.UnderOver)]
    [DataRow("", EquationLimitLocation.UnderOver)]
    [DataRow("x", EquationLimitLocation.UnderOver)]
    [DataRow("\U0001D6FC", EquationLimitLocation.UnderOver)]
    public void Nary_LimitLocation_FollowsTheOperator_WhenNoneIsDeclared(string @operator, EquationLimitLocation expected)
    {
        var nary = new EquationNary { Operator = @operator };

        Assert.IsNull(nary.LimitLocation);
        Assert.AreEqual(expected, nary.EffectiveLimitLocation);
        Assert.AreEqual(expected, EquationNary.DefaultLimitLocation(@operator));
    }

    [TestMethod]
    public void Nary_DeclaredLimitLocation_WinsOverTheOperator()
    {
        var sum = new EquationNary { Operator = "\u2211", LimitLocation = EquationLimitLocation.SubSuperscript };
        var integral = new EquationNary { LimitLocation = EquationLimitLocation.UnderOver };

        Assert.AreEqual(EquationLimitLocation.SubSuperscript, sum.EffectiveLimitLocation);
        Assert.AreEqual(EquationLimitLocation.UnderOver, integral.EffectiveLimitLocation);

        integral.LimitLocation = null;
        Assert.AreEqual(EquationLimitLocation.SubSuperscript, integral.EffectiveLimitLocation);
        integral.Operator = "\u2211";
        Assert.AreEqual(EquationLimitLocation.UnderOver, integral.EffectiveLimitLocation, "The location follows the operator when it changes.");
    }

    [TestMethod]
    public void Nary_EmptyOperatorIsDeclared_AndIsNotTheDefaultIntegral()
    {
        var nary = new EquationNary { Operator = string.Empty };

        Assert.AreEqual(string.Empty, nary.Operator);
        Assert.AreEqual(string.Empty, nary.EffectiveOperator);
        Assert.AreEqual(EquationLimitLocation.UnderOver, nary.EffectiveLimitLocation);
        nary.Operator = null;
        Assert.AreEqual("\u222B", nary.EffectiveOperator);
    }

    [TestMethod]
    public void Nary_Operator_IsOneCodePointOrEmpty()
    {
        var nary = new EquationNary();

        nary.Operator = "\U0001D6FC";
        Assert.ThrowsExactly<ArgumentException>(() => nary.Operator = "\u2211\u2211");
        Assert.ThrowsExactly<ArgumentException>(() => nary.Operator = "\uD800");

        Assert.AreEqual("\U0001D6FC", nary.Operator);
        Assert.ThrowsExactly<ArgumentNullException>(() => EquationNary.DefaultLimitLocation(null!));
    }

    [TestMethod]
    public void NaryLimitLocation_KeepsAnUnknownToken()
    {
        var nary = new EquationNary();

        Assert.ThrowsExactly<ArgumentException>(() => nary.LimitLocation = EquationLimitLocation.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => nary.LimitLocation = (EquationLimitLocation)9);

        nary.SetLimitLocationFromToken("elsewhere");

        Assert.AreEqual(EquationLimitLocation.Unknown, nary.LimitLocation);
        Assert.AreEqual("elsewhere", nary.LimitLocationToken);
        Assert.AreEqual(EquationLimitLocation.SubSuperscript, nary.EffectiveLimitLocation, "An unknown location falls back to the operator's default.");

        nary.LimitLocation = EquationLimitLocation.Unknown;
        Assert.AreEqual("elsewhere", nary.LimitLocationToken);
        nary.LimitLocation = EquationLimitLocation.UnderOver;
        Assert.AreEqual("undOvr", nary.LimitLocationToken);
        nary.LimitLocation = EquationLimitLocation.SubSuperscript;
        Assert.AreEqual("subSup", nary.LimitLocationToken);
        nary.LimitLocation = null;
        Assert.IsNull(nary.LimitLocationToken);
        Assert.ThrowsExactly<ArgumentException>(() => nary.SetLimitLocationFromToken(string.Empty));
    }

    // ---- Matrix grid (FR-MTH-007, FR-MTH-030) ----

    [TestMethod]
    public void Matrix_IsARectangularGridOfOwnedEmptyArguments()
    {
        var matrix = new EquationMatrix(3, 4);

        Assert.AreEqual(3, matrix.RowCount);
        Assert.AreEqual(4, matrix.ColumnCount);
        var seen = new HashSet<EquationArgument>();
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 4; column++)
            {
                EquationArgument cell = matrix[row, column];
                Assert.IsNotNull(cell);
                Assert.AreSame(matrix, cell.Parent);
                Assert.IsEmpty(cell.Nodes);
                Assert.IsTrue(seen.Add(cell), "Every cell is its own argument.");
                Assert.AreSame(cell, matrix[row, column]);
            }
        }

        Assert.HasCount(12, seen);
    }

    [TestMethod]
    public void Matrix_CellsAreAddressedByRowAndColumn()
    {
        var matrix = new EquationMatrix(2, 3);
        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                matrix[row, column].Add(new EquationRun(row + "," + column));
            }
        }

        Assert.AreEqual("0,2", ((EquationRun)matrix[0, 2].Nodes[0]).Text);
        Assert.AreEqual("1,0", ((EquationRun)matrix[1, 0].Nodes[0]).Text);
        Assert.AreEqual("1,2", ((EquationRun)matrix[1, 2].Nodes[0]).Text);
    }

    [TestMethod]
    public void Matrix_Size_IsAtLeastOneByOne_AndAtMostTheCellLimit()
    {
        Assert.AreEqual(1, new EquationMatrix(1, 1).RowCount);
        Assert.AreEqual(10_000, new EquationMatrix(100, 100).RowCount * new EquationMatrix(100, 100).ColumnCount);
        Assert.AreEqual(10_000, new EquationMatrix(1, 10_000).ColumnCount);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationMatrix(0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationMatrix(1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationMatrix(-1, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationMatrix(2, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationMatrix(101, 100));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EquationMatrix(int.MaxValue, int.MaxValue));
    }

    [TestMethod]
    public void Matrix_IndexerRefusesCellsOutsideTheGrid()
    {
        var matrix = new EquationMatrix(2, 3);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[-1, 0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[2, 0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[0, -1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[0, 3]);
        Assert.IsNotNull(matrix[1, 2]);
    }

    [TestMethod]
    public void Matrix_DeclaresNothing_AndReportsTheDefaults()
    {
        var matrix = new EquationMatrix(2, 2);

        Assert.IsNull(matrix.BaselineAlignment);
        Assert.IsNull(matrix.HidePlaceholders);
        Assert.IsNull(matrix.RowSpacingRule);
        Assert.IsNull(matrix.RowSpacing);
        Assert.IsNull(matrix.ColumnGapRule);
        Assert.IsNull(matrix.ColumnGap);
        Assert.IsNull(matrix.MinColumnWidth);
        Assert.AreEqual(EquationVerticalAlignment.Center, matrix.EffectiveBaselineAlignment);
        Assert.IsFalse(matrix.EffectiveHidePlaceholders);
        Assert.AreEqual(EquationSpacingRule.Single, matrix.EffectiveRowSpacingRule);
        Assert.AreEqual(0, matrix.EffectiveRowSpacing);
        Assert.AreEqual(EquationSpacingRule.Single, matrix.EffectiveColumnGapRule);
        Assert.AreEqual(0, matrix.EffectiveColumnGap);
        Assert.AreEqual(0, matrix.EffectiveMinColumnWidth);
        Assert.AreEqual(EquationHorizontalAlignment.Center, matrix.GetColumnAlignment(0));
        Assert.AreEqual(EquationHorizontalAlignment.Center, matrix.GetColumnAlignment(1));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(0));
    }

    [TestMethod]
    public void Matrix_Properties_AreStoredAndCleared()
    {
        var matrix = new EquationMatrix(2, 2)
        {
            BaselineAlignment = EquationVerticalAlignment.Bottom,
            HidePlaceholders = true,
            RowSpacingRule = EquationSpacingRule.Exactly,
            RowSpacing = 280,
            ColumnGapRule = EquationSpacingRule.Multiple,
            ColumnGap = 3,
            MinColumnWidth = 600,
        };

        Assert.AreEqual(EquationVerticalAlignment.Bottom, matrix.EffectiveBaselineAlignment);
        Assert.IsTrue(matrix.EffectiveHidePlaceholders);
        Assert.AreEqual(EquationSpacingRule.Exactly, matrix.EffectiveRowSpacingRule);
        Assert.AreEqual(280, matrix.EffectiveRowSpacing);
        Assert.AreEqual(EquationSpacingRule.Multiple, matrix.EffectiveColumnGapRule);
        Assert.AreEqual(3, matrix.EffectiveColumnGap);
        Assert.AreEqual(600, matrix.EffectiveMinColumnWidth);

        matrix.BaselineAlignment = null;
        matrix.RowSpacing = null;
        matrix.MinColumnWidth = null;

        Assert.AreEqual(EquationVerticalAlignment.Center, matrix.EffectiveBaselineAlignment);
        Assert.AreEqual(0, matrix.EffectiveRowSpacing);
        Assert.AreEqual(0, matrix.EffectiveMinColumnWidth);
    }

    [TestMethod]
    public void Matrix_SpacingValues_RefuseNegativeNumbers()
    {
        var matrix = new EquationMatrix(1, 1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.RowSpacing = -1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.ColumnGap = -1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.MinColumnWidth = -1);

        Assert.IsNull(matrix.RowSpacing);
        Assert.IsNull(matrix.ColumnGap);
        Assert.IsNull(matrix.MinColumnWidth);
        matrix.RowSpacing = 0;
        Assert.AreEqual(0, matrix.RowSpacing, "Zero is declared, not absent.");
    }

    [TestMethod]
    public void MatrixEnumerations_KeepUnknownTokens()
    {
        var matrix = new EquationMatrix(1, 1);

        matrix.SetBaseJustificationFromToken("middle");
        matrix.SetRowSpacingRuleFromToken("7");
        matrix.SetColumnGapRuleFromToken("-1");

        Assert.AreEqual(EquationVerticalAlignment.Unknown, matrix.BaselineAlignment);
        Assert.AreEqual("middle", matrix.BaseJustificationToken);
        Assert.AreEqual(EquationVerticalAlignment.Center, matrix.EffectiveBaselineAlignment);
        Assert.AreEqual(EquationSpacingRule.Unknown, matrix.RowSpacingRule);
        Assert.AreEqual("7", matrix.RowSpacingRuleToken);
        Assert.AreEqual(EquationSpacingRule.Single, matrix.EffectiveRowSpacingRule);
        Assert.AreEqual(EquationSpacingRule.Unknown, matrix.ColumnGapRule);
        Assert.AreEqual("-1", matrix.ColumnGapRuleToken);
        Assert.ThrowsExactly<ArgumentException>(() => new EquationMatrix(1, 1).BaselineAlignment = EquationVerticalAlignment.Unknown);

        matrix.BaselineAlignment = EquationVerticalAlignment.Unknown;
        Assert.AreEqual("middle", matrix.BaseJustificationToken);
        matrix.BaselineAlignment = EquationVerticalAlignment.Top;
        Assert.AreEqual("top", matrix.BaseJustificationToken);
        matrix.RowSpacingRule = EquationSpacingRule.Double;
        Assert.AreEqual("2", matrix.RowSpacingRuleToken);
        Assert.ThrowsExactly<ArgumentException>(() => matrix.SetColumnGapRuleFromToken(string.Empty));
    }

    // ---- Column properties (FR-MTH-030, FR-MTH-071) ----

    [TestMethod]
    public void ColumnAlignment_IsDeclaredPerColumn_AndDefaultsToCenter()
    {
        var matrix = new EquationMatrix(2, 4);

        matrix.SetColumnAlignment(1, EquationHorizontalAlignment.Left);
        matrix.SetColumnAlignment(3, EquationHorizontalAlignment.Right);

        Assert.AreEqual(EquationHorizontalAlignment.Center, matrix.GetColumnAlignment(0));
        Assert.AreEqual(EquationHorizontalAlignment.Left, matrix.GetColumnAlignment(1));
        Assert.AreEqual(EquationHorizontalAlignment.Center, matrix.GetColumnAlignment(2));
        Assert.AreEqual(EquationHorizontalAlignment.Right, matrix.GetColumnAlignment(3));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual(EquationHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(1));
    }

    [TestMethod]
    public void ColumnAlignment_RangeSetsConsecutiveColumns_AndNullDeclaresNone()
    {
        var matrix = new EquationMatrix(1, 6);

        matrix.SetColumnAlignment(1, EquationHorizontalAlignment.Right, 3);

        EquationHorizontalAlignment?[] declared = [.. Enumerable.Range(0, 6).Select(matrix.GetDeclaredColumnAlignment)];
        CollectionAssert.AreEqual(
            new EquationHorizontalAlignment?[] { null, EquationHorizontalAlignment.Right, EquationHorizontalAlignment.Right, EquationHorizontalAlignment.Right, null, null },
            declared);

        matrix.SetColumnAlignment(2, EquationHorizontalAlignment.Left, 2);
        matrix.SetColumnAlignment(0, null, 2);

        declared = [.. Enumerable.Range(0, 6).Select(matrix.GetDeclaredColumnAlignment)];
        CollectionAssert.AreEqual(
            new EquationHorizontalAlignment?[] { null, null, EquationHorizontalAlignment.Left, EquationHorizontalAlignment.Left, null, null },
            declared);
        matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Center, 6);
        Assert.IsTrue(Enumerable.Range(0, 6).All(column => matrix.GetDeclaredColumnAlignment(column) == EquationHorizontalAlignment.Center), "Center is declared when it is set.");
    }

    [TestMethod]
    public void ColumnAlignment_RefusesRangesOutsideTheColumns_AndChangesNothing()
    {
        var matrix = new EquationMatrix(2, 3);
        matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Left, 3);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(-1, EquationHorizontalAlignment.Right));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(3, EquationHorizontalAlignment.Right));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Right, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(1, EquationHorizontalAlignment.Right, 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(0, (EquationHorizontalAlignment)8));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetColumnAlignment(3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetColumnAlignment(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetDeclaredColumnAlignment(3));

        Assert.IsTrue(Enumerable.Range(0, 3).All(column => matrix.GetColumnAlignment(column) == EquationHorizontalAlignment.Left));
    }

    [TestMethod]
    public void ColumnAlignment_UnknownToken_IsKeptPerColumn_AndSetsAsAWholeOrNotAtAll()
    {
        var matrix = new EquationMatrix(1, 3);
        matrix.SetColumnAlignmentFromToken(1, "justify");

        Assert.AreEqual(EquationHorizontalAlignment.Unknown, matrix.GetDeclaredColumnAlignment(1));
        Assert.AreEqual(EquationHorizontalAlignment.Center, matrix.GetColumnAlignment(1), "An unknown alignment is laid out as the default.");
        Assert.AreEqual("justify", matrix.GetColumnAlignmentToken(1));
        Assert.IsNull(matrix.GetColumnAlignmentToken(0));

        // Unknown is accepted only for columns that hold an unknown token, and a refused range changes nothing.
        matrix.SetColumnAlignment(1, EquationHorizontalAlignment.Unknown);
        Assert.AreEqual("justify", matrix.GetColumnAlignmentToken(1));
        matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Left);
        Assert.ThrowsExactly<ArgumentException>(() => matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Unknown, 2));
        Assert.AreEqual(EquationHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual("justify", matrix.GetColumnAlignmentToken(1));

        matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Right, 3);
        Assert.IsNull(matrix.GetColumnAlignmentToken(1) is { } token && token == "justify" ? token : null);
        Assert.AreEqual("right", matrix.GetColumnAlignmentToken(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignmentFromToken(3, "left"));
        Assert.ThrowsExactly<ArgumentException>(() => matrix.SetColumnAlignmentFromToken(0, string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => matrix.SetColumnAlignmentFromToken(0, null!));
    }

    [TestMethod]
    public void ColumnProperties_CoverExactlyTheColumnCount()
    {
        var matrix = new EquationMatrix(4, 5);

        matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Right, 5);

        for (int column = 0; column < matrix.ColumnCount; column++)
        {
            Assert.AreEqual(EquationHorizontalAlignment.Right, matrix.GetDeclaredColumnAlignment(column));
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetDeclaredColumnAlignment(matrix.ColumnCount));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Left, matrix.ColumnCount + 1));
    }

    [TestMethod]
    public void ColumnAlignment_RecordsOneChangePerCall_OnlyWhenItDiffers()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var matrix = new EquationMatrix(2, 5);
        zone.Add(matrix);

        AssertOneChange(presentation, body, () => matrix.SetColumnAlignment(1, EquationHorizontalAlignment.Left, 3));
        AssertNoChange(presentation, body, () => matrix.SetColumnAlignment(1, EquationHorizontalAlignment.Left, 3));
        AssertOneChange(presentation, body, () => matrix.SetColumnAlignment(2, EquationHorizontalAlignment.Left, 3));
        AssertOneChange(presentation, body, () => matrix.SetColumnAlignment(0, null, 5));
        AssertNoChange(presentation, body, () => matrix.SetColumnAlignment(0, null, 5));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(4, EquationHorizontalAlignment.Right, 2)));
        AssertOneChange(presentation, body, () => matrix.SetColumnAlignmentFromToken(0, "odd"));
        AssertNoChange(presentation, body, () => matrix.SetColumnAlignmentFromToken(0, "odd"));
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
    public void ChangingACell_OfAMatrixInABody_RecordsOneChange()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var matrix = new EquationMatrix(2, 2);
        zone.Add(matrix);

        AssertOneChange(presentation, body, () => matrix[1, 0].Add(new EquationRun("a")));
        AssertOneChange(presentation, body, () => matrix[1, 0].Clear());
        Assert.AreSame(presentation, matrix[0, 1].Presentation);
    }

    [TestMethod]
    public void RefusedValues_ChangeNothing()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var nary = new EquationNary();
        var matrix = new EquationMatrix(1, 2);
        zone.Add(nary);
        zone.Add(matrix);

        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => nary.Operator = "ab"));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => nary.LimitLocation = EquationLimitLocation.Unknown));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.ColumnGap = -2));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[5, 5].Add(new EquationRun("x"))));
    }

    // ---- Control properties (FR-MTH-006) ----

    [TestMethod]
    public void ControlProperties_OfAMatrixAndANary_AreVersionedWithTheBody()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var nary = new EquationNary();
        var matrix = new EquationMatrix(1, 1);
        zone.Add(nary);
        zone.Add(matrix);

        AssertNoChange(presentation, body, () => _ = nary.ControlProperties);
        AssertOneChange(presentation, body, () => nary.ControlProperties!.Bold = true);
        AssertOneChange(presentation, body, () => matrix.ControlProperties!.Italic = true);
        Assert.AreSame(nary, nary.ControlProperties!.Parent);
        Assert.AreSame(matrix, matrix.ControlProperties!.Parent);
    }

    // ---- Clone (FR-MTH-009) ----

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

        foreach ((EquationNode node, string[] _) in NewStructures())
        {
            if (!kinds.ContainsKey(node.GetType()))
            {
                kinds[node.GetType()] = (node, []);
            }
        }

        Assert.HasCount(10, kinds, "The ten structures of this task (the two limits count as two).");
        foreach ((EquationNode node, List<Action<EquationNode>> changes) in kinds.Values)
        {
            foreach (Action<EquationNode> change in changes)
            {
                change(node);
            }

            EquationArgument[] originals = ArgumentsOfAny(node);
            for (int i = 0; i < originals.Length; i++)
            {
                originals[i].Add(new EquationRun("n" + i));
                originals[i].ArgumentSize = (i % 5) - 2;
            }

            node.ControlProperties!.Bold = true;
            node.Preserved.Add(Payload("keep"));

            EquationNode copy = node.Clone();

            Assert.AreNotSame(node, copy);
            Assert.AreEqual(node.GetType(), copy.GetType());
            Assert.IsNull(copy.Parent);
            Assert.IsNull(copy.Presentation);
            AssertSameValues(node, copy);

            EquationArgument[] copies = ArgumentsOfAny(copy);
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
            Assert.AreEqual(1, copy.Preserved.Count);
            Assert.AreSame(node.Preserved[0], copy.Preserved[0], "Payloads are immutable, so the copy shares them.");

            copy.ControlProperties.Bold = false;
            copies[0].Add(new EquationRun("extra"));
            Assert.IsTrue(node.ControlProperties!.Bold);
            Assert.HasCount(1, originals[0].Nodes);
        }
    }

    private static EquationArgument[] ArgumentsOfAny(EquationNode node)
    {
        if (node is EquationMatrix matrix)
        {
            return
            [
                .. Enumerable.Range(0, matrix.RowCount)
                    .SelectMany(row => Enumerable.Range(0, matrix.ColumnCount).Select(column => matrix[row, column])),
            ];
        }

        return
        [
            .. node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(static property => property.PropertyType == typeof(EquationArgument))
                .Select(property => (EquationArgument)property.GetValue(node)!),
        ];
    }

    private static void AssertSameValues(EquationNode original, EquationNode copy)
    {
        foreach (PropertyInfo property in original.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            bool isValue = type == typeof(string) || type.IsValueType;
            if (!isValue || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            Assert.AreEqual(property.GetValue(original), property.GetValue(copy), original.GetType().Name + "." + property.Name);
        }
    }

    [TestMethod]
    public void Clone_OfAMatrix_CopiesTheGridTheColumnAlignmentsAndUnknownTokens()
    {
        var matrix = new EquationMatrix(2, 3);
        matrix[1, 2].Add(new EquationRun("z"));
        matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Left, 2);
        matrix.SetColumnAlignmentFromToken(2, "odd");
        matrix.SetRowSpacingRuleFromToken("9");

        EquationMatrix copy = matrix.Clone();

        Assert.AreEqual(2, copy.RowCount);
        Assert.AreEqual(3, copy.ColumnCount);
        Assert.AreEqual("z", ((EquationRun)copy[1, 2].Nodes[0]).Text);
        Assert.AreNotSame(matrix[1, 2], copy[1, 2]);
        Assert.AreSame(copy, copy[0, 0].Parent);
        Assert.AreEqual(EquationHorizontalAlignment.Left, copy.GetDeclaredColumnAlignment(1));
        Assert.AreEqual("odd", copy.GetColumnAlignmentToken(2));
        Assert.AreEqual("9", copy.RowSpacingRuleToken);

        copy.SetColumnAlignment(0, EquationHorizontalAlignment.Right);
        Assert.AreEqual(EquationHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0), "The copy's alignments are its own.");
    }

    [TestMethod]
    public void Clone_KeepsTheUnknownLimitLocation()
    {
        var nary = new EquationNary();
        nary.SetLimitLocationFromToken("elsewhere");

        EquationNary copy = nary.Clone();

        Assert.AreEqual("elsewhere", copy.LimitLocationToken);
        Assert.AreEqual(EquationLimitLocation.Unknown, copy.LimitLocation);
    }

    [TestMethod]
    public void Clone_ReturnsTheKindOfTheStructure()
    {
        Assert.AreEqual(typeof(EquationMatrix), typeof(EquationMatrix).GetMethod(nameof(EquationNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(EquationNary), typeof(EquationNary).GetMethod(nameof(EquationNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(EquationSubSuperscript), typeof(EquationSubSuperscript).GetMethod(nameof(EquationNode.Clone))!.ReturnType);
    }
}
