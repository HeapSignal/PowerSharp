// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Lint.Equations.Fixtures;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Agent.Lint.Equations;

/// <summary>
/// The math rules of the core on saved files: a fault is found, its fix clears it, and both are true after the deck is saved and read again (T19.19.03). PSL1901 and PSL1904 need layout;
/// their fixtures are in <c>MathLayoutRuleTests</c> of PowerSharp.Rendering.Tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MTH-010")]
[Requirement("FR-MTH-407")]
public sealed class MathLintFixtureTests
{
    public static IEnumerable<string> Rules => MathLintFixtures.Faults.Keys;

    [TestMethod]
    [DynamicData(nameof(Rules))]
    public void AFault_IsFoundAndItsFixClearsIt(string rule)
    {
        using Presentation made = MathLintFixtures.Faults[rule]();
        using var deck = Presentation.Load(BindingDecks.Save(made));
        LintFinding finding = Findings(deck, rule).Single();
        Assert.IsNotEmpty(finding.SuggestedOps);

        ApplyResult result = deck.Apply([.. finding.SuggestedOps], ApplyOptions.Default);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsEmpty(Findings(deck, rule));
        using var reloaded = Presentation.Load(BindingDecks.Save(deck));
        Assert.IsEmpty(Findings(reloaded, rule));
    }

    [TestMethod]
    [DynamicData(nameof(Rules))]
    public void ADeckThatComesClose_HasNoFinding(string rule)
    {
        using Presentation made = MathLintFixtures.Clean[rule]();
        using var deck = Presentation.Load(BindingDecks.Save(made));

        Assert.IsEmpty(Findings(deck, rule));
    }

    private static LintFinding[] Findings(Presentation deck, string rule)
    {
        return [.. new DeckLinter().Lint(deck).Findings.Where(finding => finding.RuleId == rule)];
    }
}
