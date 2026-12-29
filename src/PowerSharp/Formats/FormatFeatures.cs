// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats;

/// <summary>
/// The formats that a program can leave out (T35.08.05, NFR-NFR-141). The readers are chosen by the content of a file, so every program that loads
/// a presentation contains all of them, unless its project says that it never meets a format:
/// <c>&lt;RuntimeHostConfigurationOption Include="PowerSharp.Formats.Ppt.IsSupported" Value="false" Trim="true" /&gt;</c>.
/// </summary>
/// <remarks>
/// With <c>Trim="true"</c> the trimmer and the NativeAOT compiler take the value as a constant and leave the code of the format out. Loading or
/// saving the format then throws <see cref="UnsupportedFormatException"/>, with and without trimming.
/// </remarks>
internal static class FormatFeatures
{
    internal const string PptSwitchName = "PowerSharp.Formats.Ppt.IsSupported";
    internal const string OdfSwitchName = "PowerSharp.Formats.Odf.IsSupported";

    /// <summary>Gets a value indicating whether the binary PowerPoint formats are part of the program; <see langword="true"/> by default.</summary>
    [FeatureSwitchDefinition(PptSwitchName)]
    internal static bool IsPptSupported => !AppContext.TryGetSwitch(PptSwitchName, out bool isSupported) || isSupported;

    /// <summary>Gets a value indicating whether the OpenDocument formats are part of the program; <see langword="true"/> by default.</summary>
    [FeatureSwitchDefinition(OdfSwitchName)]
    internal static bool IsOdfSupported => !AppContext.TryGetSwitch(OdfSwitchName, out bool isSupported) || isSupported;

    /// <summary>Returns the name of the switch that leaves a format out of this program, or <see langword="null"/> when none does.</summary>
    /// <param name="format">The format.</param>
    internal static string? SwitchThatLeavesOut(DocumentFormat format)
    {
        return format switch
        {
            DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot when !IsPptSupported => PptSwitchName,
            DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp when !IsOdfSupported => OdfSwitchName,
            _ => null,
        };
    }
}
