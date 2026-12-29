// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Sbom;

namespace PowerSharp.Eng.Commands;

/// <summary><c>powersharp-eng verify-sbom</c>: checks the SBOMs of a release against their schemas and the allow-lists (T36.22.01, NFR-TST-008).</summary>
internal sealed class VerifySbomCommand : ReleaseCommand
{
    public override string Name => "verify-sbom";

    public override string Summary => "check SBOMs against their schemas and the allow-lists";

    protected override string Usage =>
        "usage: powersharp-eng verify-sbom <folder> [--allowlist <eng/dependency-allowlist.json>] [--npm-allowlist <apps/web/policy/allowlist.json>]\n"
        + "  Checks every *.spdx.json and *.cdx.json below the folder.";

    protected override IReadOnlyCollection<string> Options => ["--allowlist", "--npm-allowlist"];

    /// <summary>Checks the SBOMs below a folder; one line for each finding.</summary>
    /// <exception cref="InvalidDataException">There is no SBOM.</exception>
    public static (int Documents, IReadOnlyList<string> Findings) Check(string folder, SbomAllowList allowed)
    {
        string[] files = [.. Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories).Where(static file => file.EndsWith(".spdx.json", StringComparison.Ordinal) || file.EndsWith(".cdx.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        if (files.Length == 0)
        {
            throw new InvalidDataException($"there is no SBOM in {folder}");
        }

        List<string> findings = [];
        foreach (string file in files)
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            findings.AddRange(SbomCheck.Check(document.RootElement, allowed).Select(finding => $"{Path.GetFileName(file)} {finding}"));
        }

        return (files.Length, findings);
    }

    public static SbomAllowList Load(CommandOptions options)
    {
        return new SbomAllowList(
            AllowList.Load(options.Value("--allowlist") ?? AllowList.DefaultRelativePath),
            SbomAllowList.ReadNpm(File.ReadAllText(options.Value("--npm-allowlist") ?? Path.Combine("apps", "web", "policy", "allowlist.json"))));
    }

    protected override int Run(CommandOptions options, TextWriter output)
    {
        (int documents, IReadOnlyList<string> findings) = Check(options.Words[0], Load(options));
        foreach (string finding in findings)
        {
            output.WriteLine($"::error::{finding}");
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"verify-sbom: {documents} documents, {findings.Count} findings"));
        return findings.Count == 0 ? ExitOk : ExitFindings;
    }
}
