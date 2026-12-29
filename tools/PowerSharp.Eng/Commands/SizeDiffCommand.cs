// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Budgets;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng size-diff &lt;base.mstat&gt; &lt;head.mstat&gt;</c> (T02.09.06): what made a NativeAOT program larger, from the two size statistics of the compiler (<c>IlcGenerateMstatFile</c>). It only
/// reports; the budgets are those of <c>tools/SizeCheck</c>.
/// </summary>
internal sealed class SizeDiffCommand : Command
{
    public override string Name => "size-diff";

    public override string Summary => "show what grew between two NativeAOT programs (mstat files)";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        const string Usage = "usage: powersharp-eng size-diff <base.mstat> <head.mstat>";
        if (args is ["--help" or "-h"])
        {
            output.WriteLine(Usage);
            return ExitOk;
        }

        if (args is not [var before, var after] || before.StartsWith('-') || after.StartsWith('-'))
        {
            error.WriteLine(Usage);
            return ExitUsage;
        }

        if (Read(before, error) is not { } old || Read(after, error) is not { } now)
        {
            return ExitUsage;
        }

        output.Write(SizeDiff.ToMarkdown(old, now));
        return ExitOk;
    }

    private static Dictionary<SizeOwner, long>? Read(string path, TextWriter error)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            return MstatReader.Read(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            error.WriteLine($"powersharp-eng size-diff: {path}: {exception.Message}");
            return null;
        }
    }
}
