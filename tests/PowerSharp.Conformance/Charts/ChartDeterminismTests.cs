// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// New and edited charts give the same bytes in every run (T16.02.06): twice in a process, in processes with another culture, time zone and hash seed, with invariant globalization (this process) and without it (the
/// child processes). <see cref="DeterminismHashTests"/> writes the hashes that the nightly job compares between the systems.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-006")]
[Requirement("SR-CHM-137")]
public sealed class ChartDeterminismTests
{
    private static readonly DeterminismSubject s_subject = new("charts", ChartEdits.Run);

    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void EditedCharts_AreTheSameInEveryRun()
    {
        Assert.IsNull(DeterminismHarness.Run(s_subject, Inputs()));
    }

    // Thai has another calendar, and Persian another decimal separator than the harness's Turkish.
    [TestMethod]
    [DataRow("th-TH", "America/St_Johns")]
    [DataRow("fa-IR", "Asia/Kathmandu")]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void EditedCharts_AreTheSameInOtherCultures(string culture, string zone)
    {
        (string Name, byte[] Data)[] inputs = Inputs();

        IReadOnlyList<byte[]> outputs = DeterminismHarness.RunInChild(s_subject, inputs, EnvironmentVariation.Altered with { Culture = culture, TimeZone = zone });

        for (int index = 0; index < inputs.Length; index++)
        {
            Assert.IsNull(DeterminismHarness.Describe(ChartEdits.Run(inputs[index].Data), outputs[index]), inputs[index].Name);
        }
    }

    /// <summary>Gives each edited deck with its name, for the comparison between the systems.</summary>
    internal static IEnumerable<(string Name, byte[] Data)> Decks()
    {
        return ChartEdits.All.Select(static edit => ("charts/" + edit.Key, edit.Value()));
    }

    private static (string Name, byte[] Data)[] Inputs()
    {
        return [.. ChartEdits.All.Keys.Select(static name => (name, Encoding.UTF8.GetBytes(name)))];
    }
}
