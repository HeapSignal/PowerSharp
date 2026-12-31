// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Conversion;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>What the writer makes of odd content and of edits after edits is valid, whole and loads again without a repair (TR-PPTX-003).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-PPTX-003")]
public sealed class StressDeckTests
{
    /// <summary>Gets the names of the decks.</summary>
    public static IEnumerable<string> Names => StressDecks.Names;

    [TestMethod]
    [DynamicData(nameof(Names))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void StressDeck_IsWhole_AndLoadsWithoutARepair(string name)
    {
        byte[] content = StressDecks.Build(name);
        PowerPointDecks.Write("stress", name + ".pptx", content);

        IReadOnlyList<string> faults = PackageIntegrity.Find(content);
        Assert.IsEmpty(faults, $"{faults.Count} faults:\n{string.Join('\n', faults.Take(40))}");
        using (var loaded = Presentation.Load(content))
        {
            Assert.IsEmpty(loaded.LoadReport.Repairs);
        }

        _ = SchemaAssert.RequireSchemas();
        string[] findings = [.. OutputValidators.PackageFindings(PrintedChartSchema.Convert(content)).Where(static finding => !IsFormulaOfHiddenSeries(finding) && !IsMonikerWithoutSchema(finding)).Select(static finding => finding.ToString())];
        Assert.IsEmpty(findings, $"{findings.Length} schema errors:\n{string.Join('\n', findings.Take(25))}");
    }

    // Office writes the reference of a series that a filter hides without c:f and with the extension list in its place.
    private static bool IsFormulaOfHiddenSeries(SchemaFinding finding)
    {
        return finding.RuleId == SchemaValidator.ExtensionRule && finding.Path.Contains("/c15:ser[1]/", StringComparison.Ordinal) && finding.Path.EndsWith("Ref[1]/c:extLst[1]", StringComparison.Ordinal);
    }

    // The published schema has a strict wildcard for the monikers in the anchor of a comment and declares no element for them (see OutputValidators.PackageFindings); CommentMonikerMapperTests checks
    // their form.
    private static bool IsMonikerWithoutSchema(SchemaFinding finding)
    {
        return finding.RuleId == SchemaValidator.ExtensionRule
            && (finding.Path.Contains("/ac:deMkLst[1]/", StringComparison.Ordinal) || finding.Path.Contains("/ac:txMkLst[1]/", StringComparison.Ordinal))
            && finding.Message.Contains("/2013/main/command:", StringComparison.Ordinal)
            && finding.Message.EndsWith("element is not declared.", StringComparison.Ordinal);
    }
}
