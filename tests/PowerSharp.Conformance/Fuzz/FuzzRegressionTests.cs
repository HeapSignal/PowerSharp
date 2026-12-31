// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz;
using PowerSharp.Fuzz.Regressions;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Fuzz;

/// <summary>
/// The regression inputs of <c>fuzz/regressions/&lt;target&gt;/</c> in the PR suite (T36.06.08, FR-TST-215): every fixed fuzz finding is
/// an input that runs against its target again with the oracle of FR-TST-213, so a fixed bug cannot come back unnoticed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
public sealed class FuzzRegressionTests
{
    private static RegressionCorpus OpenCorpus()
    {
        string? root = RegressionCorpus.FindDefaultRoot();
        Assert.IsNotNull(root, "fuzz/regressions was not found above " + AppContext.BaseDirectory + ".");
        return new RegressionCorpus(root);
    }

    /// <summary>The inputs, one test each, so that the time limit is that of one input. The other test finds a folder that is no target and what is no input.</summary>
    public static IEnumerable<string> Inputs => OpenCorpus().Scan().Inputs.Select(static input => input.Id);

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)] // The oracle has the limit of ten seconds for a run; the test runs its input more than once, and the first time compiles the target.
    [DynamicData(nameof(Inputs))]
    [Requirement("FR-TST-215")]
    public void RegressionInputs_EveryInputPassesTheOracleForItsTarget(string id)
    {
        RegressionInput input = OpenCorpus().Scan().Inputs.Single(input => string.Equals(input.Id, id, StringComparison.Ordinal));
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(input.Target, out IFuzzTarget? target), id + ": no target has the name of the folder.");

        var result = new RegressionResult(input, Engine.RunInput(target, input.Content.Span, new Oracle()));

        Assert.IsTrue(result.Passed, "A fixed fuzz finding came back: " + id + ": " + result.Failure);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void RegressionInputs_EveryFolderNamesARegisteredTarget_AndNothingStrayIsThere()
    {
        RegressionScan scan = OpenCorpus().Scan();
        var registry = TargetRegistry.CreateDefault();

        Assert.IsEmpty(scan.Problems, string.Join('\n', scan.Problems));
        string[] unknown = [.. scan.Inputs.Select(static input => input.Target).Distinct(StringComparer.Ordinal).Where(target => !registry.TryGet(target, out _))];
        Assert.IsEmpty(unknown, "Regression inputs of targets that are not registered: " + string.Join(", ", unknown));
    }
}
