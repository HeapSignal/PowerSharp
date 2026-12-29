#!/usr/bin/env dotnet
// PdfSize: what the PDF export adds to the size of a NativeAOT app (T27.25.04, NFR-PDF-008: under 3 MB).
//
//   dotnet run tools/aot/PdfSize.cs -- --rid <rid> [--root <dir>] [--out <file>] [--limit <bytes>]
//
// Publishes tools/aot/PdfSizeProbe.cs for the RID twice, fully trimmed and with trim and AOT warnings as errors: an app that renders a slide, and the
// same app that also exports the deck to PDF. The difference of the two executables is the size that the export adds. It is printed, written as JSON to
// --out, and the run fails when it is above the limit.
//
// The restore is one of its own without the RID and locked, because "-r" would give the RID to the referenced projects, whose lock files do not have it.
//
// Exit codes: 0 within the limit, 1 above it or a publish failed, 2 usage error.
//
// File-based apps publish with NativeAOT by default; this one only starts dotnet, so it is off.
#:property PublishAot=false
#:property RestorePackagesWithLockFile=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable

using System.Diagnostics;
using System.Globalization;

string? rid = null;
string? output = null;
string root = Directory.GetCurrentDirectory();
long limit = 3L * 1024 * 1024;
for (int i = 0; i < args.Length; i += 2)
{
    if (i + 1 >= args.Length)
    {
        return Usage();
    }

    switch (args[i])
    {
        case "--rid":
            rid = args[i + 1];
            break;
        case "--root":
            root = Path.GetFullPath(args[i + 1]);
            break;
        case "--out":
            output = args[i + 1];
            break;
        case "--limit" when long.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out long value):
            limit = value;
            break;
        default:
            return Usage();
    }
}

if (rid is null || !File.Exists(Path.Combine(root, "tools", "aot", "PdfSizeProbe.cs")))
{
    return Usage();
}

string probe = Path.Combine(root, "tools", "aot", "PdfSizeProbe.cs");
if (Run("restore", probe, "--locked-mode") != 0)
{
    return 1;
}

long? without = Publish("without", define: string.Empty);
long? with = Publish("with", define: "WITH_PDF");
if (without is null || with is null)
{
    return 1;
}

long added = with.Value - without.Value;
string json = string.Create(CultureInfo.InvariantCulture, $"{{\"rid\":\"{rid}\",\"without\":{without},\"with\":{with},\"added\":{added},\"limit\":{limit}}}");
Console.WriteLine(json);
if (output is not null)
{
    _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
    File.WriteAllText(output, json + "\n");
}

return added <= limit ? 0 : 1;

long? Publish(string name, string define)
{
    string folder = Path.Combine(root, "artifacts", "pdf-size", rid, name);
    int exitCode = Run("publish", probe, "-c", "Release", "-r", rid, "--no-restore", "-o", folder, "-p:ProbeDefine=" + define);
    var executable = new FileInfo(Path.Combine(folder, rid.StartsWith("win", StringComparison.Ordinal) ? "PdfSizeProbe.exe" : "PdfSizeProbe"));
    return exitCode == 0 && executable.Exists ? executable.Length : null;
}

static int Run(params string[] arguments)
{
    var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet", arguments) { UseShellExecute = false };
    using Process process = Process.Start(start)!;
    process.WaitForExit();
    return process.ExitCode;
}

static int Usage()
{
    Console.Error.WriteLine("usage: dotnet run tools/aot/PdfSize.cs -- --rid <rid> [--root <dir>] [--out <file>] [--limit <bytes>]");
    return 2;
}
