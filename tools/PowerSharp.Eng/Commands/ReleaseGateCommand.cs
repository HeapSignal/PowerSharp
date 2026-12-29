// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary><c>powersharp-eng release-gate</c>: refuses a publication while an owner decision that it needs is open (T00.05.01, FR-GEN-006).</summary>
internal sealed class ReleaseGateCommand : ReleaseCommand
{
    public override string Name => "release-gate";

    public override string Summary => "refuse a release while D-001 or D-011 is open";

    protected override string Usage => "usage: powersharp-eng release-gate [--decisions <docs/decisions.md>]";

    protected override IReadOnlyCollection<string> Options => ["--decisions"];

    protected override int Words => 0;

    protected override int Run(CommandOptions options, TextWriter output)
    {
        IReadOnlyList<string> blockers = ReleaseDecisions.Blockers(File.ReadAllText(options.Value("--decisions") ?? Path.Combine("docs", "decisions.md")));
        foreach (string blocker in blockers)
        {
            output.WriteLine($"::error::Nothing may be published: {blocker} (FR-GEN-006).");
        }

        output.WriteLine(blockers.Count == 0 ? "release-gate: the license is decided and the legal review is approved" : "release-gate: refused");
        return blockers.Count == 0 ? ExitOk : ExitFindings;
    }
}
