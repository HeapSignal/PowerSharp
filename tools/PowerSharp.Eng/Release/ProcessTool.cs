// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;

namespace PowerSharp.Eng.Release;

/// <summary>The exit code of a program and what it wrote.</summary>
internal sealed record ToolResult(int ExitCode, string Output, string Error);

/// <summary>Runs a program of the release (<c>dotnet</c>, <c>gh</c>, <c>signtool</c>, <c>codesign</c>); tests pass their own.</summary>
internal delegate ToolResult ToolRunner(string program, IReadOnlyList<string> arguments);

internal static class ProcessTool
{
    /// <exception cref="InvalidOperationException">The program is not on <c>PATH</c>.</exception>
    public static ToolResult Run(string program, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
        try
        {
            using Process process = Process.Start(start)!;
            Task<string> error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return new ToolResult(process.ExitCode, output, error.Result);
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException($"{program} is not on PATH", exception);
        }
    }
}
