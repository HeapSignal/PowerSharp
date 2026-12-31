// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.UnicodeMath;

/// <summary>Golden strings of the UnicodeMath writer for every structure (T19.11.01, FR-MTH-160, chapter 19 section 6.5.3, UTN #28).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-160")]
public sealed class UnicodeMathWriterTests
{
    private const string Apply = "\u2061";
    private const string Naryand = "\u2592";
    private const string Open = "\u3016";
    private const string Close = "\u3017";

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

    private static EquationArgument Fill(EquationArgument argument, params EquationNode[] nodes)
    {
        foreach (EquationNode node in nodes)
        {
            argument.Add(node);
        }

        return argument;
    }

    private static string W(params EquationNode[] nodes)
    {
        return UnicodeMathWriter.Write(Zone(nodes));
    }

    private static EquationFraction Frac(EquationNode[] numerator, EquationNode[] denominator, EquationFractionKind? kind = null)
    {
        var fraction = new EquationFraction { Kind = kind };
        Fill(fraction.Numerator, numerator);
        Fill(fraction.Denominator, denominator);
        return fraction;
    }

    private static EquationNode[] T(string text)
    {
        return [R(text)];
    }

    private static EquationSuperscript Sup(EquationNode[] @base, EquationNode[] script)
    {
        var node = new EquationSuperscript();
        Fill(node.Base, @base);
        Fill(node.Superscript, script);
        return node;
    }

    private static EquationSubscript Sub(EquationNode[] @base, EquationNode[] script)
    {
        var node = new EquationSubscript();
        Fill(node.Base, @base);
        Fill(node.Subscript, script);
        return node;
    }

    private static EquationDelimiter Paren(params EquationNode[] content)
    {
        var delimiter = new EquationDelimiter();
        Fill(delimiter.Arguments[0], content);
        return delimiter;
    }

    private static EquationNary Nary(string op, EquationNode[]? lower, EquationNode[]? upper, EquationNode[] body)
    {
        var nary = new EquationNary { Operator = op };
        if (lower is null)
        {
            nary.HideSubscript = true;
        }
        else
        {
            Fill(nary.Subscript, lower);
        }

        if (upper is null)
        {
            nary.HideSuperscript = true;
        }
        else
        {
            Fill(nary.Superscript, upper);
        }

        Fill(nary.Base, body);
        return nary;
    }

    private static string Sm(int codePoint)
    {
        return char.ConvertFromUtf32(codePoint);
    }

    private static EquationRun Styled(string text, MathStyle? style, EquationScript? script = null)
    {
        var run = new EquationRun(text);
        run.Properties.Style = style;
        run.Properties.Script = script;
        return run;
    }

    // ---- Runs ----

    [TestMethod]
    public void Run_IsWrittenAsItsText()
    {
        Assert.AreEqual("a+b", W(R("a+b")));
        Assert.AreEqual(string.Empty, W());
        Assert.AreEqual(string.Empty, W(R(string.Empty)));
    }

    [TestMethod]
    public void Run_CharactersWithARole_AreEscapedWithTheLiteralOperator()
    {
        Assert.AreEqual("a\\/b", W(R("a/b")));
        Assert.AreEqual("f\\(x\\)", W(R("f(x)")));
        Assert.AreEqual("\\[a\\]\\{b\\}", W(R("[a]{b}")));
        Assert.AreEqual("a\\|b", W(R("a|b")));
        Assert.AreEqual("x\\_1\\^2", W(R("x_1^2")));
        Assert.AreEqual("a\\&b\\@c\\#d", W(R("a&b@c#d")));
        Assert.AreEqual("\\\\", W(R("\\")));
        Assert.AreEqual("\\\"", W(R("\"")));
        Assert.AreEqual("\\\u2211", W(R("\u2211")));
        Assert.AreEqual("\\\u221A", W(R("\u221A")));
        Assert.AreEqual("\\\u27E8", W(R("\u27E8")));
        Assert.AreEqual("a\\\u00A6b", W(R("a\u00A6b")));
    }

    [TestMethod]
    public void NormalText_IsQuoted()
    {
        EquationRun run = R("rate");
        run.Properties.NormalText = true;
        Assert.AreEqual("\"rate\"", W(run));

        EquationRun quoted = R("say \"hi\"");
        quoted.Properties.NormalText = true;
        Assert.AreEqual("\"say \\\"hi\\\"\"", W(quoted));
    }

    [TestMethod]
    public void NormalText_IsAnOperandOfAFraction()
    {
        EquationRun distance = R("distance");
        distance.Properties.NormalText = true;
        EquationRun time = R("time");
        time.Properties.NormalText = true;
        Assert.AreEqual("\"distance\"/\"time\"", W(Frac([distance], [time])));
    }

    [TestMethod]
    public void StyledLetters_AreMathematicalAlphanumerics()
    {
        Assert.AreEqual(Sm(0x1D41A) + Sm(0x1D41B), W(Styled("ab", MathStyle.Bold)));
        Assert.AreEqual(Sm(0x1D7CF), W(Styled("1", MathStyle.Bold)));
        Assert.AreEqual(Sm(0x1D44E), W(Styled("a", MathStyle.Italic)));
        Assert.AreEqual("\u210E", W(Styled("h", MathStyle.Italic)));
        Assert.AreEqual(Sm(0x1D482), W(Styled("a", MathStyle.BoldItalic)));
        Assert.AreEqual("\u211D", W(Styled("R", null, EquationScript.DoubleStruck)));
        Assert.AreEqual(Sm(0x1D538) + Sm(0x1D7D9), W(Styled("A1", null, EquationScript.DoubleStruck)));
        Assert.AreEqual("\u212C", W(Styled("B", MathStyle.Plain, EquationScript.Script)));
        Assert.AreEqual("\u212F", W(Styled("e", MathStyle.Plain, EquationScript.Script)));
        Assert.AreEqual(Sm(0x1D4D0), W(Styled("A", MathStyle.Bold, EquationScript.Script)));
        Assert.AreEqual("\u212D", W(Styled("C", MathStyle.Plain, EquationScript.Fraktur)));
        Assert.AreEqual(Sm(0x1D56E), W(Styled("C", MathStyle.Bold, EquationScript.Fraktur)));
        Assert.AreEqual(Sm(0x1D5A0), W(Styled("A", MathStyle.Plain, EquationScript.SansSerif)));
        Assert.AreEqual(Sm(0x1D5D4) + Sm(0x1D7EC), W(Styled("A0", MathStyle.Bold, EquationScript.SansSerif)));
        Assert.AreEqual(Sm(0x1D608), W(Styled("A", MathStyle.Italic, EquationScript.SansSerif)));
        Assert.AreEqual(Sm(0x1D63C), W(Styled("A", MathStyle.BoldItalic, EquationScript.SansSerif)));
        Assert.AreEqual(Sm(0x1D670) + Sm(0x1D7F6), W(Styled("A0", null, EquationScript.Monospace)));
    }

    [TestMethod]
    public void PlainRomanLetters_StayAscii_AndBoldGreekIsMapped()
    {
        Assert.AreEqual("sin", W(Styled("sin", MathStyle.Plain)));
        Assert.AreEqual("sin", W(R("sin")));
        Assert.AreEqual(Sm(0x1D6C2) + Sm(0x1D41A), W(Styled("\u03B1a", MathStyle.Bold)));
        Assert.AreEqual(Sm(0x1D41A), W(R(Sm(0x1D41A))));
    }

    // ---- Fractions ----

    [TestMethod]
    public void Fraction_WithSimpleOperands_IsWrittenBare()
    {
        Assert.AreEqual("a/b", W(Frac(T("a"), T("b"))));
        Assert.AreEqual("abc/d", W(Frac(T("abc"), T("d"))));
        Assert.AreEqual("3.14/x", W(Frac(T("3.14"), T("x"))));
        Assert.AreEqual("1/3", W(Frac(T("1"), T("3"))));
    }

    [TestMethod]
    public void Fraction_WithCompoundOperands_ParenthesizesThem()
    {
        Assert.AreEqual("(a+c)/d", W(Frac(T("a+c"), T("d"))));
        Assert.AreEqual("a/(b+c)", W(Frac(T("a"), T("b+c"))));
        Assert.AreEqual("(a.b)/x", W(Frac(T("a.b"), T("x"))));
        Assert.AreEqual("a/()", W(Frac(T("a"), [])));
    }

    [TestMethod]
    public void Fraction_WithADelimiterOperand_KeepsItsParenthesesWithASecondPair()
    {
        Assert.AreEqual("((a+c))/d", W(Frac([Paren(R("a+c"))], T("d"))));
    }

    [TestMethod]
    public void Fraction_WithNestedFractionsAndScripts()
    {
        Assert.AreEqual("a/(b/c)", W(Frac(T("a"), [Frac(T("b"), T("c"))])));
        Assert.AreEqual("(a/b)/c", W(Frac([Frac(T("a"), T("b"))], T("c"))));
        Assert.AreEqual("x^2/y", W(Frac([Sup(T("x"), T("2"))], T("y"))));
    }

    [TestMethod]
    public void Fraction_Kinds_UseTheirOperators()
    {
        Assert.AreEqual("n\u00A6k", W(Frac(T("n"), T("k"), EquationFractionKind.NoBar)));
        Assert.AreEqual("a\u2044b", W(Frac(T("a"), T("b"), EquationFractionKind.Skewed)));
        Assert.AreEqual("(a+b)\u2044c", W(Frac(T("a+b"), T("c"), EquationFractionKind.Skewed)));
        Assert.AreEqual("a\u2215b", W(Frac(T("a"), T("b"), EquationFractionKind.Linear)));
        Assert.AreEqual("a/b", W(Frac(T("a"), T("b"), EquationFractionKind.Bar)));
    }

    [TestMethod]
    public void LinearFraction_KeepsTheParenthesesOfItsOperands()
    {
        Assert.AreEqual(Open + "a+b" + Close + "\u2215c", W(Frac(T("a+b"), T("c"), EquationFractionKind.Linear)));
        Assert.AreEqual("(a+b)\u2215c", W(Frac([Paren(R("a+b"))], T("c"), EquationFractionKind.Linear)));
        Assert.AreEqual("a\u2215" + Open + Close, W(Frac(T("a"), [], EquationFractionKind.Linear)));
    }

    // ---- Spacing between siblings ----

    [TestMethod]
    public void OperandBeforeOrAfterAFraction_IsSeparatedBySpace()
    {
        Assert.AreEqual("x a/b", W(R("x"), Frac(T("a"), T("b"))));
        Assert.AreEqual("a/b c", W(Frac(T("a"), T("b")), R("c")));
        Assert.AreEqual("a/b+c", W(Frac(T("a"), T("b")), R("+c")));
        Assert.AreEqual("x+a/b", W(R("x+"), Frac(T("a"), T("b"))));
        Assert.AreEqual("(a) b/c", W(Paren(R("a")), Frac(T("b"), T("c"))));
        Assert.AreEqual("a/b (c)", W(Frac(T("a"), T("b")), Paren(R("c"))));
    }

    [TestMethod]
    public void ScriptBase_JoinsAPrecedingAsciiWord_OnlyWithASpace()
    {
        Assert.AreEqual("a b^2", W(R("a"), Sup(T("b"), T("2"))));
        Assert.AreEqual("2 x^2", W(R("2"), Sup(T("x"), T("2"))));
        Assert.AreEqual("8\u03C0^2", W(R("8"), Sup(T("\u03C0"), T("2"))));
        Assert.AreEqual("x^2 y", W(Sup(T("x"), T("2")), R("y")));
        Assert.AreEqual("x^2+y", W(Sup(T("x"), T("2")), R("+y")));
        Assert.AreEqual("a(x)^2", W(R("a"), Sup([Paren(R("x"))], T("2"))));
    }

    [TestMethod]
    public void AdjacentRuns_AreJoinedWithoutSpace()
    {
        Assert.AreEqual("ab", W(R("a"), R("b")));
        Assert.AreEqual("2x", W(R("2"), R("x")));
    }

    // ---- Scripts ----

    [TestMethod]
    public void Scripts_WithSimpleOperands()
    {
        Assert.AreEqual("a_i", W(Sub(T("a"), T("i"))));
        Assert.AreEqual("x^2", W(Sup(T("x"), T("2"))));
        var both = new EquationSubSuperscript();
        Fill(both.Base, R("x"));
        Fill(both.Subscript, R("i"));
        Fill(both.Superscript, R("2"));
        Assert.AreEqual("x_i^2", W(both));
        Assert.AreEqual("x_ij", W(Sub(T("x"), T("ij"))));
    }

    [TestMethod]
    public void Scripts_WithCompoundOperands_AreParenthesized()
    {
        Assert.AreEqual("a^(n-1)", W(Sup(T("a"), T("n-1"))));
        Assert.AreEqual("a^(b^c)", W(Sup(T("a"), [Sup(T("b"), T("c"))])));
        Assert.AreEqual("x^(1/2)", W(Sup(T("x"), [Frac(T("1"), T("2"))])));
        Assert.AreEqual("x^()", W(Sup(T("x"), [])));
    }

    [TestMethod]
    public void ScriptBase_IsGroupedUnlessItIsOneToken()
    {
        Assert.AreEqual(Open + "xy" + Close + "^2", W(Sup(T("xy"), T("2"))));
        Assert.AreEqual("(a+b)^2", W(Sup([Paren(R("a+b"))], T("2"))));
        Assert.AreEqual("12^2", W(Sup(T("12"), T("2"))));
        Assert.AreEqual("sin^2", W(Sup(T("sin"), T("2"))));
        Assert.AreEqual("a\u0302^2", W(Sup(T("a\u0302"), T("2"))));
        Assert.AreEqual(Open + "a_i" + Close + "^2", W(Sup([Sub(T("a"), T("i"))], T("2"))));
        Assert.AreEqual(Open + Close + "^2", W(Sup([], T("2"))));
    }

    [TestMethod]
    public void Primes_FollowTheirBase()
    {
        Assert.AreEqual("f\u2032", W(Sup(T("f"), T("\u2032"))));
        Assert.AreEqual("f\u2033", W(Sup(T("f"), T("\u2033"))));
        Assert.AreEqual("f\u2032x", W(Sup(T("f"), T("\u2032")), R("x")));
    }

    [TestMethod]
    public void SubSuperscript_WithAnEmptyScript_KeepsThePlaceholder()
    {
        var both = new EquationSubSuperscript();
        Fill(both.Base, R("x"));
        Fill(both.Superscript, R("2"));
        Assert.AreEqual("x_()^2", W(both));
    }

    [TestMethod]
    public void PreScripts_UseTheParenthesizedForm()
    {
        var node = new EquationPreSubSuperscript();
        Fill(node.Base, R("a"));
        Fill(node.Subscript, R("c"));
        Fill(node.Superscript, R("b"));
        Assert.AreEqual("(_c^b)a", W(node));

        var hyper = new EquationPreSubSuperscript();
        Fill(hyper.Base, R("F"));
        Fill(hyper.Subscript, R("1"));
        Assert.AreEqual("(_1^)F", W(hyper));
        Assert.AreEqual("x (_1^)F", W(R("x"), hyper.Clone()));

        var wide = new EquationPreSubSuperscript();
        Fill(wide.Base, R("ab"));
        Fill(wide.Subscript, R("i+1"));
        Assert.AreEqual("(_(i+1)^)" + Open + "ab" + Close, W(wide));
    }

    // ---- N-ary operators ----

    [TestMethod]
    public void Nary_WritesLimitsAndTheNaryandOperator()
    {
        Assert.AreEqual("\u2211_(k=0)^n" + Naryand + "a^k", W(Nary("\u2211", T("k=0"), T("n"), [Sup(T("a"), T("k"))])));
        Assert.AreEqual("\u222B_0^a" + Naryand + "x", W(Nary("\u222B", T("0"), T("a"), T("x"))));
        Assert.AreEqual("\u222B_0^a" + Naryand + "x\u2146x", W(Nary("\u222B", T("0"), T("a"), T("x\u2146x"))));
        Assert.AreEqual("\u220F_i" + Naryand + "x", W(Nary("\u220F", T("i"), null, T("x"))));
    }

    [TestMethod]
    public void Nary_LeavesOutHiddenAndEmptyLimits()
    {
        Assert.AreEqual("\u2211^n" + Naryand + "x", W(Nary("\u2211", null, T("n"), T("x"))));
        Assert.AreEqual("\u2211" + Naryand + "x", W(Nary("\u2211", null, null, T("x"))));
        var shownButEmpty = new EquationNary { Operator = "\u2211" };
        Fill(shownButEmpty.Base, R("x"));
        Assert.AreEqual("\u2211" + Naryand + "x", W(shownButEmpty));
    }

    [TestMethod]
    public void Nary_WithANonDefaultLimitLocation_WritesTheLocationDigit()
    {
        EquationNary integral = Nary("\u222B", T("0"), T("a"), T("x"));
        integral.LimitLocation = EquationLimitLocation.UnderOver;
        Assert.AreEqual("\u222B1_0^a" + Naryand + "x", W(integral));

        EquationNary sum = Nary("\u2211", T("k=0"), T("n"), T("x"));
        sum.LimitLocation = EquationLimitLocation.SubSuperscript;
        Assert.AreEqual("\u22112_(k=0)^n" + Naryand + "x", W(sum));

        EquationNary sameAsDefault = Nary("\u2211", T("k"), T("n"), T("x"));
        sameAsDefault.LimitLocation = EquationLimitLocation.UnderOver;
        Assert.AreEqual("\u2211_k^n" + Naryand + "x", W(sameAsDefault));
    }

    [TestMethod]
    public void Nary_Body_IsGroupedUnlessItIsOneOperand()
    {
        Assert.AreEqual("\u2211_(k=0)^n" + Naryand + Open + "x+1" + Close, W(Nary("\u2211", T("k=0"), T("n"), T("x+1"))));
        Assert.AreEqual("\u2211_(k=0)^n" + Naryand + "(x+1)", W(Nary("\u2211", T("k=0"), T("n"), [Paren(R("x+1"))])));
        Assert.AreEqual("\u2211" + Naryand + Open + Close, W(Nary("\u2211", null, null, [])));
        Assert.AreEqual("\u222B" + Naryand + Open + "a/b" + Close, W(Nary("\u222B", null, null, [Frac(T("a"), T("b"))])));
    }

    [TestMethod]
    public void Nary_FollowedByARun_IsSeparatedBySpace()
    {
        Assert.AreEqual("\u2211" + Naryand + "x y", W(Nary("\u2211", null, null, T("x")), R("y")));
    }

    // ---- Radicals ----

    [TestMethod]
    public void Radical_WithoutADegree_IsASquareRoot()
    {
        EquationRadical simple = Radical(null, T("x"));
        Assert.AreEqual("\u221Ax", W(simple));
        Assert.AreEqual("\u221A(a+b)", W(Radical(null, T("a+b"))));
        Assert.AreEqual("\u221A()", W(Radical(null, [])));

        EquationRadical hidden = Radical(T("n"), T("x"));
        hidden.HideDegree = true;
        Assert.AreEqual("\u221Ax", W(hidden));
    }

    [TestMethod]
    public void Radical_WithADegree_UsesTheRootCharactersOrTheGeneralForm()
    {
        Assert.AreEqual("\u221Bx", W(Radical(T("3"), T("x"))));
        Assert.AreEqual("\u221C(a+b)", W(Radical(T("4"), T("a+b"))));
        Assert.AreEqual("\u221A(n&a+b)", W(Radical(T("n"), T("a+b"))));
        Assert.AreEqual("\u221A(n+1&x)", W(Radical(T("n+1"), T("x"))));
        Assert.AreEqual("\u221A(2&x)", W(Radical(T("2"), T("x"))));
    }

    private static EquationRadical Radical(EquationNode[]? degree, EquationNode[] radicand)
    {
        var radical = new EquationRadical();
        if (degree is not null)
        {
            Fill(radical.Degree, degree);
        }

        Fill(radical.Base, radicand);
        return radical;
    }

    // ---- Delimiters ----

    [TestMethod]
    public void Delimiter_WithDefaults_IsWrittenWithParentheses()
    {
        Assert.AreEqual("(a+b)", W(Paren(R("a+b"))));
        Assert.AreEqual("()", W(new EquationDelimiter()));
    }

    [TestMethod]
    public void Delimiter_Separators_AreWritten()
    {
        EquationDelimiter two = Paren(R("a"));
        Fill(two.AddArgument(), R("b"));
        Assert.AreEqual("(a\u2502b)", W(two));

        EquationDelimiter comma = Paren(R("a"));
        comma.SeparatorSign = ",";
        Fill(comma.AddArgument(), R("b"));
        Assert.AreEqual("(a\u2551,b)", W(comma));

        EquationDelimiter mid = Paren(R("x"));
        mid.BeginCharacter = "{";
        mid.EndCharacter = "}";
        mid.SeparatorSign = "\u2223";
        Fill(mid.AddArgument(), R("y"));
        Assert.AreEqual("{x\u2223y}", W(mid));

        EquationDelimiter none = Paren(R("a"));
        none.SeparatorSign = string.Empty;
        Fill(none.AddArgument(), R("b"));
        Assert.AreEqual("(a b)", W(none));
    }

    [TestMethod]
    public void Delimiter_Characters_UseTheOpenAndCloseOperatorsWhenNeeded()
    {
        EquationDelimiter square = Paren(R("x"));
        square.BeginCharacter = "[";
        square.EndCharacter = "]";
        Assert.AreEqual("[x]", W(square));

        EquationDelimiter angle = Paren(R("x"));
        angle.BeginCharacter = "\u27E8";
        angle.EndCharacter = "\u27E9";
        Assert.AreEqual("\u27E8x\u27E9", W(angle));

        EquationDelimiter bars = Paren(R("x"));
        bars.BeginCharacter = "|";
        bars.EndCharacter = "|";
        Assert.AreEqual("|x|", W(bars));

        EquationDelimiter cases = Paren(R("x"));
        cases.BeginCharacter = "{";
        cases.EndCharacter = string.Empty;
        Assert.AreEqual("{x\u2524", W(cases));

        EquationDelimiter bare = Paren(R("x"));
        bare.BeginCharacter = string.Empty;
        bare.EndCharacter = string.Empty;
        Assert.AreEqual("\u251Cx\u2524", W(bare));

        EquationDelimiter reversed = Paren(R("a+b"));
        reversed.BeginCharacter = "]";
        reversed.EndCharacter = "[";
        Assert.AreEqual("\u251C]a+b\u2524[", W(reversed));
    }

    [TestMethod]
    public void Delimiter_Cases_WithAnEquationArray()
    {
        var delimiter = new EquationDelimiter { BeginCharacter = "{", EndCharacter = string.Empty };
        var array = new EquationRows();
        Fill(array.Rows[0], R("x if x\u22650"));
        Fill(array.InsertRow(1), R("-x if x<0"));
        Fill(delimiter.Arguments[0], array);
        Assert.AreEqual("{\u2588(x if x\u22650@-x if x<0)\u2524", W(delimiter));
    }

    // ---- Matrices and equation arrays ----

    [TestMethod]
    public void Matrix_IsWrittenWithRowsAndColumns()
    {
        var matrix = new EquationMatrix(2, 2);
        Fill(matrix[0, 0], R("a"));
        Fill(matrix[0, 1], R("b"));
        Fill(matrix[1, 0], R("c"));
        Fill(matrix[1, 1], R("d"));
        Assert.AreEqual("\u25A0(a&b@c&d)", W(matrix));

        var row = new EquationMatrix(1, 3);
        Fill(row[0, 0], R("1"));
        Fill(row[0, 2], R("3"));
        Assert.AreEqual("\u25A0(1&&3)", W(row));

        var single = new EquationMatrix(1, 1);
        Fill(single[0, 0], R("x+y"));
        Assert.AreEqual("\u25A0(x+y)", W(single));

        Assert.AreEqual("(\u25A0(a&b@c&d))", W(Paren(matrix.Clone())));
    }

    [TestMethod]
    public void EquationArray_IsWrittenWithRows()
    {
        var array = new EquationRows();
        Fill(array.Rows[0], R("a=b"));
        Fill(array.InsertRow(1), R("c=d"));
        Assert.AreEqual("\u2588(a=b@c=d)", W(array));
    }

    [TestMethod]
    public void EquationArray_AlignmentPoints_AreAmpersands()
    {
        var array = new EquationRows();
        Fill(array.Rows[0], R("a"), Aligned("=b+c"));
        Fill(array.InsertRow(1), R("x+y"), Aligned("=3"));
        Assert.AreEqual("\u2588(a&=b+c@x+y&=3)", W(array));

        var many = new EquationRows();
        Fill(many.Rows[0], R("a"), Aligned("b"), Aligned("c"));
        Assert.AreEqual("\u2588(a&b&&c)", W(many));

        var box = new EquationBox { IsAlignmentPoint = true };
        Fill(box.Base, R("="));
        var withBox = new EquationRows();
        Fill(withBox.Rows[0], R("a"), box);
        Assert.AreEqual("\u2588(a&\u25A1(=))", W(withBox));
    }

    [TestMethod]
    public void AlignmentPointOutsideAnArray_IsNotWritten()
    {
        Assert.AreEqual("a=b", W(R("a"), Aligned("=b")));
    }

    private static EquationRun Aligned(string text)
    {
        EquationRun run = R(text);
        run.Properties.IsAlignmentPoint = true;
        return run;
    }

    [TestMethod]
    public void Paragraph_WithSeveralZones_IsAnEquationArray()
    {
        var paragraph = new EquationParagraph();
        paragraph.Zones[0].Add(R("a"));
        paragraph.Zones[0].Add(Aligned("=b"));
        paragraph.AddZone(Zone(R("c"), Aligned("=d")));
        Assert.AreEqual("\u2588(a&=b@c&=d)", UnicodeMathWriter.Write(paragraph));
    }

    [TestMethod]
    public void Paragraph_WithOneZone_IsTheZone()
    {
        var paragraph = new EquationParagraph();
        paragraph.Zones[0].Add(R("a+b"));
        Assert.AreEqual("a+b", UnicodeMathWriter.Write(paragraph));
        Assert.AreEqual("a+b", UnicodeMathWriter.Write(paragraph.Zones[0]));
    }

    // ---- Accents, bars, group characters, limits ----

    [TestMethod]
    public void Accent_FollowsItsBaseAsACombiningMark()
    {
        Assert.AreEqual("a\u0302", W(Accent("\u0302", T("a"))));
        Assert.AreEqual("a\u20D7", W(Accent("\u20D7", T("a"))));
        Assert.AreEqual("x\u0332", W(Accent("\u0332", T("x"))));
        Assert.AreEqual("(ab)\u0302", W(Accent("\u0302", T("ab"))));
        Assert.AreEqual("(a+b)\u0302", W(Accent("\u0302", T("a+b"))));
        Assert.AreEqual("((a+b))\u0302", W(Accent("\u0302", [Paren(R("a+b"))])));
        Assert.AreEqual("a\u0302\u0303", W(Accent("\u0303", [Accent("\u0302", T("a"))])));
    }

    [TestMethod]
    public void Accent_SpacingFormsAreWrittenAsCombiningMarks()
    {
        Assert.AreEqual("a\u0302", W(Accent("\u02C6", T("a"))));
        Assert.AreEqual("a\u0302", W(Accent(null, T("a"))));
        Assert.AreEqual("a", W(Accent(string.Empty, T("a"))));
    }

    [TestMethod]
    public void Accent_OverAScriptBase_IsAnOperand()
    {
        Assert.AreEqual("a\u0302/b", W(Frac([Accent("\u0302", T("a"))], T("b"))));
        Assert.AreEqual("(ab)\u0302/c", W(Frac([Accent("\u0302", T("ab"))], T("c"))));
    }

    private static EquationAccent Accent(string? mark, EquationNode[] content)
    {
        var accent = new EquationAccent { Character = mark };
        Fill(accent.Base, content);
        return accent;
    }

    [TestMethod]
    public void Bar_UsesTheOverbarAndUnderbarOperators()
    {
        var over = new EquationBar { Position = EquationVerticalPosition.Top };
        Fill(over.Base, R("x"));
        Assert.AreEqual("\u00AFx", W(over));

        var under = new EquationBar { Position = EquationVerticalPosition.Bottom };
        Fill(under.Base, R("a+b"));
        Assert.AreEqual("\u2581(a+b)", W(under));

        var defaulted = new EquationBar();
        Fill(defaulted.Base, R("y"));
        Assert.AreEqual("\u2581y", W(defaulted));
    }

    [TestMethod]
    public void GroupCharacter_Brackets_AreOperatorsAppliedToTheirOperand()
    {
        var below = new EquationGroupCharacter();
        Fill(below.Base, R("x+y+z"));
        Assert.AreEqual("\u23DF(x+y+z)", W(below));

        var above = new EquationGroupCharacter { Character = "\u23DE", Position = EquationVerticalPosition.Top };
        Fill(above.Base, R("x"));
        Assert.AreEqual("\u23DEx", W(above));
    }

    [TestMethod]
    public void GroupCharacter_OtherCharacters_UseTheBelowAndAboveOperators()
    {
        var arrow = new EquationGroupCharacter { Character = "\u2192", Position = EquationVerticalPosition.Top };
        Fill(arrow.Base, R("a+b"));
        Assert.AreEqual(Open + "a+b" + Close + "\u2534\u2192", W(arrow));

        var simple = new EquationGroupCharacter { Character = "\u2192", Position = EquationVerticalPosition.Bottom };
        Fill(simple.Base, R("x"));
        Assert.AreEqual("x\u252C\u2192", W(simple));

        var mismatch = new EquationGroupCharacter { Character = "\u23DF", Position = EquationVerticalPosition.Top };
        Fill(mismatch.Base, R("x"));
        Assert.AreEqual("x\u2534\u23DF", W(mismatch));
    }

    [TestMethod]
    public void Limits_UseTheBelowAndAboveOperators()
    {
        var lower = new EquationLowerLimit();
        Fill(lower.Base, R("lim"));
        Fill(lower.Limit, R("n\u2192\u221E"));
        Assert.AreEqual("lim\u252C(n\u2192\u221E)", W(lower));

        var upper = new EquationUpperLimit();
        Fill(upper.Base, R("x"));
        Fill(upper.Limit, R("a"));
        Assert.AreEqual("x\u2534a", W(upper));

        var odd = new EquationLowerLimit();
        Fill(odd.Base, R("abc"));
        Fill(odd.Limit, R("n"));
        Assert.AreEqual(Open + "abc" + Close + "\u252Cn", W(odd));
    }

    [TestMethod]
    public void Limit_OverAHorizontalBrace_KeepsTheBraceOperatorBare()
    {
        var brace = new EquationGroupCharacter { Character = "\u23DE", Position = EquationVerticalPosition.Top };
        Fill(brace.Base, R("x+y"));
        var upper = new EquationUpperLimit();
        Fill(upper.Base, brace);
        Fill(upper.Limit, R("k+1"));
        Assert.AreEqual("\u23DE(x+y)\u2534(k+1)", W(upper));
    }

    // ---- Functions ----

    [TestMethod]
    public void Function_UsesFunctionApplication()
    {
        Assert.AreEqual("sin" + Apply + "x", W(Function(T("sin"), T("x"))));
        Assert.AreEqual("sin" + Apply + "(x)", W(Function(T("sin"), [Paren(R("x"))])));
        Assert.AreEqual("sin" + Apply + Open + "x+y" + Close, W(Function(T("sin"), T("x+y"))));
        Assert.AreEqual("sin" + Apply + Open + Close, W(Function(T("sin"), [])));
        Assert.AreEqual("sin" + Apply + "\u03C9t", W(Function(T("sin"), T("\u03C9t"))));
    }

    [TestMethod]
    public void Function_NameWithAScript_KeepsTheScriptOnTheName()
    {
        Assert.AreEqual("sin^2" + Apply + "x", W(Function([Sup(T("sin"), T("2"))], T("x"))));
    }

    [TestMethod]
    public void Function_NameWithASpace_UsesANoBreakSpace()
    {
        Assert.AreEqual("lim\u00A0sup" + Apply + "x", W(Function(T("lim sup"), T("x"))));
    }

    [TestMethod]
    public void Function_WithALimitName()
    {
        var lower = new EquationLowerLimit();
        Fill(lower.Base, R("lim"));
        Fill(lower.Limit, R("n\u2192\u221E"));
        Assert.AreEqual("lim\u252C(n\u2192\u221E)" + Apply + "a_n", W(Function([lower], [Sub(T("a"), T("n"))])));
    }

    [TestMethod]
    public void Function_AfterAnOperand_IsSeparatedBySpace()
    {
        Assert.AreEqual("2 sin" + Apply + "x", W(R("2"), Function(T("sin"), T("x"))));
        Assert.AreEqual("sin" + Apply + "x y", W(Function(T("sin"), T("x")), R("y")));
    }

    private static EquationFunction Function(EquationNode[] name, EquationNode[] argument)
    {
        var function = new EquationFunction();
        Fill(function.Name, name);
        Fill(function.Base, argument);
        return function;
    }

    // ---- Boxes, border boxes, phantoms ----

    [TestMethod]
    public void Box_IsWrittenWithTheBoxOperator()
    {
        EquationBox Make(string text)
        {
            var box = new EquationBox();
            Fill(box.Base, R(text));
            return box;
        }

        Assert.AreEqual("\u25A1x", W(Make("x")));
        Assert.AreEqual("\u25A1(a+b)", W(Make("a+b")));

        EquationBox differential = Make("x");
        differential.Differential = true;
        Assert.AreEqual("\u25A1(24&x)", W(differential));

        EquationBox emulator = Make("x");
        emulator.ActsAsOperator = true;
        Assert.AreEqual("\u25A1(8&x)", W(emulator));

        EquationBox breakable = Make("x");
        breakable.NoBreak = false;
        Assert.AreEqual("\u25A1(128&x)", W(breakable));
    }

    [TestMethod]
    public void BorderBox_IsWrittenWithTheRectangleOperatorAndAMask()
    {
        EquationBorderBox Make(string text)
        {
            var box = new EquationBorderBox();
            Fill(box.Base, R(text));
            return box;
        }

        Assert.AreEqual("\u25ADx", W(Make("x")));

        EquationBorderBox overbar = Make("x");
        overbar.HideBottom = true;
        overbar.HideLeft = true;
        overbar.HideRight = true;
        Assert.AreEqual("\u25AD(14&x)", W(overbar));

        EquationBorderBox strikes = Make("a+b");
        strikes.StrikeHorizontal = true;
        strikes.StrikeVertical = true;
        Assert.AreEqual("\u25AD(48&a+b)", W(strikes));

        EquationBorderBox diagonals = Make("x");
        diagonals.StrikeTopLeftToBottomRight = true;
        diagonals.StrikeBottomLeftToTopRight = true;
        Assert.AreEqual("\u25AD(192&x)", W(diagonals));

        EquationBorderBox top = Make("x");
        top.HideTop = true;
        Assert.AreEqual("\u25AD(1&x)", W(top));
    }

    [TestMethod]
    public void Phantom_UsesTheSmashOperators()
    {
        EquationPhantom Make(bool show, bool width, bool ascent, bool descent, bool transparent = false)
        {
            var phantom = new EquationPhantom { Show = show, ZeroWidth = width, ZeroAscent = ascent, ZeroDescent = descent, Transparent = transparent };
            Fill(phantom.Base, R("x"));
            return phantom;
        }

        Assert.AreEqual("\u27E1x", W(Make(false, false, false, false)));
        Assert.AreEqual("\u2B04x", W(Make(false, false, true, true)));
        Assert.AreEqual("\u21F3x", W(Make(false, true, false, false)));
        Assert.AreEqual("\u2B0Dx", W(Make(true, false, true, true)));
        Assert.AreEqual("\u2B06x", W(Make(true, false, true, false)));
        Assert.AreEqual("\u2B07x", W(Make(true, false, false, true)));
        Assert.AreEqual("\u2B0Cx", W(Make(true, true, false, false)));
    }

    [TestMethod]
    public void Phantom_OtherCombinations_UseTheFlagForm()
    {
        var shown = new EquationPhantom();
        Fill(shown.Base, R("x"));
        Assert.AreEqual("\u27E1(1&x)", W(shown));

        var transparent = new EquationPhantom { Show = false, Transparent = true };
        Fill(transparent.Base, R("a+b"));
        Assert.AreEqual("\u27E1(16&a+b)", W(transparent));

        var mixed = new EquationPhantom { Show = true, ZeroWidth = true, ZeroAscent = true };
        Fill(mixed.Base, R("x"));
        Assert.AreEqual("\u27E1(7&x)", W(mixed));
    }

    // ---- Preserved nodes ----

    [TestMethod]
    public void PreservedNodes_AreLeftOutAndCounted()
    {
        PreservedMathNode Preserved(string name)
        {
            return new PreservedMathNode(MathStructureFixtures.Payload(name));
        }

        EquationFraction fraction = Frac(T("a"), []);
        Fill(fraction.Denominator, Preserved("one"), R("b"));
        EquationZone zone = Zone(R("x"), Preserved("two"), fraction, Preserved("three"));

        string text = UnicodeMathWriter.Write(zone, out int dropped);

        Assert.AreEqual("x a/b", text);
        Assert.AreEqual(3, dropped);
        Assert.AreEqual(string.Empty, UnicodeMathWriter.Write(Preserved("alone")));
    }

    // ---- Whole equations ----

    [TestMethod]
    public void BinomialTheorem_OfTheNote()
    {
        // (a + b)^n = ∑_(k=0)^n (n¦k) a^k b^(n-k)
        EquationNode[] left = [Sup([Paren(R("a+b"))], T("n"))];
        EquationNary sum = Nary(
            "\u2211",
            T("k=0"),
            T("n"),
            [Paren(Frac(T("n"), T("k"), EquationFractionKind.NoBar)), Sup(T("a"), T("k")), Sup(T("b"), T("n-k"))]);
        string text = W([.. left, R("="), sum]);
        Assert.AreEqual("(a+b)^n=\u2211_(k=0)^n" + Naryand + Open + "(n\u00A6k)a^k b^(n-k)" + Close, text);
    }

    [TestMethod]
    public void EnergyEquation_OfTheNote()
    {
        Assert.AreEqual("E=m c^2", W(R("E=m"), Sup(T("c"), T("2"))));
    }

    // ---- Depth, determinism and culture ----

    [TestMethod]
    public void DeepSuperscriptChain_AtTheNestingLimit_IsWrittenIteratively()
    {
        EquationSuperscript chain = Sup(T("x"), T("x"));
        string expected = "x^x";
        for (int level = 2; level <= MathLimits.MaxNestingDepth; level++)
        {
            var outer = new EquationSuperscript();
            outer.Base.Add(R("x"));
            outer.Superscript.Add(chain);
            chain = outer;
            expected = "x^(" + expected + ")";
        }

        Assert.AreEqual(expected, W(chain));
    }

    [TestMethod]
    public void DeepFractionChain_AtTheNestingLimit_IsWrittenIteratively()
    {
        EquationFraction chain = Frac(T("x"), T("x"));
        string expected = "x/x";
        for (int level = 2; level <= MathLimits.MaxNestingDepth; level++)
        {
            var outer = new EquationFraction();
            outer.Numerator.Add(chain);
            outer.Denominator.Add(R("x"));
            chain = outer;
            expected = "(" + expected + ")/x";
        }

        Assert.AreEqual(expected, W(chain));
    }

    [TestMethod]
    public void DeepAndWideTree_NeedsNoDeepCallStack()
    {
        string? text = null;
        Exception? failure = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    EquationNode node = R("x");
                    var zone = new EquationZone();
                    for (int level = 0; level < MathLimits.MaxNestingDepth; level++)
                    {
                        EquationNode inner = node;
                        EquationNode wrapper = (level % 4) switch
                        {
                            0 => Paren(inner),
                            1 => Radical(null, [inner]),
                            2 => Accent("\u0302", [inner]),
                            _ => Function([R("f")], [inner]),
                        };
                        node = wrapper;
                    }

                    zone.Add(node);
                    for (int i = 0; i < 5000; i++)
                    {
                        zone.Add(R("+y"));
                    }

                    text = UnicodeMathWriter.Write(zone);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            },
            maxStackSize: 192 * 1024);
        thread.Start();
        thread.Join();

        Assert.IsNull(failure, failure?.ToString());
        Assert.IsNotNull(text);
        Assert.IsGreaterThan(5000, text.Length);
        Assert.IsTrue(text.EndsWith("+y", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Output_IsDeterministic()
    {
        EquationZone zone = Zone(Frac([Paren(R("a+c"))], T("d")), R("="), Nary("\u2211", T("k=0"), T("n"), T("x")));
        string first = UnicodeMathWriter.Write(zone);
        Assert.AreEqual(first, UnicodeMathWriter.Write(zone));
        Assert.AreEqual(first, UnicodeMathWriter.Write(zone.Clone()));
    }

    [TestMethod]
    public void Output_DoesNotDependOnTheCulture()
    {
        // Needs culture data: only meaningful in the InvariantGlobalizationOff configuration (FR-TST-008).
        TestGlobalization.RequireCultureData();
        var phantom = new EquationPhantom { Show = true, ZeroWidth = true, ZeroAscent = true };
        Fill(phantom.Base, R("Iii"));
        EquationZone zone = Zone(phantom, Frac(T("I"), T("i")), Styled("Ii", MathStyle.Bold));
        string expected = UnicodeMathWriter.Write(zone);
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "tr-TR", "ar-SA", "th-TH", "de-DE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                Assert.AreEqual(expected, UnicodeMathWriter.Write(zone), name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void NodeAndArgumentOverloads_WriteTheirContent()
    {
        EquationFraction fraction = Frac(T("a+b"), T("c"));
        Assert.AreEqual("(a+b)/c", UnicodeMathWriter.Write(fraction));
        Assert.AreEqual("a+b", UnicodeMathWriter.Write(fraction.Numerator));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UnicodeMathWriter.Write((MathContent)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => UnicodeMathWriter.Write((EquationNode)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => UnicodeMathWriter.Write((EquationArgument)null!));
    }

    [TestMethod]
    [DataRow("", "|", "├x┤|")]
    [DataRow("|", "", "├|x┤")]
    [DataRow("[", "‖", "[x┤‖")]
    [DataRow("|", "|", "|x|")]
    public void ABarWithoutItsPartner_SaysOnWhichSideItIs(string begin, string end, string expected)
    {
        EquationDelimiter delimiter = Paren(T("x"));
        delimiter.BeginCharacter = begin;
        delimiter.EndCharacter = end;

        Assert.AreEqual(expected, W(delimiter));
        var read = (EquationDelimiter)((EquationZone)EquationItem.FromUnicodeMath(expected).Content).Nodes.Single();
        Assert.AreEqual((begin, end), (read.EffectiveBeginCharacter, read.EffectiveEndCharacter));
    }
}
