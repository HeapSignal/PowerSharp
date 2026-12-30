// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Picture fills and lines beside the pictures of PowerPoint, each shape alone (T10.23.03).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class PictureFillLineVisualTests
{
    public TestContext TestContext { get; set; } = null!;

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
}
