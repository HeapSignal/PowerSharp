// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual.Equations;

/// <summary>
/// The 226 equations of the corpus beside PowerPoint's pictures of them, each alone (T19.21.01). They are in Cambria Math, which comes with Office, so the comparison runs on a computer that has it. The
/// step <c>visual-corpus</c> of <c>eng/windows/Run-WindowsTasks.ps1</c> makes the pictures, <c>&lt;deck&gt;/slide&lt;n&gt;.png</c>, and runs this test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-MTH-008")]
public sealed class MathVisualTests
{
    public static IEnumerable<string> Decks => ["math-structures-1", "math-structures-2", "math-structures-3"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Decks))]
    public void Equations_LookAsInPowerPoint(string name)
    {
        using var pictures = ReferencePictures.Open("math", "visual-corpus");
        MathCalibrationTests.AssertMathFont();
        CorpusFile file = CorpusApi.Default.Get("team-authored/" + name);
        if (!file.IsCached)
        {
            Assert.Inconclusive($"{file.Id} is not in the corpus cache.");
        }

        var fixture = new VisualFixture(name, "Math", () => Presentation.Load(file.ReadAllBytes()), 0.95) { Scope = ScoreScope.Shape, Margin = 4, HasExpectedPictures = false };
        using Presentation deck = fixture.Create();
        fixture.AssertFonts(deck, deck.Slides.Count);
        List<VisualFixture.Score> scores = [];
        for (int number = 1; number <= deck.Slides.Count; number++)
        {
            byte[] png = pictures.Read($"{name}/slide{number}.png") ?? throw new AssertFailedException($"There is no picture of {name}, slide {number}.");
            RgbaImage expected = ExpectedPictures.Decode(png);
            scores.AddRange(fixture.Compare(deck, number, expected, ReferenceRun.Render(deck.Slides[number - 1], new RenderOptions { Fonts = InstalledFonts.Options }, expected.Width, expected.Height)));
        }

        IReadOnlyList<string> faults = fixture.Faults(scores, out string report);
        TestContext.WriteLine(report);
        Assert.IsEmpty(faults, report);
    }
}
