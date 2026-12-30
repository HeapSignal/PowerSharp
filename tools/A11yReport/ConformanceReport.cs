// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Tools.Accessibility;

/// <summary>What the tests of an automated check did.</summary>
/// <param name="Passed">The number of tests that passed.</param>
/// <param name="Failed">The number of tests that failed.</param>
/// <param name="NotRun">The number of tests that were skipped or inconclusive.</param>
internal sealed record CheckResult(int Passed, int Failed, int NotRun)
{
    /// <summary>Gets a value indicating whether every test of the check ran and passed.</summary>
    public bool IsPassed => Passed > 0 && Failed == 0 && NotRun == 0;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Join(", ", new[] { (Failed, "failed"), (Passed, "passed"), (NotRun, "not run") }.Where(static part => part.Item1 > 0).Select(static part => string.Create(CultureInfo.InvariantCulture, $"{part.Item1} {part.Item2}")));
    }
}

/// <summary>
/// Fills the template of the accessibility conformance report with the results of the automated checks (T35.13.05, NFR-NFR-210). The template has the clauses of EN 301 549 for each output
/// format and the notes that people write. A row with <c>{{result:name}}</c> defines the check <c>name</c>: its tests are the names in backticks of that row. A cell
/// <c>{{level:name,name=Supports}}</c> has the level that is claimed when all these checks passed; otherwise the report says what failed or did not run and claims nothing.
/// </summary>
internal static partial class ConformanceReport
{
    /// <summary>The template of the repository.</summary>
    public const string DefaultTemplate = "docs/accessibility/conformance-template.md";

    private const string Usage = "usage: A11yReport --results <dir> --version <version> --commit <sha> --date <yyyy-mm-dd> --out <file> [--template <file>] [--complete]";

    private static readonly string[] s_required = ["--results", "--version", "--commit", "--date", "--out"];

    /// <summary>The command line.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="output">Gets the summary.</param>
    /// <param name="error">Gets what is wrong with the arguments or the files.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        Dictionary<string, string> options = new(StringComparer.Ordinal);
        bool complete = false;
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == "--complete")
            {
                complete = true;
            }
            else if ((s_required.Contains(args[i], StringComparer.Ordinal) || args[i] == "--template") && i + 1 < args.Count)
            {
                options[args[i]] = args[++i];
            }
            else
            {
                error.WriteLine($"A11yReport: '{args[i]}' is unknown or has no value");
                error.WriteLine(Usage);
                return 2;
            }
        }

        if (s_required.FirstOrDefault(name => !options.ContainsKey(name)) is { } missing)
        {
            error.WriteLine($"A11yReport: {missing} is missing");
            error.WriteLine(Usage);
            return 2;
        }

        try
        {
            if (!DateOnly.TryParseExact(options["--date"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                throw new FormatException("--date is not a date like 2027-01-31");
            }

            Dictionary<string, string> facts = new(StringComparer.Ordinal) { ["version"] = options["--version"], ["commit"] = options["--commit"], ["date"] = options["--date"] };
            IReadOnlyList<(string Test, string Outcome)> tests = ReadResults(options["--results"]);
            string report = Fill(File.ReadAllText(options.GetValueOrDefault("--template", DefaultTemplate)), facts, tests, out IReadOnlyList<string> failed, out IReadOnlyList<string> notRun);
            if (Path.GetDirectoryName(Path.GetFullPath(options["--out"])) is { } folder)
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(options["--out"], report);
            foreach (string check in failed)
            {
                output.WriteLine($"::error::The accessibility check '{check}' failed.");
            }

            foreach (string check in notRun)
            {
                output.WriteLine($"::{(complete ? "error" : "warning")}::The accessibility check '{check}' did not run, or not completely.");
            }

            output.WriteLine($"A11yReport: {options["--out"]}");
            return failed.Count > 0 || (complete && notRun.Count > 0) ? 1 : 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or XmlException)
        {
            error.WriteLine($"A11yReport: {exception.Message}");
            return 2;
        }
    }

    /// <summary>Fills a template.</summary>
    /// <param name="template">The template, Markdown.</param>
    /// <param name="facts">The values of <c>{{version}}</c>, <c>{{commit}}</c> and <c>{{date}}</c>.</param>
    /// <param name="tests">The tests as <c>Namespace.Class.Method</c>, each with its outcome in the TRX file.</param>
    /// <param name="failed">The checks with a failed test.</param>
    /// <param name="notRun">The checks that a clause needs and of which a test did not run.</param>
    /// <returns>The report.</returns>
    /// <exception cref="FormatException">The template names an unknown check, defines one twice or without tests, or has another placeholder.</exception>
    public static string Fill(string template, IReadOnlyDictionary<string, string> facts, IReadOnlyList<(string Test, string Outcome)> tests, out IReadOnlyList<string> failed, out IReadOnlyList<string> notRun)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(tests);
        string[] lines = template.ReplaceLineEndings("\n").Split('\n');
        SortedDictionary<string, CheckResult> checks = new(StringComparer.Ordinal);
        foreach (string line in lines)
        {
            foreach (Match match in ResultPlaceholder().Matches(line))
            {
                string[] names = [.. TestName().Matches(line).Select(static name => name.Groups[1].Value)];
                if (names.Length == 0 || !checks.TryAdd(match.Groups[1].Value, Judge(names, tests)))
                {
                    throw new FormatException($"the check '{match.Groups[1].Value}' of the template has no test, or is defined twice");
                }
            }
        }

        SortedSet<string> needed = new(StringComparer.Ordinal);
        StringBuilder report = new();
        foreach (string line in lines)
        {
            _ = report.Append(Placeholder().Replace(line, match => Value(match.Groups[1].Value))).Append('\n');
        }

        failed = [.. checks.Where(static check => check.Value.Failed > 0).Select(static check => check.Key)];
        notRun = [.. needed.Where(name => checks[name] is { IsPassed: false, Failed: 0 })];
        return report.ToString().TrimEnd('\n') + "\n";

        string Value(string placeholder)
        {
            if (facts.TryGetValue(placeholder, out string? fact))
            {
                return fact;
            }

            string[] parts = placeholder.Split(':', 2);
            return parts switch
            {
                ["result", var name] => checks[name].ToString(),
                ["level", var text] when text.Split('=') is [var names, var claim] => Level(names.Split(','), claim),
                _ => throw new FormatException($"the template has the unknown placeholder '{placeholder}'"),
            };
        }

        string Level(string[] names, string claim)
        {
            if (names.FirstOrDefault(name => !checks.ContainsKey(name)) is { } unknown)
            {
                throw new FormatException($"the template names the unknown check '{unknown}'");
            }

            needed.UnionWith(names);
            string[] broken = [.. names.Where(name => checks[name].Failed > 0)];
            string[] open = [.. names.Where(name => !checks[name].IsPassed)];
            return broken.Length > 0 ? $"**Does not support**: {string.Join(", ", broken)} failed"
                : open.Length > 0 ? $"Not evaluated: {string.Join(", ", open)} did not run"
                : $"{claim} ({string.Join(", ", names)})";
        }
    }

    // A name stands for a test, or for all tests of a class. Data rows and repetitions count one by one, so a test that failed once has failed.
    private static CheckResult Judge(string[] names, IReadOnlyList<(string Test, string Outcome)> tests)
    {
        int passed = 0;
        int failed = 0;
        int notRun = 0;
        foreach (string name in names)
        {
            bool isFound = false;
            foreach ((string test, string outcome) in tests)
            {
                if (test != name && !test.StartsWith(name + ".", StringComparison.Ordinal))
                {
                    continue;
                }

                isFound = true;
                switch (outcome)
                {
                    case "Passed":
                        passed++;
                        break;
                    case "NotExecuted" or "Inconclusive" or "NotRunnable" or "Pending":
                        notRun++;
                        break;
                    default:
                        failed++;
                        break;
                }
            }

            // A test that is in no file was renamed or left out: the check is incomplete.
            notRun += isFound ? 0 : 1;
        }

        return new CheckResult(passed, failed, notRun);
    }

    private static List<(string Test, string Outcome)> ReadResults(string folder)
    {
        string[] files = Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*.trx", SearchOption.AllDirectories).Order(StringComparer.Ordinal)] : [];
        if (files.Length == 0)
        {
            throw new FormatException($"there is no TRX file in {folder}");
        }

        List<(string, string)> tests = [];
        foreach (string file in files)
        {
            using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var document = XDocument.Load(reader);
            Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
            foreach (XElement test in document.Descendants().Where(static element => element.Name.LocalName == "UnitTest"))
            {
                if (test.Elements().FirstOrDefault(static element => element.Name.LocalName == "TestMethod") is { } method)
                {
                    // The name of a data row can end with its arguments.
                    names[(string?)test.Attribute("id") ?? string.Empty] = $"{(string?)method.Attribute("className")}.{((string?)method.Attribute("name") ?? string.Empty).Split('(', ' ')[0]}";
                }
            }

            foreach (XElement result in document.Descendants().Where(static element => element.Name.LocalName == "UnitTestResult"))
            {
                if (names.TryGetValue((string?)result.Attribute("testId") ?? string.Empty, out string? name))
                {
                    tests.Add((name, (string?)result.Attribute("outcome") ?? "Error"));
                }
            }
        }

        return tests;
    }

    [GeneratedRegex(@"\{\{([^{}]*)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{\{result:([^{}]*)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex ResultPlaceholder();

    [GeneratedRegex("`([A-Za-z0-9_.]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex TestName();
}
