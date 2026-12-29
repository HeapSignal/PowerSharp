// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.EquationDecks;

/// <summary>What is written for the math corpus is valid against the schemas of ECMA-376 and of the Office extensions (T19.20.03, TR-MTH-003).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-MTH-003")]
public sealed class MathSchemaTests
{
    public static IEnumerable<string> Files()
    {
        return MathDecks.Corpus.Ids();
    }

    /// <summary>Compiles the schemas, so that they do not count against the time limit of the first file.</summary>
    [ClassInitialize]
    public static void CompileSchemas(TestContext context)
    {
        FeatureCorpus.CompileSchemas();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void Save_FileOfTheCorpus_IsValid(string id)
    {
        MathDecks.Corpus.AssertSchema(id);
    }

    // Math that the library makes, from every way in, next to the math that a file brings.
    [TestMethod]
    [DataRow("\\frac{-b\\pm\\sqrt{b^2-4ac}}{2a}")]
    [DataRow("\\sum_{i=0}^{n}x_i^2+\\int_0^1 f(x)\\,dx")]
    [DataRow("\\begin{pmatrix}1&2\\\\3&4\\end{pmatrix}=\\left[\\hat{a}\\right]")]
    [DataRow("\\lim_{n\\to\\infty}\\sqrt[3]{\\overline{x}}\\ \\text{if}\\ \\mathbb{R}")]
    public void Save_MathFromTheBuilder_IsValid(string latex)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        var item = EquationItem.FromLatex(latex);
        var bounds = new Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(400), Length.FromPoints(100));
        slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, bounds, "x").TextBody!.Paragraphs[0].InsertItem(0, item);
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);

        using (var zip = new ZipArchive(new MemoryStream(output.ToArray())))
        using (var reader = new StreamReader(zip.GetEntry("ppt/slides/slide1.xml")!.Open()))
        {
            Assert.Contains("oMath", reader.ReadToEnd());
        }

        SchemaAssert.Valid(output.ToArray(), sets, latex);
    }
}
