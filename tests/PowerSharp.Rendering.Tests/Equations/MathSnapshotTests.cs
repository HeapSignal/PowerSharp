// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// T19.17.03: the display lists of every structure in display and text style, with three openly licensed math fonts and in degraded mode. A page has one
/// text box for each structure. The fonts are corpus files; without them the tests are inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MTH-007")]
public sealed class MathSnapshotTests
{
    private const int Columns = 5;
    private const int CellWidth = 180;
    private const int CellHeight = 90;

    private static readonly (string Name, Func<EquationNode[]> Create)[] s_structures =
    [
        ("runs", static () => [Run("x"), Run("+2y=\u03B1-\u0393")]),
        ("fraction", static () => [Fraction(Run("a+b"), Run("c"))]),
        ("fraction-nobar", static () => [Fraction(Run("n"), Run("k"), EquationFractionKind.NoBar)]),
        ("fraction-skewed", static () => [Fraction(Run("a"), Run("b"), EquationFractionKind.Skewed)]),
        ("fraction-linear", static () => [Fraction(Run("a"), Run("b"), EquationFractionKind.Linear)]),
        ("radical", static () => [With(new EquationRadical { HideDegree = true }, (static r => r.Base, Fraction(Run("x"), Run("2"))))]),
        ("radical-degree", static () => [With(new EquationRadical(), (static r => r.Degree, Run("3")), (static r => r.Base, Run("x+1")))]),
        ("subscript", static () => [With(new EquationSubscript(), (static s => s.Base, Run("x")), (static s => s.Subscript, Run("i")))]),
        ("superscript", static () => [With(new EquationSuperscript(), (static s => s.Base, Run("f")), (static s => s.Superscript, Run("2")))]),
        ("subsuperscript", static () => [With(new EquationSubSuperscript(), (static s => s.Base, Run("x")), (static s => s.Subscript, Run("i")), (static s => s.Superscript, Run("2")))]),
        ("prescripts", static () => [With(new EquationPreSubSuperscript(), (static s => s.Base, Run("X")), (static s => s.Subscript, Run("Z")), (static s => s.Superscript, Run("A")))]),
        ("sum", static () => [Nary("\u2211", EquationLimitLocation.UnderOver)]),
        ("integral", static () => [Nary("\u222B", EquationLimitLocation.SubSuperscript)]),
        ("function", static () => [With(new EquationFunction(), (static f => f.Name, With(new EquationLowerLimit(), (static l => l.Base, Upright("lim")), (static l => l.Limit, Run("n\u2192\u221E")))), (static f => f.Base, Run("a")))]),
        ("upper-limit", static () => [With(new EquationUpperLimit(), (static l => l.Base, Run("=")), (static l => l.Limit, Run("d")))]),
        ("parentheses", static () => [Delimiter("(", ")", Fraction(Run("a"), Run("b")))]),
        ("brackets-separator", static () => [Delimiter("[", "]", Run("a"), Run("b"))]),
        ("cases", static () => [Delimiter("{", string.Empty, Rows("x,&x>0", "0,&x=0"))]),
        ("accent-hat", static () => [With(new EquationAccent { Character = "\u0302" }, (static a => a.Base, Run("x")))]),
        ("accent-wide-tilde", static () => [With(new EquationAccent { Character = "\u0303" }, (static a => a.Base, Run("xyz")))]),
        ("bar-top", static () => [With(new EquationBar { Position = EquationVerticalPosition.Top }, (static b => b.Base, Run("x+y")))]),
        ("bar-bottom", static () => [With(new EquationBar { Position = EquationVerticalPosition.Bottom }, (static b => b.Base, Run("x+y")))]),
        ("group-character", static () => [With(new EquationGroupCharacter { Character = "\u23DF", Position = EquationVerticalPosition.Bottom, VerticalJustification = EquationVerticalPosition.Top }, (static g => g.Base, Run("a+b+c+d")))]),
        ("matrix", static () => [Delimiter("(", ")", Matrix())]),
        ("equation-array", static () => [Rows("x&=a", "x+y&=b")]),
        ("box", static () => [Run("a"), With(new EquationBox { ActsAsOperator = true }, (static b => b.Base, Run("\u2254"))), Run("b")]),
        ("border-box", static () => [With(new EquationBorderBox { StrikeBottomLeftToTopRight = true, StrikeHorizontal = true }, (static b => b.Base, Run("x+y")))]),
        ("phantom", static () => [Run("a"), With(new EquationPhantom { Show = false }, (static p => p.Base, Run("b+c"))), Run("d")]),
    ];

    [TestMethod]
    [DataRow("stix-two-math-regular.otf", "StixTwo", true)]
    [DataRow("stix-two-math-regular.otf", "StixTwo", false)]
    [DataRow("libertinus-math-regular.otf", "Libertinus", true)]
    [DataRow("libertinus-math-regular.otf", "Libertinus", false)]
    [DataRow("fira-math-regular.otf", "Fira", true)]
    [DataRow("fira-math-regular.otf", "Fira", false)]
    public void Structures_MatchTheSnapshotOfTheFont(string file, string font, bool isDisplay)
    {
        CorpusFile? found = CorpusCatalog.Open(TestFontFiles.Default.RepositoryRoot).Files.FirstOrDefault(item => item.Id == "public-web/" + file);
        if (found is null)
        {
            Assert.Inconclusive("The math font is not in the corpus: public-web/" + file);
        }

        FontFace face = FontFace.Load(found.ReadAllBytes(), new FontLoadOptions())[0];

        AssertStructures(new MathScene.OneFace(face), font, isDisplay);
    }

    [TestMethod]
    [Requirement("FR-MTH-193")]
    [DataRow(true)]
    [DataRow(false)]
    public void DegradedStructures_MatchTheSnapshot(bool isDisplay)
    {
        AssertStructures(TestFonts.Provider, "Degraded", isDisplay);
    }

    private static void AssertStructures(IFontProvider fonts, string font, bool isDisplay)
    {
        using TestSceneEnvironment scene = MathScene.New(fonts);
        for (int i = 0; i < s_structures.Length; i++)
        {
            MathContent content = Zone(s_structures[i].Create());
            if (isDisplay)
            {
                var paragraph = new EquationParagraph { Justification = EquationJustification.Left };
                paragraph.AddZone((EquationZone)content);
                paragraph.RemoveZoneAt(0);   // A new math paragraph has an empty zone.
                content = paragraph;
            }

            _ = MathScene.Add(scene, content, s_structures[i].Name, i % Columns * CellWidth, i / Columns * CellHeight, CellWidth, CellHeight);
        }

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), font + (isDisplay ? "Display" : "Text"));
    }

    private static EquationRun Upright(string text)
    {
        var run = new EquationRun(text);
        run.Properties.Style = MathStyle.Plain;
        return run;
    }

    private static EquationNary Nary(string character, EquationLimitLocation location)
    {
        return With(
            new EquationNary { Operator = character, LimitLocation = location },
            (static n => n.Subscript, Run("0")),
            (static n => n.Superscript, Run("n")),
            (static n => n.Base, Run("x")));
    }

    private static EquationDelimiter Delimiter(string begin, string end, params EquationNode[] arguments)
    {
        var node = new EquationDelimiter { BeginCharacter = begin, EndCharacter = end };
        for (int i = 0; i < arguments.Length; i++)
        {
            (i == 0 ? node.Arguments[0] : node.AddArgument()).Add(arguments[i]);
        }

        return node;
    }

    private static EquationMatrix Matrix()
    {
        var matrix = new EquationMatrix(2, 2);
        matrix[0, 0].Add(Run("a"));
        matrix[0, 1].Add(Run("b"));
        matrix[1, 0].Add(Run("c"));
        matrix[1, 1].Add(Fraction(Run("d"), Run("2")));
        return matrix;
    }

    private static EquationRows Rows(params string[] rows)
    {
        var array = new EquationRows();
        while (array.Rows.Count < rows.Length)
        {
            array.InsertRow(array.Rows.Count);
        }

        for (int i = 0; i < rows.Length; i++)
        {
            array.Rows[i].Add(Run(rows[i]));
        }

        return array;
    }
}
