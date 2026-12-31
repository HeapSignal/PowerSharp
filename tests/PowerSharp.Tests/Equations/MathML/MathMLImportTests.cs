// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>
/// Tests of the MathML import (T19.10.02, FR-MTH-144): what the writer writes reads back to the same MathML in both profiles, and MathML
/// of other tools maps to the structures of chapter 19 section 6.5.1.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-144")]
public sealed class MathMLImportTests
{
    [TestMethod]
    [DataRow(@"a+2")]
    [DataRow(@"\frac{a}{2}")]
    [DataRow(@"\binom{n}{k}")]
    [DataRow(@"\sqrt{x}+\sqrt[3]{y}")]
    [DataRow(@"x_i+x^2+x_i^2+{}_a^b x")]
    [DataRow(@"\sum_{i=1}^{n}{i}+\int_{0}{x}+\prod{y}")]
    [DataRow(@"\int\limits_0^1{x}")]
    [DataRow(@"\overline{a}\underline{b}")]
    [DataRow(@"\hat{x}\vec{y}\tilde{z}\dot{a}\ddot{b}\bar{c}")]
    [DataRow(@"\underbrace{a}_{t}\overbrace{b}^{u}")]
    [DataRow(@"\overset{a}{b}\underset{c}{d}")]
    [DataRow(@"\begin{matrix}1&2\\3&4\end{matrix}")]
    [DataRow(@"\begin{array}{lr}1&2\end{array}")]
    [DataRow(@"\left(a\middle|b\right]+\left\{x\right.")]
    [DataRow(@"\sin x+\lim_{n\to0}{y}+\log_2{z}")]
    [DataRow(@"\boxed{x}\cancel{y}\bcancel{z}\xcancel{w}")]
    [DataRow(@"\phantom{x}\hphantom{y}\vphantom{z}\smash{a}\smash[t]{b}")]
    [DataRow(@"a\,b\:c\;d\quad e")]
    [DataRow(@"\text{if }x\mathbf{v}\mathbb{R}\mathrm{d}\operatorname{tr}{A}")]
    [DataRow(@"\begin{aligned}a&=b\\c&=d\end{aligned}")]
    public void WhatIsWritten_ReadsBackToTheSameMathML(string latex)
    {
        MathContent content = MathConverter.ParseLatex(latex, false);
        foreach (MathMLProfile profile in new[] { MathMLProfile.Core, MathMLProfile.Full })
        {
            var options = new MathMLWriteOptions(profile, IncludeLatexAnnotation: false);
            string mathml = MathConverter.ToMathML(content, options);

            MathContent read = MathConverter.ParseMathML(mathml);

            Assert.AreEqual(mathml, MathConverter.ToMathML(read, options), profile.ToString());
        }
    }

    [TestMethod]
    public void DisplayMath_WithSeveralZonesAndTheAnnotation_ReadsBack()
    {
        var paragraph = new EquationParagraph();
        paragraph.Zones[0].Add(new EquationRun("a"));
        var second = new EquationZone();
        second.Add(new EquationRun("b"));
        paragraph.AddZone(second);

        var read = (EquationParagraph)MathConverter.ParseMathML(MathConverter.ToMathML(paragraph));

        Assert.HasCount(2, read.Zones);
        Assert.AreEqual("b", ((EquationRun)read.Zones[1].Nodes[0]).Text);
    }

    [TestMethod]
    public void MathMLOfOtherTools_MapsToTheStructures()
    {
        // mfenced, mstyle, semantics, a large operator with its body as the next sibling, a function by U+2061, an accent by entity.
        const string Source = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\" display=\"block\"><semantics><mrow>"
            + "<mfenced open=\"[\" close=\"]\"><mi>a</mi><mi>b</mi></mfenced>"
            + "<mstyle mathvariant=\"bold\"><mi>v</mi></mstyle>"
            + "<munderover><mo>&sum;</mo><mi>i</mi><mi>n</mi></munderover><mi>x</mi>"
            + "<mi>f</mi><mo>&ApplyFunction;</mo><mrow><mi>y</mi></mrow>"
            + "<mover accent=\"true\"><mi>z</mi><mo>&rarr;</mo></mover>"
            + "</mrow><annotation encoding=\"application/x-tex\">ignored</annotation></semantics></math>";

        var content = (EquationParagraph)MathConverter.ParseMathML(Source);

        Assert.AreEqual(
            @"\left[a,b\right]\mathbf{v}\sum_{i}^{n}{x}\operatorname{f}{y}\vec{z}",
            MathConverter.ToLatex(content));
    }

    [TestMethod]
    public void FromMathML_MakesAnItem()
    {
        var item = EquationItem.FromMathML("<math display=\"block\"><mfrac><mn>1</mn><mn>2</mn></mfrac></math>");

        Assert.IsTrue(item.IsDisplay);
        Assert.AreEqual(@"\frac{1}{2}", item.ToLatex());
    }

    // The fences of MathML are ordinary operators: only a pair around the whole row, or one without a partner, makes a delimiter of the row.
    [TestMethod]
    [DataRow("f(x)", "f(x)")]
    [DataRow("(a)+(b)", "(a)+(b)")]
    [DataRow("(x)+1", "(x)+1")]
    [DataRow("a)(b)", "a)(b)")]
    [DataRow("(a+b)", @"\left(a+b\right)")]
    [DataRow("(f(x))", @"\left(f(x)\right)")]
    [DataRow("[a)", @"\left[a\right)")]
    [DataRow("{a", @"\left\{a\right.")]
    [DataRow("a]", @"\left.a\right]")]
    public void ARowWithFences_IsADelimiterOnlyWhenTheyEncloseIt(string row, string expected)
    {
        string tokens = string.Concat(row.Select(static c => char.IsLetter(c) ? "<mi>" + c + "</mi>" : char.IsDigit(c) ? "<mn>" + c + "</mn>" : "<mo>" + c + "</mo>"));

        Assert.AreEqual(expected, EquationItem.FromMathML("<math><mrow>" + tokens + "</mrow></math>").ToLatex());
        Assert.AreEqual(expected, EquationItem.FromMathML(EquationItem.FromLatex(expected).ToMathML()).ToLatex());
    }

    [TestMethod]
    [DataRow(@"\begin{aligned}a&=b\\&=c\end{aligned}")]
    [DataRow(@"\begin{aligned}&a\\b&=c\end{aligned}")]
    public void ARowThatBeginsAtTheAlignmentPoint_KeepsIt(string latex)
    {
        Assert.AreEqual(latex, EquationItem.FromMathML(EquationItem.FromLatex(latex).ToMathML()).ToLatex());
    }

    [TestMethod]
    public void BarsMarkedAsFences_BelongToThePairTheyStandIn()
    {
        const string Bar = "<mo fence=\"true\">|</mo>";

        Assert.AreEqual(@"\left|x\right|", EquationItem.FromMathML("<math><mrow>" + Bar + "<mi>x</mi>" + Bar + "</mrow></math>").ToLatex());
        Assert.AreEqual("|x|+|y|", EquationItem.FromMathML("<math><mrow>" + Bar + "<mi>x</mi>" + Bar + "<mo>+</mo>" + Bar + "<mi>y</mi>" + Bar + "</mrow></math>").ToLatex());
    }
}
