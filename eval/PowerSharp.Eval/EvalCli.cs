// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eval;

/// <summary>The commands of the evaluation: the results of a release, and the page that compares it with the release before (T39.19.04).</summary>
public static class EvalCli
{
    private const string Usage = """
        usage: dotnet run --project eval/PowerSharp.Eval -c Release -- <command> [--root <repository>]
          measure <version>   runs every profile on its recordings, writes eval/results/<version>.json and the page docs/ai/quality.md
          page                writes docs/ai/quality.md from eval/results
        """;

    /// <summary>Runs a command.</summary>
    /// <param name="args">The command and its options.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the problems go.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>0, 1 when a number misses its threshold, or 2 when the command is wrong or a file cannot be read.</returns>
    public static async Task<int> RunAsync(IReadOnlyList<string> args, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        List<string> words = [.. args];
        string root = Directory.GetCurrentDirectory();
        int at = words.IndexOf("--root");
        if (at >= 0 && at + 1 < words.Count)
        {
            root = words[at + 1];
            words.RemoveRange(at, 2);
        }

        if (words is not (["page"] or ["measure", _]) || (words.Count == 2 && !IsVersion(words[1])))
        {
            error.WriteLine(Usage);
            return 2;
        }

        try
        {
            string results = Path.Combine(root, "eval", "results");
            int misses = 0;
            if (words is [_, string version])
            {
                EvalRelease release = await MeasureAsync(root, version, cancellationToken).ConfigureAwait(false);
                _ = Directory.CreateDirectory(results);
                await File.WriteAllTextAsync(Path.Combine(results, version + ".json"), release.ToJson(), cancellationToken).ConfigureAwait(false);
                foreach (string miss in release.Reports.SelectMany(static report => report.Misses.Select(miss => report.Profile + ": " + miss)))
                {
                    output.WriteLine(miss);
                    misses++;
                }
            }

            string page = Path.Combine(root, "docs", "ai", "quality.md");
            _ = Directory.CreateDirectory(Path.GetDirectoryName(page)!);
            await File.WriteAllTextAsync(page, ReportWriter.Write(EvalRelease.LoadAll(results)), cancellationToken).ConfigureAwait(false);
            output.WriteLine("wrote docs/ai/quality.md");
            return misses == 0 ? 0 : 1;
        }
        catch (Exception exception) when (exception is IOException or JsonException or InvalidOperationException)
        {
            error.WriteLine(exception.Message);
            return 2;
        }
    }

    private static async Task<EvalRelease> MeasureAsync(string root, string version, CancellationToken cancellationToken)
    {
        var runner = new EvalRunner(EvalDataset.Load(Path.Combine(root, "eval", "datasets", "manifest.json")), Path.Combine(root, "eval", "recordings"));
        List<EvalReport> reports = [];
        foreach (string profile in Directory.EnumerateFiles(Path.Combine(root, "eval", "profiles"), "*.json").Order(StringComparer.Ordinal))
        {
            reports.Add(await runner.RunAsync(EvalProfile.Load(profile), cancellationToken).ConfigureAwait(false));
        }

        return new EvalRelease(version, reports);
    }

    // It becomes the name of a file.
    private static bool IsVersion(string text)
    {
        return text.Length is > 0 and < 64 && char.IsAsciiDigit(text[0]) && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') && !text.Contains("..", StringComparison.Ordinal);
    }
}
