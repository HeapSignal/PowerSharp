// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using PowerSharp.Eng.Budgets;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng check-incremental &lt;binlog&gt;</c> (T02.09.03, NFR-PLT-003): the log of a build right after another one must show that no project was compiled and no package description written
/// again. Its time is judged by <c>measure build.no-op</c>.
/// </summary>
internal sealed class CheckIncrementalCommand : Command
{
    public override string Name => "check-incremental";

    public override string Summary => "check that a build without a change compiled nothing (binary log)";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        const string Usage = "usage: powersharp-eng check-incremental <binlog>";
        if (args is ["--help" or "-h"])
        {
            output.WriteLine(Usage);
            return ExitOk;
        }

        if (args is not [var binlog] || binlog.StartsWith('-'))
        {
            error.WriteLine(Usage);
            return ExitUsage;
        }

        if (!File.Exists(binlog))
        {
            error.WriteLine($"powersharp-eng check-incremental: there is no file '{binlog}'");
            return ExitUsage;
        }

        try
        {
            if (IncrementalCheck.Replay(binlog, error) is not { } lines)
            {
                error.WriteLine($"powersharp-eng check-incremental: '{binlog}' is not a binary log of a build");
                return ExitUsage;
            }

            IncrementalResult result = IncrementalCheck.Read(lines);
            foreach (ExecutedTarget target in result.Executed)
            {
                output.WriteLine($"error: {target.Project}: {target.Target} ran again: {target.Reason}");
            }

            if (result is { Skipped: 0, Executed.Count: 0 })
            {
                error.WriteLine("powersharp-eng check-incremental: no project of the log compiles anything, so nothing was checked");
                return ExitUsage;
            }

            output.WriteLine($"check-incremental: {result.Skipped} target(s) up to date, {result.Executed.Count} ran again");
            return result.Executed.Count == 0 ? ExitOk : ExitFindings;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            error.WriteLine($"powersharp-eng check-incremental: {exception.Message}");
            return ExitUsage;
        }
    }
}
