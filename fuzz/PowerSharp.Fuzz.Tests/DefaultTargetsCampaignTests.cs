// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// A short campaign of every registered target (FR-TST-218). Each target is a test with a time limit of its own, because all of them take minutes of one
/// processor. The tests of one class run one after another, so the targets are divided among classes, which run side by side.
/// </summary>
internal static class ShortCampaign
{
    /// <summary>The number of classes that share the targets.</summary>
    internal const int Groups = 4;

    internal static IEnumerable<object[]> TargetsOf(int group)
    {
        return TargetRegistry.CreateDefault().Targets.Where((_, index) => index % Groups == group).Select(static target => new object[] { target.Name });
    }

    /// <summary>A small, fixed-seed version of the smoke run: the target accepts the mutated inputs of 500 steps without a finding.</summary>
    internal static void Run(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static finding => $"{finding.Kind} {finding.Signature}: {finding.Message}")));
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, $"{name} found no new behaviour in 500 inputs.");
    }
}

/// <summary>The four classes below have every registered target once.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DefaultTargetsCampaignTests
{
    [TestMethod]
    [Requirement("FR-TST-218")]
    public void Classes_HaveEveryRegisteredTargetOnce()
    {
        IEnumerable<object[]> rows = [.. DefaultTargetsCampaign1Tests.Targets, .. DefaultTargetsCampaign2Tests.Targets, .. DefaultTargetsCampaign3Tests.Targets, .. DefaultTargetsCampaign4Tests.Targets];

        CollectionAssert.AreEquivalent(TargetRegistry.CreateDefault().Targets.Select(static target => target.Name).ToArray(), rows.Select(static row => (string)row[0]).ToArray());
    }
}

/// <summary>The first quarter of the targets.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[TestCategory(TestCategories.Fuzz)]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-TST-218")]
public sealed class DefaultTargetsCampaign1Tests
{
    /// <summary>Gets the names of the targets.</summary>
    public static IEnumerable<object[]> Targets => ShortCampaign.TargetsOf(0);

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Targets))]
    public void Target_ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        ShortCampaign.Run(name);
    }
}

/// <summary>The second quarter of the targets.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[TestCategory(TestCategories.Fuzz)]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-TST-218")]
public sealed class DefaultTargetsCampaign2Tests
{
    /// <summary>Gets the names of the targets.</summary>
    public static IEnumerable<object[]> Targets => ShortCampaign.TargetsOf(1);

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Targets))]
    public void Target_ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        ShortCampaign.Run(name);
    }
}

/// <summary>The third quarter of the targets.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[TestCategory(TestCategories.Fuzz)]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-TST-218")]
public sealed class DefaultTargetsCampaign3Tests
{
    /// <summary>Gets the names of the targets.</summary>
    public static IEnumerable<object[]> Targets => ShortCampaign.TargetsOf(2);

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Targets))]
    public void Target_ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        ShortCampaign.Run(name);
    }
}

/// <summary>The last quarter of the targets.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[TestCategory(TestCategories.Fuzz)]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-TST-218")]
public sealed class DefaultTargetsCampaign4Tests
{
    /// <summary>Gets the names of the targets.</summary>
    public static IEnumerable<object[]> Targets => ShortCampaign.TargetsOf(3);

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Targets))]
    public void Target_ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        ShortCampaign.Run(name);
    }
}
