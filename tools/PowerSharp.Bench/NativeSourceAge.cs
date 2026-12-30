// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;

namespace PowerSharp.Bench;

/// <summary>
/// Whether a measured commit has the native sources of the release (spec 26 FR-NAT-194, T26.15.04). A result that is older than the last change of <c>native/</c> is
/// no evidence for the library that ships.
/// </summary>
public static class NativeSourceAge
{
    /// <summary>Compares a measured commit with the last commit of the checkout that touched <c>native/</c>.</summary>
    /// <param name="repository">A folder of the checkout that is released, with its history.</param>
    /// <param name="measured">The commit that was measured.</param>
    /// <returns>
    /// <see langword="null"/> when the measured commit is that commit or comes after it. Otherwise what the gate says, also when Git cannot tell, as in a checkout
    /// without history: no evidence is no pass.
    /// </returns>
    public static string? Problem(string repository, string measured)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        ArgumentException.ThrowIfNullOrEmpty(measured);

        // A shallow checkout answers with its oldest commit, whether that one touched the folder or not.
        (int shallowCode, string shallow) = GitCommand.Run(repository, ["rev-parse", "--is-shallow-repository"]);
        (int sourceCode, string source) = GitCommand.Run(repository, ["log", "-1", "--format=%H", "--", ":/native"]);
        source = source.Trim();
        if (shallowCode != 0 || shallow.Trim() != "false" || sourceCode != 0 || source.Length == 0)
        {
            return "result: the last change of native/ is not known without the history";
        }

        // 0 is yes and 1 is no; anything else is a commit that Git does not have.
        return GitCommand.Run(repository, ["merge-base", "--is-ancestor", source, measured]).ExitCode switch
        {
            0 => null,
            1 => $"result: of {Short(measured)}, which is older than the last change of native/ in {Short(source)}",
            _ => $"result: of {Short(measured)}, which is not a commit of this repository",
        };
    }

    private static string Short(string commit)
    {
        return commit[..Math.Min(commit.Length, 9)];
    }
}

/// <summary>Runs Git and gives what it writes.</summary>
internal static class GitCommand
{
    internal static (int ExitCode, string Output) Run(string folder, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new("git", arguments) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        _ = error.Result;
        return (process.ExitCode, text);
    }
}
