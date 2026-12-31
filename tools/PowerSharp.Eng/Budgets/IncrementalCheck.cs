// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Budgets;

/// <summary>A target that a build ran although nothing had changed.</summary>
/// <param name="Project">The project file.</param>
/// <param name="Target">The target.</param>
/// <param name="Reason">What MSBuild says about the input or output that made it run.</param>
internal sealed record ExecutedTarget(string Project, string Target, string Reason);

/// <summary>What the log of a second build says about the targets that must not run in it.</summary>
/// <param name="Skipped">How many of them MSBuild skipped because their outputs were up to date.</param>
/// <param name="Executed">The ones that ran.</param>
internal sealed record IncrementalResult(int Skipped, IReadOnlyList<ExecutedTarget> Executed);

/// <summary>
/// Finds what a build without a change did again (T02.09.03, NFR-PLT-003). MSBuild itself reads the binary log, whose format belongs to its version, and writes it as text of the verbosity "detailed",
/// in which each target says whether it was skipped.
/// </summary>
internal static partial class IncrementalCheck
{
    private const string NoInputs = "the target has no list of inputs and outputs, so it always runs";

    private static readonly string[] s_targets = ["CoreCompile", "GenerateNuspec"];

    /// <summary>Writes a binary log as text.</summary>
    /// <param name="binlog">The binary log.</param>
    /// <param name="error">Receives what MSBuild says when it cannot read the log.</param>
    /// <returns>The lines, or <see langword="null"/> when MSBuild cannot read the log.</returns>
    public static IReadOnlyList<string>? Replay(string binlog, TextWriter error)
    {
        string text = Path.Combine(Path.GetTempPath(), "powersharp-binlog-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            // The dotnet that runs this one has the MSBuild that wrote the log. On Windows "dotnet" is first looked for beside the program that runs, which can be a runtime without an SDK.
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";
            ProcessStartInfo start = new(dotnet, ["msbuild", binlog, "-nologo", "-noConsoleLogger", "-fileLoggerParameters:LogFile=" + text + ";Verbosity=detailed;Encoding=UTF-8"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
            using Process process = Process.Start(start)!;
            Task<string> errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            // MSBuild ends with 1 also when the build of the log had failed, so only the text counts.
            if (File.Exists(text) && File.ReadAllLines(text) is { Length: > 0 } lines && lines.Any(static line => TargetStart().IsMatch(line)))
            {
                return lines;
            }

            error.Write(output);
            error.Write(errors.Result);
            return null;
        }
        finally
        {
            File.Delete(text);
        }
    }

    /// <summary>Reads the text of a build.</summary>
    /// <param name="lines">The lines of <see cref="Replay"/>.</param>
    public static IncrementalResult Read(IEnumerable<string> lines)
    {
        int skipped = 0;
        List<ExecutedTarget> executed = [];

        // Projects build at the same time. A line of another node than the one before starts with "<node>>"; the lines after it are of the same node.
        Dictionary<string, (string Project, string Target)> running = new(StringComparer.Ordinal);
        Dictionary<string, int> waitsForReason = new(StringComparer.Ordinal);
        string node = string.Empty;
        foreach (string line in lines)
        {
            Match match = NodeOfLine().Match(line);
            node = match.Groups["node"].Success ? match.Groups["node"].Value : node;
            string text = match.Groups["text"].Value;

            if (waitsForReason.Remove(node, out int index))
            {
                executed[index] = executed[index] with { Reason = text };
                continue;
            }

            if (TargetStart().Match(text) is { Success: true } start)
            {
                CloseTarget(node);
                if (s_targets.Contains(start.Groups["target"].Value, StringComparer.Ordinal))
                {
                    running[node] = (start.Groups["project"].Value, start.Groups["target"].Value);
                }
            }
            else if (running.TryGetValue(node, out (string Project, string Target) target))
            {
                if (text.StartsWith($"Skipping target \"{target.Target}\"", StringComparison.Ordinal))
                {
                    skipped++;
                    running.Remove(node);
                }
                else if (text.StartsWith($"Building target \"{target.Target}\"", StringComparison.Ordinal))
                {
                    waitsForReason[node] = executed.Count;
                    executed.Add(new ExecutedTarget(target.Project, target.Target, string.Empty));
                    running.Remove(node);
                }
                else if (text.StartsWith($"Done building target \"{target.Target}\"", StringComparison.Ordinal))
                {
                    CloseTarget(node);
                }
            }
        }

        foreach (string open in running.Keys.ToArray())
        {
            CloseTarget(open);
        }

        return new IncrementalResult(skipped, [.. executed.OrderBy(static target => target.Project, StringComparer.Ordinal).ThenBy(static target => target.Target, StringComparer.Ordinal)]);

        void CloseTarget(string of)
        {
            if (running.Remove(of, out (string Project, string Target) target))
            {
                executed.Add(new ExecutedTarget(target.Project, target.Target, NoInputs));
            }
        }
    }

    [GeneratedRegex(@"^\s*(?:(?<node>\d+(?::\d+)?)>)?\s*(?<text>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex NodeOfLine();

    [GeneratedRegex("""(?:^|[\s>])Target "(?<target>[^"]+)" in (?:file "[^"]+" from )?project "(?<project>[^"]+)" \(""", RegexOptions.CultureInvariant)]
    private static partial Regex TargetStart();
}
