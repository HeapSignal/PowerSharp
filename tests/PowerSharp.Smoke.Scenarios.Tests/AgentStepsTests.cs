// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Smoke.Scenarios.Steps;
using PowerSharp.Testing;

namespace PowerSharp.Smoke.Scenarios.Tests;

/// <summary>Runs the steps of the agent interface under JIT, without the rest of the scenario (T02.04.04, T38.14.03, FR-PLT-062).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-PLT-062")]
public sealed class AgentStepsTests
{
    private static readonly string[] s_expected = ["describe", "apply", "lint", "schemas", "refs", "aliases", "undo"];

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Steps_AllPass_InTheirOrder()
    {
        var host = new RecordingHost(Path.GetTempPath());

        bool passed = new SmokeScenario(AgentSteps.CreateAll()).Run(host);

        Assert.IsTrue(passed, string.Join('\n', host.Lines));
        string[] steps = [.. host.Lines.Where(static line => line.Contains(" PASS ", StringComparison.Ordinal)).Select(static line => line.Split(' ')[1])];
        CollectionAssert.AreEqual(s_expected, steps, string.Join('\n', host.Lines));
    }

    [TestMethod]
    public void DefaultScenario_HasTheStepsToo()
    {
        CollectionAssert.IsSubsetOf(s_expected, SmokeScenario.CreateDefault().Steps.Select(static step => step.Name).ToArray());
    }
}
