// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Conversion;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// The decks for the open check in PowerPoint are valid and load without a repair. PowerPoint itself is not needed;
/// <see cref="PowerPointDecks"/> hands the decks to a run in it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-PPTX-003")]
public sealed class FeatureDeckTests
{
    /// <summary>Gets the names of the decks.</summary>
    public static IEnumerable<string> Names => FeatureDecks.Names;

    [TestMethod]
    [DynamicData(nameof(Names))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void FeatureDeck_IsValid_AndLoadsWithoutARepair(string name)
    {
        byte[] content = FeatureDecks.Build(name);
        PowerPointDecks.Write("features", name + ".pptx", content);
        _ = SchemaAssert.RequireSchemas();
        string[] faults = [.. OutputValidators.PackageFindings(PrintedChartSchema.Convert(StrictChartPercentages.ToSchemaForm(content))).Select(static finding => finding.ToString())];
        Assert.IsEmpty(faults, string.Join('\n', faults));
        Assert.IsEmpty(StrictChartPercentages.FindRefused(content));
        using var loaded = Presentation.Load(content);
        Assert.IsEmpty(loaded.LoadReport.Repairs);
    }
}
