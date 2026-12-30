// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Visual.Shapes;

/// <summary>The pictures of PowerPoint have every tile of the preset deck (T09.23.01).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SHP-008")]
public sealed class PresetReferenceManifestTests
{
    [TestMethod]
    public void EveryTile_IsInAPictureOfPowerPoint()
    {
        ReferenceManifest.AssertHasEveryShape(PresetReferenceTests.Fixture);
    }
}
