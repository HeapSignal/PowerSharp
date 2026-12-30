// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>The formatting decks have pictures of PowerPoint with every one of their shapes (T10.23.01).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-FMT-003")]
[Requirement("TR-FMT-005")]
[Requirement("TR-FMT-006")]
[Requirement("TR-FMT-008")]
public sealed class FormattingReferencePictureTests
{
    [TestMethod]
    [DataRow("gradients")]
    [DataRow("picture-fills")]
    [DataRow("lines")]
    [DataRow("effects")]
    public void EveryShape_IsInAPictureOfPowerPoint(string name)
    {
        VisualFixture[] decks = [FormattingReferenceDecks.Gradients, FormattingReferenceDecks.PictureFills, FormattingReferenceDecks.Lines, FormattingReferenceDecks.Effects];
        // PowerPoint draws nothing for tiles with a negative scale.
        string[] blank = name == "picture-fills" ? ["offset 0 0 scale -50 50"] : [];
        ReferenceManifest.AssertHasEveryShape(decks.Single(deck => deck.Name == name), blank);
    }
}
