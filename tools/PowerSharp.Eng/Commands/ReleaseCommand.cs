// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eng.Commands;

/// <summary>What the commands of the release workflow have in common: their arguments, their usage text and the exit code of an unreadable input.</summary>
internal abstract class ReleaseCommand : Command
{
    /// <summary>The usage text, whose first line starts with <c>usage:</c>.</summary>
    protected abstract string Usage { get; }

    /// <summary>The options with a value.</summary>
    protected abstract IReadOnlyCollection<string> Options { get; }

    /// <summary>The options without one.</summary>
    protected virtual IReadOnlyCollection<string> Switches => [];

    /// <summary>The number of words that the command needs.</summary>
    protected virtual int Words => 1;

    public sealed override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var options = CommandOptions.Parse(args, Options, Switches);
        if (options.Help)
        {
            output.WriteLine(Usage);
            return ExitOk;
        }

        if (options.Error is not null || options.Words.Count != Words)
        {
            error.WriteLine($"powersharp-eng {Name}: {options.Error ?? "wrong number of arguments"}");
            error.WriteLine(Usage);
            return ExitUsage;
        }

        try
        {
            return Run(options, output);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or KeyNotFoundException or FormatException)
        {
            error.WriteLine($"powersharp-eng {Name}: {exception.Message}");
            return ExitUsage;
        }
    }

    /// <summary>Runs the command with arguments of the right shape. An exception about its input ends it with <see cref="Command.ExitUsage"/>.</summary>
    protected abstract int Run(CommandOptions options, TextWriter output);
}
