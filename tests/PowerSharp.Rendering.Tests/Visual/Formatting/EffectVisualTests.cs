// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Each effect over its parameters beside the pictures of PowerPoint (T10.23.04). Lists of more than one effect are the matter of <see cref="EffectCompositionStudy"/>.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class EffectVisualTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-FMT-008")]
    public void Effects_LookAsInPowerPoint()
    {
        FormattingReferenceDecks.Effects.AssertLooksAsInPowerPoint(TestContext);
    }
}
