// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng release-validate</c>: the gate over the files of a release before they are published (T35.12.06, TR-NFR-007). Every package and
/// archive has its SBOMs, these are valid, the checksums fit, the signatures and the provenance hold, and the score of OpenSSF Scorecard is
/// recorded. What a dry run cannot have is named as skipped, never as passed.
/// </summary>
internal sealed class ReleaseValidateCommand : ReleaseCommand
{
    private static readonly string[] s_released = [".nupkg", ".zip", ".tar.gz"];
    private static readonly string[] s_sboms = [".spdx.json", ".cdx.json"];

    // Debug information of libraries that the package PowerSharp.Rendering.Native describes, like a .snupkg (release.yml packs these archives).
    private const string NativeSymbols = "powersharp-native-symbols-";
    private readonly ToolRunner _run;

    public ReleaseValidateCommand(ToolRunner? run = null)
    {
        _run = run ?? ProcessTool.Run;
    }

    public override string Name => "release-validate";

    public override string Summary => "check the files of a release before they are published";

    protected override string Usage =>
        "usage: powersharp-eng release-validate <folder> --signing <signed|unsigned> [--repository <owner/name> --commit <sha>] [--bundle <file>]\n"
        + "         [--scorecard <results.json>] [--report <file.md>] [--allowlist <file>] [--npm-allowlist <file>]\n"
        + "  The folder has the packages, archives, SBOMs and SHA256SUMS. Without --repository the provenance is skipped (a dry run without attestations).";

    protected override IReadOnlyCollection<string> Options => ["--signing", "--repository", "--commit", "--bundle", "--scorecard", "--report", "--allowlist", "--npm-allowlist"];

    /// <summary>The packages and archives of the folder without both SBOMs. Archives of symbols need none.</summary>
    public static IReadOnlyList<string> WithoutSbom(IEnumerable<string> names)
    {
        HashSet<string> all = new(names, StringComparer.Ordinal);
        List<string> findings = [];
        foreach (string name in all.Where(static name => !name.StartsWith(NativeSymbols, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            string? stem = s_released.Where(extension => name.EndsWith(extension, StringComparison.Ordinal)).Select(extension => name[..^extension.Length]).FirstOrDefault();
            if (stem is not null)
            {
                findings.AddRange(s_sboms.Where(extension => !all.Contains(stem + extension)).Select(extension => $"{name} has no SBOM {stem}{extension}"));
            }
        }

        return findings;
    }

    protected override int Run(CommandOptions options, TextWriter output)
    {
        string folder = options.Words[0];
        bool signed = options.Value("--signing") switch
        {
            "signed" => true,
            "unsigned" => false,
            _ => throw new InvalidOperationException("--signing is signed or unsigned"),
        };
        string[] files = [.. Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal)];
        List<(string Check, string Result, IReadOnlyList<string> Findings)> rows = [];

        IReadOnlyList<string> checksums = File.Exists(Path.Combine(folder, Checksums.FileName)) ? Checksums.Check(folder) : [$"there is no {Checksums.FileName}"];
        rows.Add(("Checksums", "every file has its checksum", checksums));

        (int documents, IReadOnlyList<string> invalid) = VerifySbomCommand.Check(folder, VerifySbomCommand.Load(options));
        rows.Add(("SBOMs", string.Create(CultureInfo.InvariantCulture, $"{documents} documents fit their schema and the allow-lists"), [.. WithoutSbom(files.Select(static file => Path.GetFileName(file))), .. invalid]));

        string[] packages = [.. files.Where(static file => file.EndsWith(".nupkg", StringComparison.Ordinal))];
        rows.Add(signed ? ("Signatures", "dotnet nuget verify accepts every package", Signatures(packages)) : ("Signatures", "skipped: the release is unsigned (decision D-005)", []));

        rows.Add(options.Value("--repository") is { } repository
            ? ("Provenance", "every file has SLSA provenance of Build Level 2 or higher", ProvenanceOf(files, new ProvenanceExpectation(repository, options.Value("--commit")), options.Value("--bundle")))
            : ("Provenance", "skipped: no attestations were made", []));
        rows.Add(("OpenSSF Scorecard", Scorecard(options.Value("--scorecard")), []));

        StringBuilder report = new("| Check | Result |\n|---|---|\n");
        foreach ((string check, string result, IReadOnlyList<string> findings) in rows)
        {
            report.Append(CultureInfo.InvariantCulture, $"| {check} | {(findings.Count == 0 ? result : "refused: " + string.Join("; ", findings).Replace('\n', ' ').Replace("|", "\\|", StringComparison.Ordinal))} |\n");
        }

        output.Write(report);
        foreach (string finding in rows.SelectMany(static row => row.Findings))
        {
            output.WriteLine($"::error::{finding}");
        }

        if (options.Value("--report") is { } target)
        {
            File.WriteAllText(target, report.ToString());
        }

        return rows.TrueForAll(static row => row.Findings.Count == 0) ? ExitOk : ExitFindings;
    }

    private static string Scorecard(string? file)
    {
        if (file is null || !File.Exists(file))
        {
            return "skipped: there is no result of the weekly run";
        }

        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        string score = document.RootElement.GetProperty("score").GetDouble().ToString("0.0", CultureInfo.InvariantCulture);
        string commit = document.RootElement.TryGetProperty("repo", out JsonElement repository) && repository.TryGetProperty("commit", out JsonElement name) ? $" for commit {name.GetString()}" : string.Empty;
        return $"{score} of 10{commit} (at least 7.0 is asked for, NFR-NFR-202)";
    }

    private List<string> Signatures(string[] packages)
    {
        if (packages.Length == 0)
        {
            return ["the release is signed, and there is no package"];
        }

        ToolResult result = _run("dotnet", ["nuget", "verify", "--all", .. packages]);
        return result.ExitCode == 0 ? [] : [$"dotnet nuget verify refuses a package: {(result.Output + result.Error).Trim()}"];
    }

    private List<string> ProvenanceOf(string[] files, ProvenanceExpectation expected, string? bundle)
    {
        List<string> findings = [];
        foreach (string file in files)
        {
            ToolResult result = _run("gh", ReleaseProvenance.Arguments(file, expected.Repository, bundle));
            string? problem = result.ExitCode == 0 ? ReleaseProvenance.Problem(result.Output, Checksums.Sha256(file), expected) : result.Error.Trim();
            if (problem is not null)
            {
                findings.Add($"the provenance of {Path.GetFileName(file)}: {problem}");
            }
        }

        return findings;
    }
}
