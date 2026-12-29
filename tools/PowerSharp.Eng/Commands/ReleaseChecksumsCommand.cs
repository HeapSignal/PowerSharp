// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary><c>powersharp-eng release-checksums</c>: writes or checks <c>SHA256SUMS</c> of a folder with release files (T02.08.04).</summary>
internal sealed class ReleaseChecksumsCommand : ReleaseCommand
{
    public override string Name => "release-checksums";

    public override string Summary => "write or check SHA256SUMS of the release files";

    protected override string Usage => "usage: powersharp-eng release-checksums <folder> [--check]";

    protected override IReadOnlyCollection<string> Options => [];

    protected override IReadOnlyCollection<string> Switches => ["--check"];

    protected override int Run(CommandOptions options, TextWriter output)
    {
        string folder = options.Words[0];
        if (!options.Has("--check"))
        {
            string text = Checksums.Create(folder);
            File.WriteAllText(Path.Combine(folder, Checksums.FileName), text);
            output.Write(text);
            return ExitOk;
        }

        IReadOnlyList<string> findings = Checksums.Check(folder);
        foreach (string finding in findings)
        {
            output.WriteLine($"::error::{Checksums.FileName}: {finding}");
        }

        output.WriteLine($"release-checksums: {(findings.Count == 0 ? "every file has its checksum" : "refused")}");
        return findings.Count == 0 ? ExitOk : ExitFindings;
    }
}
