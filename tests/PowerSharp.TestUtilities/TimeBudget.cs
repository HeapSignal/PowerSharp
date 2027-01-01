// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Testing;

/// <summary>
/// The limits of tests that check a time budget of the specification. The budgets hold for the reference computers, and the machines that GitHub lends are two to three times slower and differ from
/// run to run. A continuous-integration run therefore gets a multiple of the budget, which still finds code that became much slower; everywhere else the budget itself is the limit.
/// </summary>
public static class TimeBudget
{
    /// <summary>Gets the limit that a test compares its time with.</summary>
    /// <param name="budget">The budget of the specification.</param>
    /// <param name="hostedFactor">How many times the budget a continuous-integration run may take.</param>
    /// <returns>The budget, or its multiple in a continuous-integration run.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hostedFactor"/> is less than 1.</exception>
    public static TimeSpan Limit(TimeSpan budget, int hostedFactor)
    {
        return Limit(budget, hostedFactor, Environment.GetEnvironmentVariable);
    }

    /// <summary>The testable core of <see cref="Limit(TimeSpan, int)"/>: the environment is a parameter.</summary>
    /// <param name="budget">The budget of the specification.</param>
    /// <param name="hostedFactor">How many times the budget a continuous-integration run may take.</param>
    /// <param name="getVariable">Reads an environment variable; <see langword="null"/> when it is not set.</param>
    /// <returns>The budget, or its multiple in a continuous-integration run.</returns>
    internal static TimeSpan Limit(TimeSpan budget, int hostedFactor, Func<string, string?> getVariable)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(hostedFactor, 1);
        return SnapshotMode.IsContinuousIntegration(getVariable) ? budget * hostedFactor : budget;
    }
}
