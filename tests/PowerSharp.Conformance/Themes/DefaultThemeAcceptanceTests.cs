// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Conversion;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Themes;

/// <summary>
/// The acceptance of the default theme (T08.11.02): a new deck with it and one with its dark variant are valid against the schemas and load without a repair.
/// <c>docs/testing/manual/default-theme.md</c> has the record of opening them in PowerPoint; <see cref="PowerPointDecks"/> hands the decks out.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
public sealed class DefaultThemeAcceptanceTests
{
    [TestMethod]
    [DataRow("layouts")]
    [DataRow("layouts-dark")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void NewDeckWithTheDefaultTheme_IsValid(string deck)
    {
        byte[] content = FeatureDecks.Build(deck);

        using var loaded = Presentation.Load(content);
        Assert.IsEmpty(loaded.LoadReport.Repairs);
        _ = SchemaAssert.RequireSchemas();
        Assert.IsEmpty(OutputValidators.PackageFindings(content));
    }
}
