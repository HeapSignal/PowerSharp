// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Reflection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>The helpers of those who write a format are public, and an editor lists them only under the advanced members.</summary>
[TestClass]
[Requirement("IR-DIA-003")]
public sealed class FormatHelperVisibilityTests
{
    [TestMethod]
    [DataRow(typeof(DiagnosticsReporter))]
    [DataRow(typeof(ResourceBudget))]
    [DataRow(typeof(ProgressReporter))]
    [DataRow(typeof(CancellationCheckpoint))]
    [DataRow(typeof(LimitedReadStream))]
    [DataRow(typeof(DecompressionMonitorStream))]
    public void TheHelpersOfFormatImplementers_AreAdvanced(Type type)
    {
        Assert.IsTrue(type.IsPublic);
        Assert.AreEqual(EditorBrowsableState.Advanced, type.GetCustomAttribute<EditorBrowsableAttribute>()?.State);
    }
}
