// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// The folder for the reports and pictures of a test: that of <c>--results-directory</c>, where the workflows look for them. <see cref="TestContext.TestRunResultsDirectory"/> is another one:
/// without deployed files it is the folder of the test assembly, whatever the command line says.
/// </summary>
public static class TestOutput
{
    private const string Option = "--results-directory";

    /// <summary>Gets the folder of this run.</summary>
    /// <param name="context">The context of the test.</param>
    /// <returns>The folder of the command line, or without one that of the context.</returns>
    public static string Folder(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Folder(Environment.GetCommandLineArgs()) ?? context.TestRunResultsDirectory ?? Path.GetTempPath();
    }

    /// <summary>Finds the folder in the arguments of a test program.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The full path, or <see langword="null"/> when they name none.</returns>
    public static string? Folder(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        for (int i = 0; i < arguments.Count; i++)
        {
            string argument = arguments[i];
            if (argument == Option && i + 1 < arguments.Count)
            {
                return Path.GetFullPath(arguments[i + 1]);
            }

            if (argument.StartsWith(Option, StringComparison.Ordinal) && argument.Length > Option.Length + 1 && argument[Option.Length] is '=' or ':')
            {
                return Path.GetFullPath(argument[(Option.Length + 1)..]);
            }
        }

        return null;
    }
}
