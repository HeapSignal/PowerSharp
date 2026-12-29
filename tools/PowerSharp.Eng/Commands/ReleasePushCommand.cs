// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Eng.Packaging;
using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng release-push</c>: pushes the packages of a release, or with <c>--dry-run</c> says which (T02.08.06, FR-PLT-077). It refuses
/// while an owner decision forbids it, whatever the workflow does.
/// </summary>
internal sealed class ReleasePushCommand : ReleaseCommand
{
    private readonly ToolRunner _run;
    private readonly Func<string, string?> _environment;

    public ReleasePushCommand(ToolRunner? run = null, Func<string, string?>? environment = null)
    {
        _run = run ?? ProcessTool.Run;
        _environment = environment ?? Environment.GetEnvironmentVariable;
    }

    public override string Name => "release-push";

    public override string Summary => "push the packages of a release to the feed";

    protected override string Usage =>
        "usage: powersharp-eng release-push <folder> --version <version> [--source <feed>] [--decisions <docs/decisions.md>] [--dry-run]\n"
        + "  The key of the feed is in NUGET_API_KEY. A package that the feed has already is left alone, so a push can be repeated.";

    protected override IReadOnlyCollection<string> Options => ["--version", "--source", "--decisions"];

    protected override IReadOnlyCollection<string> Switches => ["--dry-run"];

    protected override int Run(CommandOptions options, TextWriter output)
    {
        string version = options.Value("--version") ?? throw new InvalidOperationException("--version is missing");
        string layouts = PackageLayouts.FindFile(Directory.GetCurrentDirectory()) ?? throw new InvalidOperationException("eng/package-layouts.json not found; run from the repository");
        string sources = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(layouts)))!, "src");
        IReadOnlyList<(string Package, bool Symbols)> plan = ReleasePush.Plan(options.Words[0], version, PackageLayouts.Load(layouts), id => Directory.Exists(Path.Combine(sources, id)));
        bool dryRun = options.Has("--dry-run");
        if (!dryRun)
        {
            IReadOnlyList<string> blockers = ReleaseDecisions.Blockers(File.ReadAllText(options.Value("--decisions") ?? Path.Combine("docs", "decisions.md")));
            if (blockers.Count > 0)
            {
                output.WriteLine($"::error::Nothing may be published: {string.Join("; ", blockers)}");
                return ExitFindings;
            }
        }

        string source = options.Value("--source") ?? "https://api.nuget.org/v3/index.json";
        string? key = dryRun ? null : _environment("NUGET_API_KEY") is { Length: > 0 } set ? set : throw new InvalidOperationException("NUGET_API_KEY is not set");
        foreach ((string package, bool symbols) in plan)
        {
            string name = Path.GetFileName(package) + (symbols ? " and its symbols" : string.Empty);
            if (key is null)
            {
                output.WriteLine($"would push {name}");
                continue;
            }

            ToolResult result = _run("dotnet", ["nuget", "push", package, "--source", source, "--api-key", key, "--skip-duplicate"]);
            if (result.ExitCode != 0)
            {
                output.WriteLine($"::error::{name}: {(result.Output + result.Error).Replace(key, "***", StringComparison.Ordinal).Trim()}");
                return ExitFindings;
            }

            output.WriteLine($"pushed {name}");
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"release-push: {plan.Count} packages{(dryRun ? ", nothing pushed (dry run)" : string.Empty)}"));
        return ExitOk;
    }
}
