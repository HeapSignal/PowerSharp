// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-007")]
public sealed class TimeBudgetTests
{
    [TestMethod]
    public void Limit_OnAComputerOfAPerson_IsTheBudget()
    {
        Assert.AreEqual(TimeSpan.FromMilliseconds(40), TimeBudget.Limit(TimeSpan.FromMilliseconds(40), 4, static _ => null));
    }

    [TestMethod]
    public void Limit_InContinuousIntegration_IsTheMultiple()
    {
        Assert.AreEqual(TimeSpan.FromMilliseconds(160), TimeBudget.Limit(TimeSpan.FromMilliseconds(40), 4, static name => name == "CI" ? "true" : null));
    }

    [TestMethod]
    public void Limit_FactorBelowOne_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => TimeBudget.Limit(TimeSpan.FromSeconds(1), 0, static _ => null));
    }
}
