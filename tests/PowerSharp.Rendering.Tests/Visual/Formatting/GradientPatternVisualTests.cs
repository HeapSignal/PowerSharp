// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Gradients and patterns beside the pictures of PowerPoint, each shape alone (T10.23.02).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class GradientPatternVisualTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-FMT-003")]
    public void Gradients_LookAsInPowerPoint()
    {
        FormattingReferenceDecks.Gradients.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-FMT-004")]
    public void Patterns_LookAsInPowerPoint()
    {
        FormattingReferenceDecks.Patterns.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-FMT-004")]
    public void PatternsAt300DotsAnInch_LookAsInPowerPoint()
    {
        FormattingReferenceDecks.PatternsLarge.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Requirement("TR-FMT-004")]
    public void TheDeck_HasEveryPattern()
    {
        using Presentation deck = FormattingReferenceDecks.Patterns.Load();

        PresetPattern?[] patterns = [.. VisualFixture.Shapes(deck, 1).Select(static shape => ((PatternFill)((VectorShape)shape).Format.Fill!).Pattern)];

        CollectionAssert.AreEquivalent(Enum.GetValues<PresetPattern>().Where(static preset => preset != PresetPattern.Unknown).Cast<PresetPattern?>().ToArray(), patterns);
        Assert.HasCount(54, patterns);
    }
}
