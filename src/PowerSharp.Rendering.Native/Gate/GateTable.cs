// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Rendering.Native.Gate;

/// <summary>A platform the gate enables: the RID and the <c>PS_CPU_*</c> bits the CPU must have.</summary>
internal readonly record struct GateEntry(string Rid, ulong RequiredCpuFeatures);

/// <summary>The gate decisions of this package version (spec 26 section 4.7).</summary>
internal static class GateTable
{
    /// <summary>The platforms of <c>NativeDefaults.g.cs</c>, which the gate of a release writes (spec 35 section 6.4). Empty until it ran, so <c>Auto</c> stays managed.</summary>
    internal static IReadOnlyList<GateEntry> Entries => NativeDefaults.Entries;

    internal static bool IsEnabled(IReadOnlyList<GateEntry> entries, string rid, ulong cpuFeatures)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].Rid, rid, StringComparison.Ordinal) && (cpuFeatures & entries[i].RequiredCpuFeatures) == entries[i].RequiredCpuFeatures)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Says why <see cref="IsEnabled"/> is <see langword="false"/>, for PS2605 (T26.15.03).</summary>
    internal static string Explain(IReadOnlyList<GateEntry> entries, string rid, ulong cpuFeatures)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].Rid, rid, StringComparison.Ordinal))
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"RID {rid} needs the processor features 0x{entries[i].RequiredCpuFeatures:x}, and 0x{cpuFeatures:x} were found.");
            }
        }

        return string.Create(CultureInfo.InvariantCulture, $"RID {rid} has no gate result; the processor features are 0x{cpuFeatures:x}.");
    }
}
