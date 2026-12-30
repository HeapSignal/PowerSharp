// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench;

/// <summary>
/// The runs whose numbers are published (FR-NFR-073, NFR-NFR-266, T35.09.05): the folder <see cref="DefaultFolder"/> of the repository, from which tools/DocsSite makes the pages about
/// speed. It has the form of a <see cref="TrendStore"/>, but the samples are left out, and a computer without a profile is taken too, because the pages say what it is.
/// </summary>
public static class PublishedRuns
{
    /// <summary>The path of the folder below the root of the repository.</summary>
    public const string DefaultFolder = "docs/perf/runs";

    /// <summary>The profile of the reference computer, for which the budgets are set (docs/perf/machines.md).</summary>
    public const string ReferenceMachine = "R1";

    /// <summary>Adds a run and returns the path of its file.</summary>
    /// <param name="folder">The folder of the runs.</param>
    /// <param name="run">The results of one commit on one computer.</param>
    /// <param name="branch">The branch of the commit.</param>
    /// <exception cref="ArgumentException">The run is empty, is of several commits or computers, or does not tell its commit.</exception>
    /// <exception cref="IOException">The folder has another run of this commit, computer and time.</exception>
    public static string Add(string folder, BenchmarkRun run, string branch)
    {
        ArgumentNullException.ThrowIfNull(run);
        return new TrendStore(folder).Append(run with { Results = [.. run.Results.Select(static result => result with { SampleMs = [] })] }, branch, TrendStore.NameOf);
    }

    /// <summary>
    /// The runs of the computer to publish, oldest first: the reference computer when it has a run, or else the computer of the newest run. None when the folder has no run.
    /// </summary>
    /// <param name="folder">The folder of the runs.</param>
    public static IReadOnlyList<TrendRecord> Read(string folder)
    {
        return !Directory.Exists(folder)
            ? []
            : Directory.EnumerateDirectories(folder).Select(computer => new TrendStore(folder).Read(Path.GetFileName(computer))).Where(static runs => runs.Count > 0)
                .OrderByDescending(static runs => IsReference(runs[^1])).ThenByDescending(static runs => runs[^1].Timestamp).FirstOrDefault() ?? [];
    }

    /// <summary>Whether a run is of the reference computer.</summary>
    /// <param name="record">The run.</param>
    public static bool IsReference(TrendRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return record.Run.Results.All(static result => result.Environment.Machine == ReferenceMachine);
    }

    /// <summary>The newest result of each benchmark, by ID, because a run need not have every benchmark.</summary>
    /// <param name="runs">The runs of one computer, oldest first.</param>
    public static IReadOnlyList<BenchmarkResult> Newest(IReadOnlyList<TrendRecord> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        SortedDictionary<string, BenchmarkResult> newest = new(StringComparer.Ordinal);
        foreach (BenchmarkResult result in runs.SelectMany(static record => record.Run.Results))
        {
            newest[result.Id] = result;
        }

        return [.. newest.Values];
    }
}
