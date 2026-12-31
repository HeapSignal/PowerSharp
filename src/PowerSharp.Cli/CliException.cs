// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Cli;

/// <summary>Ends a command with an exit code and a message for the user.</summary>
internal class CliException(int exitCode, string message, string? code = null, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>Gets the exit code.</summary>
    public int ExitCode { get; } = exitCode;

    /// <summary>Gets the code of the problem in the code catalog, or <see langword="null"/>.</summary>
    public string? Code { get; } = code;
}

/// <summary>
/// The command line is not valid. The message never has the value of an argument, because a password could be there by mistake (FR-LOW-144).
/// </summary>
internal sealed class UsageException(string message) : CliException(ExitCodes.Usage, message);

/// <summary>An input cannot be read; <see cref="Exception.InnerException"/> says why. The same exceptions mean something else for an output.</summary>
internal sealed class InputException(Exception inner, string? path = null) : Exception(inner.Message, inner)
{
    /// <summary>Gets the input as the user named it, when it is known.</summary>
    public string? Path { get; } = path;
}
