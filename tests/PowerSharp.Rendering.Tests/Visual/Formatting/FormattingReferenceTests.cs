// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Gradients, picture fills, lines and effects beside the pictures of PowerPoint (T10.23.01).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class FormattingReferenceTests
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
    [Requirement("TR-FMT-005")]
    public void PictureFills_LookAsInPowerPoint()
    {
        FormattingReferenceDecks.PictureFills.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-FMT-006")]
    public void Lines_LookAsInPowerPoint()
    {
        FormattingReferenceDecks.Lines.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-FMT-008")]
    public void Effects_LookAsInPowerPoint()
    {
        FormattingReferenceDecks.Effects.AssertLooksAsInPowerPoint(TestContext);
    }
}
