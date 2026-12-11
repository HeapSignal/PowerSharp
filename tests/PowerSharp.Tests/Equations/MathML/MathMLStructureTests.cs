// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>
/// Golden tests of the structure mapping of the MathML writer: one expected document per structure and form (T19.09.01, FR-MTH-140,
/// FR-MTH-143, chapter 19 section 6.5.1). Runs hold single tokens, so the expectations do not depend on the token rules of T19.09.02.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-140")]
[Requirement("FR-MTH-143")]
public sealed class MathMLStructureTests
{
    private const string Ns = "http://www.w3.org/1998/Math/MathML";
    private const string InlineOpen = "<math xmlns=\"" + Ns + "\" display=\"inline\">";
    private const string BlockOpen = "<math xmlns=\"" + Ns + "\" display=\"block\">";
    private const string Close = "</math>";

    private static readonly string[] s_coreElements =
    [
        "annotation", "annotation-xml", "maction", "math", "merror", "mfrac", "mi", "mmultiscripts", "mn", "mo", "mover", "mpadded",
        "mphantom", "mprescripts", "mroot", "mrow", "ms", "mspace", "msqrt", "mstyle", "msub", "msubsup", "msup", "mtable", "mtd", "mtext",
        "mtr", "munder", "munderover", "semantics",
    ];

    // ---- Helpers ----

    private static EquationRun R(string text)
    {
        return new EquationRun(text);
    }

    private static EquationZone Zone(params EquationNode[] nodes)
    {
        var zone = new EquationZone();
        foreach (EquationNode node in nodes)
        {
            zone.Add(node);
        }

        return zone;
    }

    private static T Fill<T>(T node, EquationArgument argument, params string[] runs)
        where T : EquationNode
    {
        foreach (string run in runs)
        {
            argument.Add(R(run));
        }

        return node;
    }

    private static string Inline(params EquationNode[] nodes)
    {
        return MathMLWriter.Write(Zone(nodes));
    }

    private static string Expect(string body)
    {
        return InlineOpen + body + Close;
    }

    private static string Fence(string character, bool stretchy = true, bool symmetric = true)
    {
        return "<mo fence=\"true\" stretchy=\"" + (stretchy ? "true" : "false") + "\" symmetric=\"" + (symmetric ? "true" : "false") + "\">"
            + character + "</mo>";
    }

    private static EquationFraction Fraction(EquationFractionKind? kind, string numerator = "a", string denominator = "b")
    {
        var fraction = new EquationFraction { Kind = kind };
        fraction.Numerator.Add(R(numerator));
        fraction.Denominator.Add(R(denominator));
        return fraction;
    }

    private static EquationNary Nary(string? character, bool hideLower, bool hideUpper, EquationLimitLocation? location = null)
    {
        var nary = new EquationNary { Operator = character, HideSubscript = hideLower, HideSuperscript = hideUpper, LimitLocation = location };
        nary.Subscript.Add(R("i"));
        nary.Superscript.Add(R("n"));
        nary.Base.Add(R("a"));
        return nary;
    }

    private static EquationBorderBox Border(Action<EquationBorderBox> configure)
    {
        var box = new EquationBorderBox();
        box.Base.Add(R("x"));
        configure(box);
        return box;
    }

    private static EquationPhantom Phantom(Action<EquationPhantom> configure)
    {
        var phantom = new EquationPhantom();
        phantom.Base.Add(R("x"));
        configure(phantom);
        return phantom;
    }

    // Attaches without the nesting check of the public API, to build a tree deeper than the model lets an application build.
    private static void AttachUnchecked(EquationArgument argument, EquationNode node)
    {
        FieldInfo field = typeof(EquationArgument).GetField("_nodes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var list = (MathNodeList)field.GetValue(argument)!;
        list.AttachLast(node);
    }

    // ---- Roots ----

    [TestMethod]
    public void Zone_IsInlineMath_InTheMathMLNamespace()
    {
        Assert.AreEqual(InlineOpen + "<mi>x</mi>" + Close, Inline(R("x")));
    }

    [TestMethod]
    public void EmptyZone_IsAnEmptyMathElement()
    {
        Assert.AreEqual("<math xmlns=\"" + Ns + "\" display=\"inline\" />", Inline());
    }

    [TestMethod]
    public void Paragraph_WithOneZone_IsBlockMath()
    {
        var paragraph = new EquationParagraph();
        paragraph.Zones[0].Add(R("x"));

        Assert.AreEqual(BlockOpen + "<mi>x</mi>" + Close, MathMLWriter.Write(paragraph));
    }

    [TestMethod]
    [DataRow(EquationJustification.Left, " style=\"text-align:left\"")]
    [DataRow(EquationJustification.Right, " style=\"text-align:right\"")]
    [DataRow(EquationJustification.Center, "")]
    [DataRow(EquationJustification.CenterGroup, "")]
    public void Paragraph_LeftAndRightJustification_AreCarriedAsTextAlign(EquationJustification justification, string attribute)
    {
        var paragraph = new EquationParagraph { Justification = justification };
        paragraph.Zones[0].Add(R("x"));

        Assert.AreEqual("<math xmlns=\"" + Ns + "\" display=\"block\"" + attribute + "><mi>x</mi>" + Close, MathMLWriter.Write(paragraph));
    }

    [TestMethod]
    [DataRow(EquationJustification.CenterGroup, "text-align:left")]
    [DataRow(EquationJustification.Left, "text-align:left")]
    [DataRow(EquationJustification.Right, "text-align:right")]
    [DataRow(EquationJustification.Center, "text-align:center")]
    public void Paragraph_WithSeveralZones_IsATableOfLines(EquationJustification justification, string align)
    {
        var paragraph = new EquationParagraph { Justification = justification };
        paragraph.Zones[0].Add(R("a"));
        var second = new EquationZone();
        second.Add(R("b"));
        paragraph.AddZone(second);

        string cell = "<mtd style=\"" + align + "\">";
        string expected = BlockOpen + "<mtable><mtr>" + cell + "<mi>a</mi></mtd></mtr><mtr>" + cell + "<mi>b</mi></mtd></mtr></mtable>" + Close;
        Assert.AreEqual(expected, MathMLWriter.Write(paragraph));
    }

    // ---- Fractions ----

    [TestMethod]
    public void Fraction_Bar_IsMfrac()
    {
        Assert.AreEqual(Expect("<mfrac><mi>a</mi><mi>b</mi></mfrac>"), Inline(Fraction(null)));
    }

    [TestMethod]
    public void Fraction_NoBar_HasZeroLineThickness()
    {
        Assert.AreEqual(Expect("<mfrac linethickness=\"0\"><mi>a</mi><mi>b</mi></mfrac>"), Inline(Fraction(EquationFractionKind.NoBar)));
    }

    [TestMethod]
    [DataRow(EquationFractionKind.Skewed)]
    [DataRow(EquationFractionKind.Linear)]
    public void Fraction_SkewedAndLinear_AreARowAroundASlash(EquationFractionKind kind)
    {
        Assert.AreEqual(Expect("<mrow><mi>a</mi><mo>/</mo><mi>b</mi></mrow>"), Inline(Fraction(kind)));
    }

    [TestMethod]
    public void Fraction_CompoundArgument_IsGroupedInAnMrow()
    {
        var fraction = new EquationFraction();
        Fill(fraction, fraction.Numerator, "a", "+", "b");
        Fill(fraction, fraction.Denominator, "c");

        Assert.AreEqual(Expect("<mfrac><mrow><mi>a</mi><mo>+</mo><mi>b</mi></mrow><mi>c</mi></mfrac>"), Inline(fraction));
    }

    [TestMethod]
    public void Fraction_ArgumentThatIsOneStructure_IsNotWrapped()
    {
        var outer = new EquationFraction();
        outer.Numerator.Add(Fraction(null, "a", "b"));
        outer.Denominator.Add(R("c"));

        Assert.AreEqual(Expect("<mfrac><mfrac><mi>a</mi><mi>b</mi></mfrac><mi>c</mi></mfrac>"), Inline(outer));
    }

    [TestMethod]
    public void Fraction_EmptyArgument_IsAnEmptyMrow()
    {
        var fraction = new EquationFraction();
        fraction.Numerator.Add(R("a"));

        Assert.AreEqual(Expect("<mfrac><mi>a</mi><mrow /></mfrac>"), Inline(fraction));
    }

    // ---- Radicals ----

    [TestMethod]
    public void Radical_WithoutDegree_IsMsqrt_WhetherHiddenOrEmpty()
    {
        var empty = new EquationRadical();
        empty.Base.Add(R("x"));
        var hidden = new EquationRadical { HideDegree = true };
        hidden.Base.Add(R("x"));
        hidden.Degree.Add(R("3"));

        Assert.AreEqual(Expect("<msqrt><mi>x</mi></msqrt>"), Inline(empty));
        Assert.AreEqual(Expect("<msqrt><mi>x</mi></msqrt>"), Inline(hidden));
    }

    [TestMethod]
    public void Radical_RadicandOfSeveralNodes_ArePlainChildrenOfMsqrt()
    {
        var radical = new EquationRadical { HideDegree = true };
        Fill(radical, radical.Base, "a", "b");

        Assert.AreEqual(Expect("<msqrt><mi>a</mi><mi>b</mi></msqrt>"), Inline(radical));
    }

    [TestMethod]
    public void Radical_WithDegree_IsMrootWithTheBaseFirst()
    {
        var radical = new EquationRadical();
        radical.Base.Add(R("x"));
        radical.Degree.Add(R("3"));

        Assert.AreEqual(Expect("<mroot><mi>x</mi><mn>3</mn></mroot>"), Inline(radical));
    }

    // ---- Scripts ----

    [TestMethod]
    public void Subscript_IsMsub()
    {
        var node = new EquationSubscript();
        node.Base.Add(R("x"));
        node.Subscript.Add(R("i"));

        Assert.AreEqual(Expect("<msub><mi>x</mi><mi>i</mi></msub>"), Inline(node));
    }

    [TestMethod]
    public void Superscript_IsMsup()
    {
        var node = new EquationSuperscript();
        node.Base.Add(R("x"));
        node.Superscript.Add(R("2"));

        Assert.AreEqual(Expect("<msup><mi>x</mi><mn>2</mn></msup>"), Inline(node));
    }

    [TestMethod]
    public void SubSuperscript_IsMsubsup()
    {
        var node = new EquationSubSuperscript();
        node.Base.Add(R("x"));
        node.Subscript.Add(R("i"));
        node.Superscript.Add(R("2"));

        Assert.AreEqual(Expect("<msubsup><mi>x</mi><mi>i</mi><mn>2</mn></msubsup>"), Inline(node));
    }

    [TestMethod]
    public void PreSubSuperscript_IsMmultiscriptsWithPrescripts()
    {
        var node = new EquationPreSubSuperscript();
        node.Base.Add(R("x"));
        node.Subscript.Add(R("a"));
        node.Superscript.Add(R("b"));

        Assert.AreEqual(Expect("<mmultiscripts><mi>x</mi><mprescripts /><mi>a</mi><mi>b</mi></mmultiscripts>"), Inline(node));
    }

    [TestMethod]
    public void ArgumentSize_IsCarriedAsScriptLevel()
    {
        var smaller = new EquationSuperscript();
        smaller.Base.Add(R("x"));
        smaller.Superscript.Add(R("2"));
        smaller.Superscript.ArgumentSize = -1;
        var larger = new EquationSuperscript();
        larger.Base.Add(R("x"));
        larger.Superscript.Add(R("2"));
        larger.Superscript.ArgumentSize = 2;

        Assert.AreEqual(Expect("<msup><mi>x</mi><mrow scriptlevel=\"+1\"><mn>2</mn></mrow></msup>"), Inline(smaller));
        Assert.AreEqual(Expect("<msup><mi>x</mi><mrow scriptlevel=\"-2\"><mn>2</mn></mrow></msup>"), Inline(larger));
    }

    // ---- N-ary operators ----

    private const string Sum = "\u2211";
    private const string Integral = "\u222B";

    [TestMethod]
    [DataRow(false, false, "munderover", "<mi>i</mi><mi>n</mi>")]
    [DataRow(true, false, "mover", "<mi>n</mi>")]
    [DataRow(false, true, "munder", "<mi>i</mi>")]
    public void Nary_UnderOver_UsesTheUnderOverElements(bool hideLower, bool hideUpper, string element, string limits)
    {
        EquationNary nary = Nary(Sum, hideLower, hideUpper);

        string expected = "<mrow><" + element + "><mo largeop=\"true\" movablelimits=\"false\">" + Sum + "</mo>" + limits + "</" + element
            + "><mrow><mi>a</mi></mrow></mrow>";
        Assert.AreEqual(Expect(expected), Inline(nary));
    }

    [TestMethod]
    [DataRow(false, false, "msubsup", "<mi>i</mi><mi>n</mi>")]
    [DataRow(false, true, "msub", "<mi>i</mi>")]
    [DataRow(true, false, "msup", "<mi>n</mi>")]
    public void Nary_SubSup_UsesTheScriptElements(bool hideLower, bool hideUpper, string element, string limits)
    {
        EquationNary nary = Nary(Integral, hideLower, hideUpper);

        string expected = "<mrow><" + element + "><mo largeop=\"true\" movablelimits=\"false\">" + Integral + "</mo>" + limits + "</" + element
            + "><mrow><mi>a</mi></mrow></mrow>";
        Assert.AreEqual(Expect(expected), Inline(nary));
    }

    [TestMethod]
    public void Nary_BothLimitsHidden_IsABareOperator()
    {
        EquationNary nary = Nary(Sum, hideLower: true, hideUpper: true);

        Assert.AreEqual(
            Expect("<mrow><mo largeop=\"true\" movablelimits=\"false\">" + Sum + "</mo><mrow><mi>a</mi></mrow></mrow>"),
            Inline(nary));
    }

    [TestMethod]
    public void Nary_ExplicitLimitLocation_OverridesTheOperatorDefault()
    {
        EquationNary integral = Nary(Integral, false, false, EquationLimitLocation.UnderOver);
        EquationNary sum = Nary(Sum, false, false, EquationLimitLocation.SubSuperscript);

        StringAssert.Contains(Inline(integral), "<munderover>");
        StringAssert.Contains(Inline(sum), "<msubsup>");
    }

    [TestMethod]
    public void Nary_Grow_MakesTheOperatorStretchy()
    {
        EquationNary nary = Nary(Integral, true, true);
        nary.Grow = true;

        StringAssert.Contains(Inline(nary), "<mo largeop=\"true\" movablelimits=\"false\" stretchy=\"true\">" + Integral + "</mo>");
    }

    [TestMethod]
    public void Nary_WithoutAGlyph_KeepsAnEmptyBaseForItsLimits()
    {
        EquationNary nary = Nary(string.Empty, false, true);

        Assert.AreEqual(Expect("<mrow><munder><mrow /><mi>i</mi></munder><mrow><mi>a</mi></mrow></mrow>"), Inline(nary));
    }

    // ---- Delimiters ----

    [TestMethod]
    public void Delimiter_Default_IsParenthesesThatGrowAndCenter()
    {
        var delimiter = new EquationDelimiter();
        delimiter.Arguments[0].Add(R("x"));

        Assert.AreEqual(Expect("<mrow>" + Fence("(") + "<mi>x</mi>" + Fence(")") + "</mrow>"), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_SeveralArguments_AreSeparated()
    {
        var delimiter = new EquationDelimiter();
        delimiter.Arguments[0].Add(R("a"));
        delimiter.AddArgument().Add(R("b"));
        delimiter.AddArgument().Add(R("c"));

        string separator = "<mo separator=\"true\" stretchy=\"true\" symmetric=\"true\">|</mo>";
        string expected = "<mrow>" + Fence("(") + "<mi>a</mi>" + separator + "<mi>b</mi>" + separator + "<mi>c</mi>" + Fence(")") + "</mrow>";
        Assert.AreEqual(Expect(expected), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_GrowAndShape_SetStretchyAndSymmetric()
    {
        var delimiter = new EquationDelimiter { BeginCharacter = "[", EndCharacter = "]", Grow = false, Shape = EquationDelimiterShape.Match };
        delimiter.Arguments[0].Add(R("x"));

        Assert.AreEqual(Expect("<mrow>" + Fence("[", stretchy: false, symmetric: false) + "<mi>x</mi>" + Fence("]", false, false) + "</mrow>"), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_EmptyCharacters_LeaveOutTheOperator()
    {
        var delimiter = new EquationDelimiter { BeginCharacter = string.Empty, SeparatorSign = string.Empty, EndCharacter = "|" };
        delimiter.Arguments[0].Add(R("a"));
        delimiter.AddArgument().Add(R("b"));

        Assert.AreEqual(Expect("<mrow><mi>a</mi><mi>b</mi>" + Fence("|") + "</mrow>"), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_SeveralArgumentsOfSeveralNodes_AreEachGrouped()
    {
        var delimiter = new EquationDelimiter { SeparatorSign = "," };
        Fill(delimiter, delimiter.Arguments[0], "a", "+", "b");
        delimiter.AddArgument().Add(R("c"));

        string separator = "<mo separator=\"true\" stretchy=\"true\" symmetric=\"true\">,</mo>";
        Assert.AreEqual(
            Expect("<mrow>" + Fence("(") + "<mrow><mi>a</mi><mo>+</mo><mi>b</mi></mrow>" + separator + "<mi>c</mi>" + Fence(")") + "</mrow>"),
            Inline(delimiter));
    }

    // ---- Accents, bars, group characters, limits ----

    [TestMethod]
    public void Accent_IsMoverWithTheSpacingForm()
    {
        var hat = new EquationAccent();
        hat.Base.Add(R("x"));
        var dot = new EquationAccent { Character = "\u0307" };
        dot.Base.Add(R("x"));

        Assert.AreEqual(Expect("<mover accent=\"true\"><mi>x</mi><mo>\u02C6</mo></mover>"), Inline(hat));
        Assert.AreEqual(Expect("<mover accent=\"true\"><mi>x</mi><mo>\u02D9</mo></mover>"), Inline(dot));
    }

    [TestMethod]
    public void Accent_UnderAccent_IsMunderWithAccentUnder()
    {
        var accent = new EquationAccent { Character = "\u0332" };
        accent.Base.Add(R("x"));

        Assert.AreEqual(Expect("<munder accentunder=\"true\"><mi>x</mi><mo>_</mo></munder>"), Inline(accent));
    }

    [TestMethod]
    public void Accent_WithoutACharacter_IsAGroup()
    {
        var accent = new EquationAccent { Character = string.Empty };
        accent.Base.Add(R("x"));

        Assert.AreEqual(Expect("<mrow><mi>x</mi></mrow>"), Inline(accent));
    }

    [TestMethod]
    public void Bar_BelowIsMunderWithALowLine_AboveIsMoverWithAnOverline()
    {
        var below = new EquationBar();
        below.Base.Add(R("x"));
        var above = new EquationBar { Position = EquationVerticalPosition.Top };
        above.Base.Add(R("x"));

        Assert.AreEqual(Expect("<munder><mi>x</mi><mo>_</mo></munder>"), Inline(below));
        Assert.AreEqual(Expect("<mover><mi>x</mi><mo>\u203E</mo></mover>"), Inline(above));
    }

    [TestMethod]
    public void GroupCharacter_IsAStretchyOperatorUnderOrOver()
    {
        var below = new EquationGroupCharacter();
        below.Base.Add(R("x"));
        var above = new EquationGroupCharacter { Character = "\u23DE", Position = EquationVerticalPosition.Top };
        above.Base.Add(R("x"));

        Assert.AreEqual(Expect("<munder><mi>x</mi><mo stretchy=\"true\">\u23DF</mo></munder>"), Inline(below));
        Assert.AreEqual(Expect("<mover><mi>x</mi><mo stretchy=\"true\">\u23DE</mo></mover>"), Inline(above));
    }

    [TestMethod]
    public void Limits_AreMunderAndMover()
    {
        var lower = new EquationLowerLimit();
        lower.Base.Add(R("f"));
        lower.Limit.Add(R("x"));
        var upper = new EquationUpperLimit();
        upper.Base.Add(R("f"));
        upper.Limit.Add(R("y"));

        Assert.AreEqual(Expect("<munder><mi>f</mi><mi>x</mi></munder>"), Inline(lower));
        Assert.AreEqual(Expect("<mover><mi>f</mi><mi>y</mi></mover>"), Inline(upper));
    }

    // ---- Matrices and equation arrays ----

    [TestMethod]
    public void Matrix_IsAnMtableAndNonCentredColumnsGetTextAlign()
    {
        var matrix = new EquationMatrix(2, 3);
        matrix.SetColumnAlignment(0, EquationHorizontalAlignment.Left);
        matrix.SetColumnAlignment(2, EquationHorizontalAlignment.Right);
        string[] names = ["a", "b", "c", "d", "e", "f"];
        for (int i = 0; i < names.Length; i++)
        {
            matrix[i / 3, i % 3].Add(R(names[i]));
        }

        matrix[1, 1].Clear();
        string left = "<mtd style=\"text-align:left\">";
        string right = "<mtd style=\"text-align:right\">";
        string expected = "<mtable>"
            + "<mtr>" + left + "<mi>a</mi></mtd><mtd><mi>b</mi></mtd>" + right + "<mi>c</mi></mtd></mtr>"
            + "<mtr>" + left + "<mi>d</mi></mtd><mtd />" + right + "<mi>f</mi></mtd></mtr>"
            + "</mtable>";
        Assert.AreEqual(Expect(expected), Inline(matrix));
    }

    [TestMethod]
    public void Matrix_CellOfSeveralNodes_ArePlainChildrenOfMtd()
    {
        var matrix = new EquationMatrix(1, 1);
        matrix[0, 0].Add(R("a"));
        matrix[0, 0].Add(R("b"));

        Assert.AreEqual(Expect("<mtable><mtr><mtd><mi>a</mi><mi>b</mi></mtd></mtr></mtable>"), Inline(matrix));
    }

    [TestMethod]
    public void EquationArray_SplitsRowsAtTheAlignmentPoint()
    {
        var array = new EquationRows();
        EquationArgument first = array.Rows[0];
        first.Add(R("a"));
        EquationRun equals = R("=");
        equals.Properties.IsAlignmentPoint = true;
        first.Add(equals);
        first.Add(R("b"));
        EquationArgument second = array.InsertRow(1);
        second.Add(R("c"));
        EquationRun equalsAgain = R("=");
        equalsAgain.Properties.IsAlignmentPoint = true;
        second.Add(equalsAgain);
        second.Add(R("d"));

        string rightCell = "<mtd style=\"text-align:right;padding-right:0\">";
        string leftCell = "<mtd style=\"text-align:left;padding-left:0\">";
        string expected = "<mtable>"
            + "<mtr>" + rightCell + "<mi>a</mi></mtd>" + leftCell + "<mo>=</mo><mi>b</mi></mtd></mtr>"
            + "<mtr>" + rightCell + "<mi>c</mi></mtd>" + leftCell + "<mo>=</mo><mi>d</mi></mtd></mtr>"
            + "</mtable>";
        Assert.AreEqual(Expect(expected), Inline(array));
    }

    [TestMethod]
    public void EquationArray_RowWithoutAPoint_SpansTheColumns_AndMoreThanOnePointAlternates()
    {
        var array = new EquationRows();
        EquationArgument first = array.Rows[0];
        first.Add(R("a"));
        EquationRun one = R("=");
        one.Properties.IsAlignmentPoint = true;
        first.Add(one);
        first.Add(R("b"));
        EquationRun two = R("+");
        two.Properties.IsAlignmentPoint = true;
        first.Add(two);
        first.Add(R("c"));
        array.InsertRow(1).Add(R("z"));

        string right = "<mtd style=\"text-align:right;padding-right:0\">";
        string left = "<mtd style=\"text-align:left;padding-left:0\">";
        string expected = "<mtable>"
            + "<mtr>" + right + "<mi>a</mi></mtd>" + left + "<mo>=</mo><mi>b</mi></mtd>" + right + "<mo>+</mo><mi>c</mi></mtd></mtr>"
            + "<mtr><mtd columnspan=\"3\"><mi>z</mi></mtd></mtr>"
            + "</mtable>";
        Assert.AreEqual(Expect(expected), Inline(array));
    }

    [TestMethod]
    public void EquationArray_WithoutAlignmentPoints_IsOneColumnOfRows()
    {
        var array = new EquationRows();
        array.Rows[0].Add(R("a"));
        array.InsertRow(1).Add(R("b"));

        Assert.AreEqual(Expect("<mtable><mtr><mtd><mi>a</mi></mtd></mtr><mtr><mtd><mi>b</mi></mtd></mtr></mtable>"), Inline(array));
    }

    [TestMethod]
    public void EquationArray_PointAtTheStartOfARow_LeavesTheLeftCellEmpty()
    {
        var array = new EquationRows();
        EquationRun point = R("=");
        point.Properties.IsAlignmentPoint = true;
        array.Rows[0].Add(point);
        array.Rows[0].Add(R("b"));

        string expected = "<mtable><mtr><mtd style=\"text-align:right;padding-right:0\" /><mtd style=\"text-align:left;padding-left:0\">"
            + "<mo>=</mo><mi>b</mi></mtd></mtr></mtable>";
        Assert.AreEqual(Expect(expected), Inline(array));
    }

    // ---- Function, box, border box, phantom ----

    [TestMethod]
    public void Function_IsNameApplyFunctionArgument()
    {
        var function = new EquationFunction();
        function.Name.Add(R("f"));
        function.Base.Add(R("x"));

        Assert.AreEqual(Expect("<mrow><mi>f</mi><mo>\u2061</mo><mi>x</mi></mrow>"), Inline(function));
    }

    [TestMethod]
    public void Box_IsAnMrowOfItsNodes()
    {
        var box = new EquationBox();
        Fill(box, box.Base, "a", "b");

        Assert.AreEqual(Expect("<mrow><mi>a</mi><mi>b</mi></mrow>"), Inline(box));
    }

    [TestMethod]
    public void BorderBox_AllSides_IsOneBorder()
    {
        Assert.AreEqual(Expect("<mrow style=\"border:0.05em solid\"><mi>x</mi></mrow>"), Inline(Border(static _ => { })));
    }

    [TestMethod]
    public void BorderBox_PartialBorder_ListsTheVisibleSides()
    {
        EquationBorderBox box = Border(static b =>
        {
            b.HideTop = true;
            b.HideRight = true;
        });

        Assert.AreEqual(
            Expect("<mrow style=\"border-bottom:0.05em solid;border-left:0.05em solid\"><mi>x</mi></mrow>"),
            Inline(box));
    }

    [TestMethod]
    public void BorderBox_Strikes_AreBackgroundLayers()
    {
        EquationBorderBox box = Border(static b =>
        {
            b.HideTop = true;
            b.HideBottom = true;
            b.HideLeft = true;
            b.HideRight = true;
            b.StrikeHorizontal = true;
            b.StrikeVertical = true;
            b.StrikeBottomLeftToTopRight = true;
            b.StrikeTopLeftToBottomRight = true;
        });

        string diagonal = ",currentcolor calc(50% - 0.025em),currentcolor calc(50% + 0.025em),transparent calc(50% + 0.025em))";
        string expected = "<mrow style=\"background:"
            + "linear-gradient(currentcolor,currentcolor) center/100% 0.05em no-repeat,"
            + "linear-gradient(currentcolor,currentcolor) center/0.05em 100% no-repeat,"
            + "linear-gradient(to bottom right,transparent calc(50% - 0.025em)" + diagonal + ","
            + "linear-gradient(to top right,transparent calc(50% - 0.025em)" + diagonal
            + "\"><mi>x</mi></mrow>";
        Assert.AreEqual(Expect(expected), Inline(box));
    }

    [TestMethod]
    public void BorderBox_WithNothingVisible_IsAPlainMrow()
    {
        EquationBorderBox box = Border(static b =>
        {
            b.HideTop = true;
            b.HideBottom = true;
            b.HideLeft = true;
            b.HideRight = true;
        });

        Assert.AreEqual(Expect("<mrow><mi>x</mi></mrow>"), Inline(box));
    }

    [TestMethod]
    public void Phantom_Hidden_IsMphantom()
    {
        Assert.AreEqual(Expect("<mphantom><mi>x</mi></mphantom>"), Inline(Phantom(static p => p.Show = false)));
    }

    [TestMethod]
    public void Phantom_Shown_IsAGroup()
    {
        Assert.AreEqual(Expect("<mrow><mi>x</mi></mrow>"), Inline(Phantom(static _ => { })));
    }

    [TestMethod]
    public void Phantom_ZeroSizes_AreMpadded()
    {
        EquationPhantom smashed = Phantom(static p =>
        {
            p.ZeroWidth = true;
            p.ZeroAscent = true;
            p.ZeroDescent = true;
        });
        EquationPhantom invisible = Phantom(static p =>
        {
            p.Show = false;
            p.ZeroAscent = true;
            p.ZeroDescent = true;
        });

        Assert.AreEqual(Expect("<mpadded width=\"0\" height=\"0\" depth=\"0\"><mi>x</mi></mpadded>"), Inline(smashed));
        Assert.AreEqual(Expect("<mpadded height=\"0\" depth=\"0\"><mphantom><mi>x</mi></mphantom></mpadded>"), Inline(invisible));
    }

    // ---- Text, preserved nodes, determinism ----

    [TestMethod]
    public void Text_IsEscaped()
    {
        // "<" and ">" are relations (math class R, mo); "&" is class N, so it is an mi (chapter 19 section 6.5.2).
        Assert.AreEqual(Expect("<mo>&lt;</mo><mi>&amp;</mi><mo>&gt;</mo>"), Inline(R("<"), R("&"), R(">")));
    }

    [TestMethod]
    public void Clean_RemovesCharactersThatXmlCannotCarry()
    {
        string dirty = "a\u0001b\uFFFEc\uD800d\uDC00e\U0001D400f\t";

        Assert.AreEqual("abcde\U0001D400f\t", MathMLWriter.Clean(dirty));
        Assert.AreSame("clean", MathMLWriter.Clean("clean"));
    }

    [TestMethod]
    public void PreservedNode_IsLeftOutWithOneWarning()
    {
        var warnings = new List<MathMLWarning>();
        EquationZone zone = Zone(
            R("a"),
            new PreservedMathNode(MathStructureFixtures.Payload("one")),
            R("b"),
            new PreservedMathNode(MathStructureFixtures.Payload("two")));

        string xml = MathMLWriter.Write(zone, warnings);

        Assert.AreEqual(Expect("<mi>a</mi><mi>b</mi>"), xml);
        Assert.AreEqual(1, warnings.Count);
        Assert.AreEqual("PS1909", warnings[0].Code);
        StringAssert.StartsWith(warnings[0].Message, "2 preserved");
    }

    [TestMethod]
    public void PreservedNode_NextToOneNode_DoesNotForceAnMrow()
    {
        var fraction = new EquationFraction();
        fraction.Numerator.Add(R("a"));
        fraction.Numerator.Add(new PreservedMathNode(MathStructureFixtures.Payload("one")));
        fraction.Denominator.Add(R("b"));

        Assert.AreEqual(Expect("<mfrac><mi>a</mi><mi>b</mi></mfrac>"), Inline(fraction));
    }

    [TestMethod]
    public void Output_IsDeterministic_AndTheSameInEveryCulture()
    {
        EquationZone zone = BigEquation();
        string baseline = MathMLWriter.Write(zone);
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // The test runtime may be in invariant-globalization mode, so a culture is made up: odd signs and digits.
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NegativeSign = "~";
            odd.NumberFormat.PositiveSign = "#";
            CultureInfo.CurrentCulture = odd;
            Assert.AreEqual(baseline, MathMLWriter.Write(zone));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        Assert.AreEqual(baseline, MathMLWriter.Write(zone.Clone()));
    }

    [TestMethod]
    public void Output_IsWellFormed_AndUsesOnlyMathMLCoreElements()
    {
        var document = XDocument.Parse(MathMLWriter.Write(BigEquation()));

        XNamespace ns = Ns;
        Assert.AreEqual(ns + "math", document.Root!.Name);
        foreach (XElement element in document.Descendants())
        {
            Assert.AreEqual(ns, element.Name.Namespace, element.Name.LocalName);
            CollectionAssert.Contains(s_coreElements, element.Name.LocalName);
        }

        Assert.AreEqual("inline", (string?)document.Root.Attribute("display"));
    }

    [TestMethod]
    public void WriteToAnXmlWriter_EmbedsTheMathElement()
    {
        var builder = new System.Text.StringBuilder();
        using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            xml.WriteStartElement("p");
            MathMLWriter.Write(Zone(R("x")), xml);
            xml.WriteEndElement();
        }

        Assert.AreEqual("<p><math xmlns=\"" + Ns + "\" display=\"inline\"><mi>x</mi></math></p>", builder.ToString());
    }

    // ---- Depth ----

    [TestMethod]
    public void DeepTree_IsWrittenWithoutRecursion()
    {
        const int Depth = 20_000;

        // Built from the inside out, so that each attachment looks at one ancestor only.
        var root = new EquationSuperscript();
        root.Base.Add(R("x"));
        root.Superscript.Add(R("1"));
        for (int i = 1; i < Depth; i++)
        {
            var outer = new EquationSuperscript();
            outer.Base.Add(R("x"));
            AttachUnchecked(outer.Superscript, root);
            root = outer;
        }
        var zone = new EquationZone();
        FieldInfo nodes = typeof(EquationZone).GetField("_nodes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((MathNodeList)nodes.GetValue(zone)!).AttachLast(root);

        string? xml = null;
        Exception? failure = null;

        // A small stack proves the walk does not recurse: a recursive writer needs several hundred bytes per level.
        var thread = new Thread(
            () =>
            {
                try
                {
                    xml = MathMLWriter.Write(zone);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            },
            maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();

        Assert.IsNull(failure, failure?.ToString());
        Assert.IsNotNull(xml);
        int opened = 0;
        int deepest = 0;
        int depth = 0;
        using var reader = XmlReader.Create(new StringReader(xml));
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "msup")
            {
                opened++;
            }

            if (reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement)
            {
                depth++;
                deepest = Math.Max(deepest, depth);
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                depth--;
            }
        }

        Assert.AreEqual(Depth, opened);
        Assert.AreEqual(Depth + 2, deepest, "math, then one msup per level, and the innermost mn.");
        Assert.AreEqual(0, depth);
    }

    [TestMethod]
    public void DeepTreeAtTheModelLimit_IsWritten()
    {
        // The model refuses more than 64 levels: a chain of fractions at that limit through the public API.
        var root = new EquationFraction();
        root.Denominator.Add(R("d"));
        EquationFraction current = root;
        for (int level = 2; level <= 64; level++)
        {
            var next = new EquationFraction();
            next.Denominator.Add(R("d"));
            current.Numerator.Add(next);
            current = next;
        }

        current.Numerator.Add(R("n"));
        var tooDeep = new EquationFraction();
        Assert.ThrowsExactly<InvalidOperationException>(() => current.Numerator.Add(tooDeep));

        string xml = Inline(root);

        Assert.AreEqual(64, CountOf(xml, "<mfrac>"));
        Assert.AreEqual(64, CountOf(xml, "</mfrac>"));
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static EquationZone BigEquation()
    {
        EquationFraction fraction = Fraction(EquationFractionKind.NoBar);
        var radical = new EquationRadical();
        radical.Base.Add(R("x"));
        radical.Degree.Add(R("3"));
        var delimiter = new EquationDelimiter { SeparatorSign = "," };
        delimiter.Arguments[0].Add(radical);
        delimiter.AddArgument().Add(Nary(Sum, false, false));
        var matrix = new EquationMatrix(2, 2);
        matrix.SetColumnAlignment(1, EquationHorizontalAlignment.Right);
        matrix[0, 0].Add(R("a"));
        matrix[1, 1].Add(R("d"));
        var array = new EquationRows();
        array.Rows[0].Add(R("p"));
        EquationRun point = R("=");
        point.Properties.IsAlignmentPoint = true;
        array.Rows[0].Add(point);
        array.Rows[0].Add(R("q"));
        var accent = new EquationAccent();
        accent.Base.Add(R("v"));
        var function = new EquationFunction();
        function.Name.Add(R("f"));
        function.Base.Add(accent);
        var script = new EquationPreSubSuperscript();
        script.Base.Add(R("y"));
        script.Superscript.Add(R("2"));
        var group = new EquationGroupCharacter();
        group.Base.Add(Border(static b => b.StrikeHorizontal = true));
        var limit = new EquationUpperLimit();
        limit.Base.Add(R("t"));
        limit.Limit.Add(Phantom(static p => p.ZeroWidth = true));
        var bar = new EquationBar { Position = EquationVerticalPosition.Top };
        bar.Base.Add(new EquationBox());
        bar.Base.ArgumentSize = -1;
        return Zone(fraction, delimiter, matrix, array, function, script, group, limit, bar);
    }
}
