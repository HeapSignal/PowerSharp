// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.15.02: delimiters that grow with their content (chapter 19 sections 6.6.4 and 6.6.6).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-185")]
public sealed class DelimiterLayoutTests
{
    /// <summary>
    /// The content is a at twice the size: 10.4 up and 0.8 down. Around the axis (2.5) that is 7.9 above and 3.3 below, so the delimiter would have to cover
    /// 15.8 and only has to in low content; here it covers 0.8155 of 11.2, for which the form of 9.8 is enough. The axis divides that form like the content.
    /// </summary>
    [TestMethod]
    public void PowerPoint_DividesTheFormLikeTheContent()
    {
        MathLayoutTestKit kit = Kit(MathLayoutCalibration.PowerPoint with { SymmetricDelimiterMaxEm = 1 });
        kit.Vertical[1] = [(1, 440), (12, 980)];
        MathLayoutBox box = kit.Layout(true, Delimiter(Large("a")));

        // Glyph 12 is drawn 7.6 up and 1.2 down: its middle is 3.2 above its baseline.
        float middle = 2.5f + (8.8f * (7.9f - 3.3f) / (2 * 11.2f));
        AssertAt(0, 3.2f - middle, Glyph(box, 12, 0), "begin");
        AssertAt(5.4f, 0, Glyph(box, A), "content");
        AssertAt(5.4f + 7.6f, 3.2f - middle, Glyph(box, 12, 1), "end");
    }

    /// <summary>
    /// The symmetric height of a at 13 pt is 2 * (6.76 - 2.5) = 8.52, and that of a at 12 pt 7.48: the form of 6.4 covers 0.8155 of the second only. The
    /// height of the first, 7.28, would be covered too, which decides when low content does not have to be symmetric.
    /// </summary>
    [TestMethod]
    [DataRow(12f, 1.85f, 6)]
    [DataRow(13f, 1.85f, 12)]
    [DataRow(13f, 0.5f, 6)]
    public void LowContent_IsCoveredEvenlyAroundTheAxis(float size, float symmetricMax, int expected)
    {
        MathLayoutTestKit kit = Kit(MathLayoutCalibration.PowerPoint with { SymmetricDelimiterMaxEm = symmetricMax });

        Assert.AreEqual(expected, Flatten(kit.Layout(true, Delimiter(Large("a", size))))[0].Glyph);
    }

    /// <summary>
    /// What PowerPoint 16.0 build 20729 for Windows took in the three decks of the corpus, in points at 24 pt: the height to cover (around the axis for low
    /// content, else that of the content), the largest form of Cambria Math that it passed over and the one that it drew.
    /// </summary>
    [TestMethod]
    [DataRow("x squared", 26f, 0f, 22.36f)]
    [DataRow("root of x", 27.22f, 0f, 22.24f)]
    [DataRow("scripts on both levels", 26f, 0f, 22.36f)]
    [DataRow("skewed fraction", 35.46f, 28.86f, 39.34f)]
    [DataRow("fraction in text style", 38.2f, 29f, 39.6f)]
    [DataRow("fraction in a subscript", 30.4f, 22.24f, 29f)]
    [DataRow("fraction in a superscript", 30.9f, 22.24f, 29f)]
    [DataRow("matrix of two rows", 45.1f, 29f, 39.39f)]
    [DataRow("fraction", 45.8f, 29f, 39.39f)]
    [DataRow("compound fraction in a superscript", 53f, 39.6f, 47.43f)]
    [DataRow("root of a fraction", 55.1f, 47.43f, 61.21f)]
    [DataRow("fraction over a letter", 64.8f, 47.75f, 60.59f)]
    [DataRow("matrix of three rows", 67.9f, 47.75f, 60.59f)]
    [DataRow("compound fraction", 72.9f, 61.21f, 70.93f)]
    [DataRow("sum with limits", 75.1f, 61.21f, 70.93f)]
    public void TheHeightOfADelimiter_LiesBetweenTheFormsOfPowerPoint(string content, float height, float passedOver, float taken)
    {
        float needed = MathLayoutCalibration.PowerPoint.GetDelimiterHeight(height, 24);

        Assert.IsGreaterThan(passedOver, needed, content);
        Assert.IsLessThanOrEqualTo(taken, needed, content);
    }

    /// <summary>Low content decides by the factor, high content by the shortfall, and nothing needs a negative height.</summary>
    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(10f, 8.155f)]
    [DataRow(16f, 13.048f)]
    [DataRow(20f, 16.875f)]
    [DataRow(60f, 56.875f)]
    public void TheHeightOfADelimiter_IsThatOfTheFactorOrOfTheShortfall(float height, float expected)
    {
        Assert.AreEqual(expected, MathLayoutCalibration.PowerPoint.GetDelimiterHeight(height, Size), Tolerance);
        Assert.AreEqual(height, MathLayoutCalibration.Standard.GetDelimiterHeight(height, Size), Tolerance);
    }

    /// <summary>The content is a at four times the size: 20.8 up and 1.6 down. No form is that high, so the parts are joined to the 36.6 around the axis less 3.125.</summary>
    [TestMethod]
    public void AssembledDelimiters_CoverBothSidesLessTheShortfall()
    {
        MathLayoutTestKit kit = Kit();
        kit.Assemblies[1] = [(1, 0, 400, 440, false), (2, 400, 400, 480, true), (3, 400, 0, 520, false)];
        MathLayoutBox box = kit.Layout(true, Delimiter(Large("a", 40)));

        // Glyph 1 is the lowest part, and its ink begins 0.1 below its baseline.
        Drawn lowest = Flatten(box).First(static item => item.Glyph == 1);
        Assert.AreEqual(36.6f - 3.125f, lowest.Height, Tolerance, "height");
        Assert.AreEqual(((36.6f - 3.125f) / 2) - 2.5f - 0.1f, lowest.Y, Tolerance, "bottom");
    }

    /// <summary>
    /// The symmetric height of a at 15 pt is 2 * (7.8 - 2.5) = 10.6, of which the form of 8.8 covers 0.8155, so it stands on the axis although only the height
    /// of the content is asked for. At 16 pt it is 11.64, and the axis divides the form like the content.
    /// </summary>
    [TestMethod]
    [DataRow(15f, true)]
    [DataRow(16f, false)]
    public void HighContent_IsCoveredEvenlyWhenTheFormIsHighEnough(float size, bool isOnTheAxis)
    {
        MathLayoutTestKit kit = Kit(MathLayoutCalibration.PowerPoint with { SymmetricDelimiterMaxEm = 0.5f });
        kit.Vertical[1] = [(1, 440), (12, 980)];
        float middle = 3.2f - Flatten(kit.Layout(true, Delimiter(Large("a", size))))[0].Y;

        Assert.AreEqual(isOnTheAxis, Math.Abs(middle - 2.5f) < Tolerance);
        Assert.IsGreaterThanOrEqualTo(2.5f - Tolerance, middle);
    }

    [TestMethod]
    public void Standard_IsSymmetricAroundTheAxis()
    {
        MathLayoutBox box = Kit(MathLayoutCalibration.Standard).Layout(true, Delimiter(Run("a")));

        Assert.AreEqual(2.6f - 2.5f, Glyph(box, 6).Y, Tolerance);
    }

    [TestMethod]
    public void WithoutGrow_KeepsTheCharacter()
    {
        EquationDelimiter node = Delimiter(Run("a"));
        node.Grow = false;

        Assert.AreEqual(2.1f - 2.5f, Glyph(Kit().Layout(true, node), 1).Y, Tolerance);
    }

    /// <summary>A delimiter without a partner is higher than a structure in it: 6.4 is not enough for 5.6 and a tenth of an em.</summary>
    [TestMethod]
    [DataRow("{", "", true, 12)]
    [DataRow("(", "", true, 12)]
    [DataRow("(", ")", true, 6)]
    [DataRow("(", "", false, 6)]
    public void OneSidedDelimiters_AreTaller(string begin, string end, bool isStructure, int expected)
    {
        EquationDelimiter node = Delimiter(isStructure ? With(new EquationBox(), (static b => b.Base, Run("a"))) : Run("a"));
        node.BeginCharacter = begin;
        node.EndCharacter = end;

        Assert.AreEqual(expected, Flatten(Kit().Layout(true, node))[0].Glyph);
    }

    [TestMethod]
    public void EmptyCharacters_DrawNothing()
    {
        EquationDelimiter node = Delimiter(Run("a"));
        node.BeginCharacter = string.Empty;
        node.EndCharacter = string.Empty;

        AssertExtent(3.8f, 5.2f, 0.4f, Kit().Layout(true, node));
    }

    [TestMethod]
    public void Separators_StandBetweenTheArguments()
    {
        EquationDelimiter node = Delimiter(Run("a"));
        node.AddArgument().Add(Run("a"));
        node.AddArgument().Add(Run("a"));

        MathLayoutBox box = Kit().Layout(true, node);

        // Glyph 6 is the parenthesis: 4.2 wide. Glyph 5 is the bar: 4 wide, without a taller form.
        Assert.AreEqual(4.2f + 3.8f, Glyph(box, 5, 0).X, Tolerance);
        Assert.AreEqual(4.2f + 3.8f + 4 + 3.8f, Glyph(box, 5, 1).X, Tolerance);
    }

    /// <summary>With separators PowerPoint sets the arguments in text style at full size.</summary>
    [TestMethod]
    public void SeparatedFractions_AreInTextStyle()
    {
        MathLayoutTestKit kit = Kit();
        kit.Constants[MathConstant.FractionNumeratorDisplayStyleShiftUp] = 900;
        kit.Constants[MathConstant.FractionNumeratorShiftUp] = 700;
        EquationDelimiter one = Delimiter(Fraction(Run("a"), Run("a")));
        EquationDelimiter two = Delimiter(Fraction(Run("a"), Run("a")));
        two.AddArgument().Add(Run("b"));

        Assert.AreEqual(-9, Glyph(kit.Layout(true, one), A).Y, Tolerance);
        Assert.AreEqual(-7, Glyph(kit.Layout(true, two), A).Y, Tolerance);
        Assert.AreEqual(Size, Glyph(kit.Layout(true, two), A).FontSize, Tolerance);
    }

    private static EquationRun Large(string text, float size = 20)
    {
        EquationRun run = Run(text);
        run.GetOrCreateDrawingProperties().Size = Length.FromPoints(size);
        return run;
    }

    private static EquationDelimiter Delimiter(EquationNode content)
    {
        var node = new EquationDelimiter();
        node.Arguments[0].Add(content);
        node.ControlProperties!.Size = Length.FromPoints(Size);
        return node;
    }

    private static MathLayoutTestKit Kit(MathLayoutCalibration? calibration = null)
    {
        return new MathLayoutTestKit
        {
            Calibration = calibration ?? MathLayoutCalibration.PowerPoint,
            Characters = { ['('] = 1, [')'] = 1, ['{'] = 1, ['|'] = 5 },
            Vertical = { [1] = [(1, 440), (6, 640), (12, 880)], [5] = [(5, 600)] },
            Constants = { [MathConstant.AxisHeight] = 250 },
        };
    }
}
