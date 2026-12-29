// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Commands;

/// <summary>The arguments of a release command: words, options with a value and switches. An option may be given more than once.</summary>
internal sealed class CommandOptions
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _switches = new(StringComparer.Ordinal);

    private CommandOptions()
    {
    }

    public List<string> Words { get; } = [];

    /// <summary>What is wrong with the arguments, or <see langword="null"/>.</summary>
    public string? Error { get; private set; }

    public bool Help { get; private set; }

    /// <param name="args">The arguments of the command.</param>
    /// <param name="options">The options that take a value.</param>
    /// <param name="switches">The options without one.</param>
    public static CommandOptions Parse(IReadOnlyList<string> args, IReadOnlyCollection<string> options, IReadOnlyCollection<string> switches)
    {
        CommandOptions result = new();
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg is "--help" or "-h")
            {
                result.Help = true;
            }
            else if (switches.Contains(arg))
            {
                result._switches.Add(arg);
            }
            else if (options.Contains(arg) && i + 1 < args.Count)
            {
                if (!result._values.TryGetValue(arg, out List<string>? values))
                {
                    result._values[arg] = values = [];
                }

                values.Add(args[++i]);
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                result.Error ??= $"unknown option or missing value '{arg}'";
            }
            else
            {
                result.Words.Add(arg);
            }
        }

        return result;
    }

    public bool Has(string name)
    {
        return _switches.Contains(name);
    }

    /// <summary>The last value of the option; an empty one, which a workflow passes for an input that is not set, counts as absent.</summary>
    public string? Value(string name)
    {
        return _values.TryGetValue(name, out List<string>? values) && values[^1].Length > 0 ? values[^1] : null;
    }
}
