// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Conversion;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// The acceptance of the default template (T07.12.05, TR-DOM-010): a deck with one slide for each default layout is valid against the schemas and loads without a repair.
/// <c>docs/testing/manual/default-template.md</c> has the record of opening it in other programs; <see cref="PowerPointDecks"/> hands the deck out.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-DOM-010")]
public sealed class DefaultTemplateAcceptanceTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void DeckWithEveryDefaultLayout_IsValid()
    {
        byte[] content = FeatureDecks.Build("layouts");

        using var loaded = Presentation.Load(content);
        Assert.IsEmpty(loaded.LoadReport.Repairs);
        CollectionAssert.AreEquivalent(loaded.Masters.SelectMany(static master => master.Layouts).Select(static layout => layout.Name).ToArray(), loaded.Slides.Select(static slide => slide.Layout!.Name).ToArray());
        _ = SchemaAssert.RequireSchemas();
        Assert.IsEmpty(OutputValidators.PackageFindings(content));
    }
}
