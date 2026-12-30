// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the target of the strokes that PPT files keep (T22.28.03, FR-PPT-157): the seeds are read, and damaged streams end with a reason.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-157")]
public sealed class IsfTargetTests
{
    [TestMethod]
    public void Seeds_AreRead_AndDamagedInputsPassTheOracle()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("isf", out IFuzzTarget? target), "The target 'isf' is not registered.");
        Assert.HasCount(2, target.Seeds);
        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            FuzzExecution whole = Engine.RunInput(target, seed.ToArray());
            Assert.IsNull(whole.Verdict.Primary, whole.Verdict.Primary?.Message);
            Assert.AreEqual(TextInput.Ok, whole.Result.Outcome);

            for (int length = 0; length < seed.Length; length++)
            {
                FuzzExecution cut = Engine.RunInput(target, seed[..length].ToArray());
                Assert.IsNull(cut.Verdict.Primary, cut.Verdict.Primary?.Message);
                Assert.AreNotEqual(TextInput.Ok, cut.Result.Outcome);
            }
        }
    }
}
