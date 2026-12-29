// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of <see cref="EquationNaryOperator"/>, <see cref="MathIntegralKind"/> and <see cref="EquationFunctionName"/> and of the builder
/// overloads that take them: every member maps to the character or the text of FR-MTH-093 and FR-MTH-094, and the overloads declare
/// the same as the ones that take a string (T19.05.04, spec 19 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-093")]
[Requirement("FR-MTH-094")]
public sealed class MathCatalogueTests
{
    // ---- FR-MTH-093: operators and integrals ----

    [TestMethod]
    public void NaryOperators_MapToTheirCharacters()
    {
        (EquationNaryOperator Operator, string Character)[] expected =
        [
            (EquationNaryOperator.Sum, "∑"),
            (EquationNaryOperator.Product, "∏"),
            (EquationNaryOperator.Coproduct, "∐"),
            (EquationNaryOperator.Intersection, "⋂"),
            (EquationNaryOperator.Union, "⋃"),
            (EquationNaryOperator.LogicalAnd, "⋀"),
            (EquationNaryOperator.LogicalOr, "⋁"),
        ];

        foreach ((EquationNaryOperator op, string character) in expected)
        {
            Assert.AreEqual(character, op.ToCharacter(), op.ToString());
        }

        // The catalogue lists exactly these seven operators, each with its own character.
        EquationNaryOperator[] members = Enum.GetValues<EquationNaryOperator>();
        Assert.HasCount(7, members);
        Assert.HasCount(7, members.Select(static m => m.ToCharacter()).Distinct(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void IntegralKinds_MapToTheirCharacters()
    {
        (MathIntegralKind Kind, string Character)[] expected =
        [
            (MathIntegralKind.Single, "∫"),
            (MathIntegralKind.Double, "∬"),
            (MathIntegralKind.Triple, "∭"),
            (MathIntegralKind.Contour, "∮"),
            (MathIntegralKind.Surface, "∯"),
            (MathIntegralKind.Volume, "∰"),
        ];

        foreach ((MathIntegralKind kind, string character) in expected)
        {
            Assert.AreEqual(character, kind.ToCharacter(), kind.ToString());
        }

        Assert.HasCount(6, Enum.GetValues<MathIntegralKind>());
    }

    [TestMethod]
    public void EveryCharacter_IsOneCodePoint()
    {
        foreach (EquationNaryOperator op in Enum.GetValues<EquationNaryOperator>())
        {
            Assert.AreEqual(1, op.ToCharacter().Length, op.ToString());
        }

        foreach (MathIntegralKind kind in Enum.GetValues<MathIntegralKind>())
        {
            Assert.AreEqual(1, kind.ToCharacter().Length, kind.ToString());
        }
    }

    [TestMethod]
    public void UndefinedMembers_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((EquationNaryOperator)7).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((EquationNaryOperator)(-1)).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathIntegralKind)6).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathIntegralKind)(-1)).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((EquationFunctionName)47).ToText());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((EquationFunctionName)(-1)).ToText());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((EquationFunctionName)47).IsLimitTaking());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((EquationFunctionName)47).TakesLimitBelow());
    }

    [TestMethod]
    public void NaryOverload_DeclaresTheCharacter_LikeTheStringOverload()
    {
        EquationNary sum = MathBuilder.Nary(EquationNaryOperator.Sum, "i=1", "n", "a");

        const string Expected =
            "<m:nary><m:naryPr><m:chr m:val=\"∑\"/></m:naryPr>"
            + "<m:sub><m:r><m:t>i=1</m:t></m:r></m:sub><m:sup><m:r><m:t>n</m:t></m:r></m:sup>"
            + "<m:e><m:r><m:t>a</m:t></m:r></m:e></m:nary>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(sum));
        Assert.AreEqual(MathOmmlSketch.Write(MathBuilder.Nary("∑", "i=1", "n", "a")), MathOmmlSketch.Write(sum));
    }

    [TestMethod]
    public void NaryOverload_PassesTheLimitsAndTheHiddenFlagsThrough()
    {
        EquationNary union = MathBuilder.Nary(EquationNaryOperator.Union, null, "n", "A", EquationLimitLocation.SubSuperscript);

        Assert.AreEqual("⋃", union.Operator);
        Assert.AreEqual(EquationLimitLocation.SubSuperscript, union.LimitLocation);
        Assert.AreEqual(true, union.HideSubscript);
        Assert.IsNull(union.HideSuperscript);
        Assert.AreEqual(0, union.Subscript.Nodes.Count);

        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Nary(EquationNaryOperator.Sum, "i", "n", "a", EquationLimitLocation.Unknown));
    }

    [TestMethod]
    public void IntegralOverload_DeclaresTheCharacterOfTheKind_AndLeavesTheLimitsToTheOperator()
    {
        (MathIntegralKind Kind, string Character)[] expected =
        [
            (MathIntegralKind.Single, "∫"),
            (MathIntegralKind.Double, "∬"),
            (MathIntegralKind.Triple, "∭"),
            (MathIntegralKind.Contour, "∮"),
            (MathIntegralKind.Surface, "∯"),
            (MathIntegralKind.Volume, "∰"),
        ];

        foreach ((MathIntegralKind kind, string character) in expected)
        {
            EquationNary integral = MathBuilder.Integral(kind, "S", null, "f");

            Assert.AreEqual(character, integral.Operator, kind.ToString());
            Assert.IsNull(integral.LimitLocation, kind.ToString());
            Assert.AreEqual(EquationLimitLocation.SubSuperscript, integral.EffectiveLimitLocation, kind.ToString());
            Assert.IsNull(integral.HideSubscript, kind.ToString());
            Assert.AreEqual(true, integral.HideSuperscript, kind.ToString());
        }

        EquationNary under = MathBuilder.Integral(MathIntegralKind.Contour, "C", "D", "f", EquationLimitLocation.UnderOver);
        Assert.AreEqual(EquationLimitLocation.UnderOver, under.LimitLocation);
    }

    [TestMethod]
    public void IntegralOverload_ForTheSingleIntegral_BuildsWhatTheShortOverloadBuilds()
    {
        EquationNary withKind = MathBuilder.Integral(MathIntegralKind.Single, "0", "1", "x");
        EquationNary withoutKind = MathBuilder.Integral("0", "1", "x");

        Assert.AreEqual(MathOmmlSketch.Write(withoutKind), MathOmmlSketch.Write(withKind));
    }

    [TestMethod]
    public void NaryAndIntegralOverloads_WithAnUndefinedMember_ThrowBeforeAnythingMoves()
    {
        EquationRun owned = new("a");
        EquationRun lower = new("i");
        EquationZone holder = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Nary((EquationNaryOperator)99, lower, "n", owned));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Integral((MathIntegralKind)99, lower, "n", owned));

        Assert.AreSame(holder, owned.Parent);
        Assert.IsNull(lower.Parent);
    }

    [TestMethod]
    public void NaryOverload_RefusesAnAttachedBody_LikeTheStringOverload()
    {
        EquationRun owned = new("a");
        _ = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Nary(EquationNaryOperator.Product, "i", "n", owned));
        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Integral(MathIntegralKind.Double, "i", "n", owned));
    }

    // ---- FR-MTH-094: function names ----

    [TestMethod]
    public void FunctionNames_CoverTheOneArgumentAndTheLimitTakingFunctionsOfTheRequirement()
    {
        // The names of FR-MTH-094 in the order of the enumeration.
        (EquationFunctionName Name, string Text)[] expected =
        [
            (EquationFunctionName.Sin, "sin"), (EquationFunctionName.Cos, "cos"), (EquationFunctionName.Tan, "tan"),
            (EquationFunctionName.Csc, "csc"), (EquationFunctionName.Sec, "sec"), (EquationFunctionName.Cot, "cot"),
            (EquationFunctionName.Sinh, "sinh"), (EquationFunctionName.Cosh, "cosh"), (EquationFunctionName.Tanh, "tanh"),
            (EquationFunctionName.Csch, "csch"), (EquationFunctionName.Sech, "sech"), (EquationFunctionName.Coth, "coth"),
            (EquationFunctionName.Arcsin, "arcsin"), (EquationFunctionName.Arccos, "arccos"), (EquationFunctionName.Arctan, "arctan"),
            (EquationFunctionName.Arccsc, "arccsc"), (EquationFunctionName.Arcsec, "arcsec"), (EquationFunctionName.Arccot, "arccot"),
            (EquationFunctionName.Arcsinh, "arcsinh"), (EquationFunctionName.Arccosh, "arccosh"), (EquationFunctionName.Arctanh, "arctanh"),
            (EquationFunctionName.Arccsch, "arccsch"), (EquationFunctionName.Arcsech, "arcsech"), (EquationFunctionName.Arccoth, "arccoth"),
            (EquationFunctionName.Arsinh, "arsinh"), (EquationFunctionName.Arcosh, "arcosh"), (EquationFunctionName.Artanh, "artanh"),
            (EquationFunctionName.Arcsch, "arcsch"), (EquationFunctionName.Arsech, "arsech"), (EquationFunctionName.Arcoth, "arcoth"),
            (EquationFunctionName.Lg, "lg"), (EquationFunctionName.Ln, "ln"), (EquationFunctionName.Exp, "exp"),
            (EquationFunctionName.Det, "det"), (EquationFunctionName.Dim, "dim"), (EquationFunctionName.Ker, "ker"),
            (EquationFunctionName.Arg, "arg"), (EquationFunctionName.Deg, "deg"), (EquationFunctionName.Gcd, "gcd"),
            (EquationFunctionName.Hom, "hom"), (EquationFunctionName.Pr, "Pr"),
            (EquationFunctionName.Log, "log"), (EquationFunctionName.Lim, "lim"), (EquationFunctionName.Min, "min"),
            (EquationFunctionName.Max, "max"), (EquationFunctionName.Sup, "sup"), (EquationFunctionName.Inf, "inf"),
        ];

        foreach ((EquationFunctionName name, string text) in expected)
        {
            Assert.AreEqual(text, name.ToText(), name.ToString());
        }

        // No member is missing from the table above and no two members share a text.
        EquationFunctionName[] members = Enum.GetValues<EquationFunctionName>();
        Assert.HasCount(47, members);
        Assert.HasCount(expected.Length, members);
        CollectionAssert.AreEqual(expected.Select(static e => e.Name).ToArray(), members);
        Assert.HasCount(47, expected.Select(static e => e.Text).Distinct(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void LimitTakingNames_AreLogLimMinMaxSupInf()
    {
        EquationFunctionName[] limitTaking = [EquationFunctionName.Log, EquationFunctionName.Lim, EquationFunctionName.Min, EquationFunctionName.Max, EquationFunctionName.Sup, EquationFunctionName.Inf];
        EquationFunctionName[] limitBelow = [EquationFunctionName.Lim, EquationFunctionName.Min, EquationFunctionName.Max, EquationFunctionName.Sup, EquationFunctionName.Inf];

        foreach (EquationFunctionName name in Enum.GetValues<EquationFunctionName>())
        {
            Assert.AreEqual(limitTaking.Contains(name), name.IsLimitTaking(), name.ToString());
            Assert.AreEqual(limitBelow.Contains(name), name.TakesLimitBelow(), name.ToString());
        }
    }

    [TestMethod]
    public void FunctionOverload_SetsTheNameAsOneUprightRun()
    {
        EquationFunction sin = MathBuilder.Function(EquationFunctionName.Sin, "x");

        Assert.AreEqual(
            "<m:func><m:fName><m:r><m:rPr><m:sty m:val=\"p\"/></m:rPr><m:t>sin</m:t></m:r></m:fName><m:e><m:r><m:t>x</m:t></m:r></m:e></m:func>",
            MathOmmlSketch.Write(sin));
        Assert.AreEqual(MathOmmlSketch.Write(MathBuilder.Function("sin", "x")), MathOmmlSketch.Write(sin));

        var run = (EquationRun)sin.Name.Nodes[0];
        Assert.AreEqual(MathStyle.Plain, run.Properties.Style);
        Assert.IsNull(run.Properties.NormalText);
    }

    /// <summary>
    /// PowerPoint for macOS 16.118.1 drew the name of a function without <c>m:sty</c> italic and saved it as italic letters (28 December 2026), so every
    /// way to create a function declares its name upright, and no way back to text shows the declaration.
    /// </summary>
    [TestMethod]
    public void FunctionNames_AreDeclaredUpright_WhateverCreatesThem()
    {
        EquationZone[] zones =
        [
            (EquationZone)MathConverter.ParseLatex(@"\lim_{n} x", display: false),
            (EquationZone)MathConverter.ParseUnicodeMath("lim\u252Cn\u2061x", display: false),
            (EquationZone)MathConverter.ParseMathML("<math><munder><mi>lim</mi><mi>n</mi></munder><mo>&#x2061;</mo><mi>x</mi></math>"),
            MathBuilder.Zone(MathBuilder.Text("x").AsArgumentOf(EquationFunctionName.Lim, "n")),
            MathBuilder.Zone(MathBuilder.Function(MathBuilder.Below("lim", "n"), "x")),
        ];

        foreach (EquationZone zone in zones)
        {
            var name = (EquationLowerLimit)((EquationFunction)zone.Nodes.Single()).Name.Nodes.Single();
            Assert.AreEqual(MathStyle.Plain, ((EquationRun)name.Base.Nodes.Single()).Properties.Style);
            Assert.IsNull(((EquationRun)name.Limit.Nodes.Single()).Properties.Style);
            Assert.AreEqual(@"\lim_{n}{x}", MathConverter.ToLatex(zone));
        }
    }

    [TestMethod]
    public void FunctionName_WithAStyleOfItsOwnOrOneLetter_StaysAsItIs()
    {
        var italic = new EquationRun("sin");
        italic.Properties.Style = MathStyle.Italic;

        _ = MathBuilder.Function(italic, "x");
        EquationFunction letter = MathBuilder.Function("f", "x");

        Assert.AreEqual(MathStyle.Italic, italic.Properties.Style);
        Assert.IsNull(((EquationRun)letter.Name.Nodes.Single()).Properties.Style);
    }

    [TestMethod]
    public void FunctionOverload_WithAMixedCaseName_KeepsTheCase()
    {
        EquationFunction probability = MathBuilder.Function(EquationFunctionName.Pr, "A");

        Assert.AreEqual("<m:func><m:fName><m:r><m:rPr><m:sty m:val=\"p\"/></m:rPr><m:t>Pr</m:t></m:r></m:fName><m:e><m:r><m:t>A</m:t></m:r></m:e></m:func>", MathOmmlSketch.Write(probability));
    }

    [TestMethod]
    public void LimitTakingName_GetsItsLimitWithBelow_AndIsPassedToTheNameOverload()
    {
        // lim_{x -> 0} f(x)
        EquationLowerLimit name = MathBuilder.Below(EquationFunctionName.Lim.ToText(), "x→0");
        EquationFunction limit = MathBuilder.Function(name, "f(x)");

        const string Expected =
            "<m:func><m:fName><m:limLow><m:e><m:r><m:rPr><m:sty m:val=\"p\"/></m:rPr><m:t>lim</m:t></m:r></m:e><m:lim><m:r><m:t>x→0</m:t></m:r></m:lim></m:limLow></m:fName>"
            + "<m:e><m:r><m:t>f(x)</m:t></m:r></m:e></m:func>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(limit));
    }

    [TestMethod]
    public void FunctionOverload_WithAnUndefinedName_ThrowsBeforeTheArgumentMoves()
    {
        EquationRun owned = new("x");
        EquationZone holder = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Function((EquationFunctionName)99, owned));

        Assert.AreSame(holder, owned.Parent);
    }

    [TestMethod]
    public void FunctionOverload_RefusesAnAttachedArgument()
    {
        EquationRun owned = new("x");
        _ = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Function(EquationFunctionName.Cos, owned));
    }
}
