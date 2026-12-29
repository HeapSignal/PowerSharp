// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary><c>powersharp-eng verify-provenance</c>: verifies the build provenance of every file of a release (T36.22.02, NFR-TST-009).</summary>
internal sealed class VerifyProvenanceCommand : ReleaseCommand
{
    private readonly ToolRunner _run;

    public VerifyProvenanceCommand(ToolRunner? run = null)
    {
        _run = run ?? ProcessTool.Run;
    }

    public override string Name => "verify-provenance";

    public override string Summary => "verify the build provenance of the release files";

    protected override string Usage =>
        "usage: powersharp-eng verify-provenance <folder> --repository <owner/name> [--commit <sha>] [--bundle <file>]\n"
        + "  Verifies every file in the folder with 'gh attestation verify' and checks the statement: checksum, builder, commit, Build Level 2.";

    protected override IReadOnlyCollection<string> Options => ["--repository", "--commit", "--bundle"];

    protected override int Run(CommandOptions options, TextWriter output)
    {
        ProvenanceExpectation expected = new(options.Value("--repository") ?? throw new InvalidOperationException("--repository is missing"), options.Value("--commit"));
        string[] files = [.. Directory.EnumerateFiles(options.Words[0]).Order(StringComparer.Ordinal)];
        if (files.Length == 0)
        {
            throw new InvalidDataException($"{options.Words[0]} has no files");
        }

        int failed = 0;
        foreach (string file in files)
        {
            ToolResult result = _run("gh", ReleaseProvenance.Arguments(file, expected.Repository, options.Value("--bundle")));
            string? problem = result.ExitCode == 0 ? ReleaseProvenance.Problem(result.Output, Checksums.Sha256(file), expected) : result.Error.Trim();
            if (problem is not null)
            {
                failed++;
                output.WriteLine($"::error::The provenance of {Path.GetFileName(file)} is refused: {problem}");
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"verify-provenance: {files.Length} files, {failed} refused"));
        return failed == 0 ? ExitOk : ExitFindings;
    }
}
