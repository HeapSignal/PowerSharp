// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// Tells a test which globalization mode the run uses (FR-TST-008). Test projects run with
/// <c>InvariantGlobalization</c> on; the configuration <c>InvariantGlobalizationOff</c> (see
/// <c>tests/Directory.Build.props</c>) runs them with it off, so that the culture matrix of chapter 04 meets the
/// real ICU or NLS culture data.
/// </summary>
public static class TestGlobalization
{
    private const string InvariantSwitch = "System.Globalization.Invariant";
    private const string InvariantVariable = "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT";

    /// <summary>Gets a value indicating whether the runtime of this test run uses invariant globalization (culture data is not available).</summary>
    public static bool IsInvariant { get; } = ReadInvariantSwitch();

    /// <summary>
    /// Marks a test that compares the mode of the run with the one the project was built for as inconclusive when the environment decides. The runtime prefers the variable
    /// <c>DOTNET_SYSTEM_GLOBALIZATION_INVARIANT</c> to the setting of the project, and the Alpine images of the .NET SDK set it to false.
    /// </summary>
    /// <exception cref="AssertInconclusiveException">The variable is set.</exception>
    public static void RequireProjectSetting()
    {
        if (ReadVariable() is { } value)
        {
            Assert.Inconclusive($"The environment sets {InvariantVariable} to {value}, which takes the place of the setting of the project.");
        }
    }

    /// <summary>
    /// Marks a culture-matrix test as inconclusive when the run is invariant, because it needs culture data.
    /// Call it first; the test then only does its work in the <c>InvariantGlobalizationOff</c> configuration.
    /// </summary>
    /// <exception cref="AssertInconclusiveException">The run uses invariant globalization.</exception>
    public static void RequireCultureData()
    {
        if (IsInvariant)
        {
            Assert.Inconclusive("The test needs culture data; run it with the InvariantGlobalizationOff configuration.");
        }
    }

    private static bool ReadInvariantSwitch()
    {
        return ReadVariable() ?? (AppContext.TryGetSwitch(InvariantSwitch, out bool enabled) && enabled);
    }

    // As the runtime reads it: 1 or true, 0 or false, and anything else as if it were not set.
    private static bool? ReadVariable()
    {
        return Environment.GetEnvironmentVariable(InvariantVariable) switch
        {
            "1" => true,
            "0" => false,
            { } text when bool.TryParse(text, out bool value) => value,
            _ => null,
        };
    }
}
