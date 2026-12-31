#!/usr/bin/env dotnet
// PowerPointOpenCheck: opens every deck of the compatibility corpus in PowerPoint without a repair (T35.15.02, NFR-NFR-240, NFR-NFR-243, TR-NFR-006).
//
//   dotnet run tools/CompatRunner/PowerPointOpenCheck.cs -- --out <dir> [--tool <powersharp-reference-render.dll>]
//
// It writes each family of CompatFixtures in PPTX and PPT to --out with a damaged control file, and lets the open check of tools/reference-render open them, with OpenAndRepair off: PowerPoint refuses a file that
// needs a repair. Build that tool before (dotnet build tools/reference-render -c Release); POWERSHARP_REFERENCE_RENDER names it as well. Close PowerPoint: the tool works only with one that it started.
//
// Windows starts one PowerPoint for automation, also when several are installed. The run names the version that it asked, and each other one that it found on the computer and did not ask: those need a computer or a
// virtual machine of their own, or the manual list A of docs/compat/viewer-matrix.md.
//
// The report compat-powerpoint.tsv has a line for each file: file, verdict (ok or failed), the outcome, the slides and what PowerPoint said; its first line names the version. The last line that the run prints is the
// row for docs/compat/powerpoint-matrix.md. Exit codes: 0 every file opened, 1 a file did not or the damaged one did, 2 usage error or PowerPoint was not asked. File-based apps publish with NativeAOT by default,
// which would restore the ILCompiler packages, so it is off (spec 02 section 2).
#:project ../PowerSharp.CorpusGen/PowerSharp.CorpusGen.csproj
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:project ../../tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property NuGetLockFilePath=packages.PowerPointOpenCheck.lock.json
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Win32;
using PowerSharp;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering;
using PowerSharp.Testing.Visual;

const string Control = "damaged.pptx";
string? output = null;
string? tool = Environment.GetEnvironmentVariable("POWERSHARP_REFERENCE_RENDER");
bool usage = args.Length % 2 != 0;
for (int i = 0; i + 1 < args.Length; i += 2)
{
    switch (args[i])
    {
        case "--out":
            output = Path.GetFullPath(args[i + 1]);
            break;
        case "--tool":
            tool = Path.GetFullPath(args[i + 1]);
            break;
        default:
            usage = true;
            break;
    }
}

DirectoryInfo? root = new(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? Directory.GetCurrentDirectory());
while (root is not null && !File.Exists(Path.Combine(root.FullName, "PowerSharp.slnx")))
{
    root = root.Parent;
}

tool ??= root is null ? null : Path.Combine(root.FullName, "tools", "reference-render", "bin", "Release", "net10.0", "powersharp-reference-render.dll");
if (usage || output is null || root is null || !File.Exists(tool))
{
    Console.Error.WriteLine("usage: PowerPointOpenCheck --out <dir> [--tool <powersharp-reference-render.dll>], in the repository and after dotnet build tools/reference-render -c Release");
    return 2;
}

Directory.CreateDirectory(output);
List<OpenCheckItem> items = [];
foreach (string family in CompatFixtures.Families)
{
    using Presentation built = CompatFixtures.Create(family);
    foreach (DocumentFormat format in (DocumentFormat[])[DocumentFormat.Pptx, DocumentFormat.Ppt])
    {
        Add(family + "." + format.ToString().ToLowerInvariant(), "compat-" + family, CompatFixtures.Generate(family, format, RenderingLayoutServices.Default), built.Slides.Count, isControl: false);
    }
}

byte[] first = File.ReadAllBytes(Path.Combine(output, items[0].Name));
Add(Control, items[0].Corpus, first[..(first.Length / 2)], items[0].Slides, isControl: true);
File.WriteAllText(Path.Combine(output, OpenCheckList.FileName), new OpenCheckList(items).ToJson());

string results = Path.Combine(output, OpenCheckReport.FileName);
File.Delete(results);
var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
foreach (string argument in (string[])[tool, "open-check", "--root", root.FullName, "--folder", output])
{
    start.ArgumentList.Add(argument);
}

using (Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start."))
{
    process.WaitForExit();
}

if (!File.Exists(results))
{
    Console.Error.WriteLine("The open check wrote no report.");
    return 2;
}

var report = OpenCheckReport.Parse(File.ReadAllText(results));
string version = $"PowerPoint {report.Version} ({report.Build}) on {report.Platform}";
List<string> rows = [version];
int failures = 0;
foreach (OpenCheckResult result in report.Results)
{
    bool isOk = result.Problem is null && result.WasChecked;
    failures += isOk ? 0 : 1;
    string line = string.Join('\t', result.Item.Name, isOk ? "ok" : "failed", result.Outcome, result.Slides?.ToString(CultureInfo.InvariantCulture), result.Problem ?? result.Message);
    rows.Add(line);
    if (!isOk)
    {
        Console.WriteLine(line);
    }
}

File.WriteAllLines(Path.Combine(output, "compat-powerpoint.tsv"), rows);
if (!report.Results.Any(static result => result.WasChecked))
{
    Console.Error.WriteLine("PowerPoint was not asked: " + (report.Stopped ?? "every file was left out."));
    return 2;
}

foreach (string other in Others(report.Version))
{
    Console.WriteLine($"Not asked: PowerPoint {other}, which is installed too.");
}

Console.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"| {DateTime.UtcNow:yyyy-MM-dd} | {version} | {Opened("pptx")} | {Opened("ppt")} | {(failures == 0 ? "passed" : failures + " failed")} |"));
return failures > 0 ? 1 : 0;

void Add(string name, string id, byte[] content, int slides, bool isControl)
{
    File.WriteAllBytes(Path.Combine(output!, name), content);
    items.Add(new OpenCheckItem(name, id, Path.GetExtension(name)[1..], Convert.ToHexStringLower(SHA256.HashData(content)), slides, isControl, IsGenerated: true));
}

string Opened(string format)
{
    OpenCheckResult[] files = [.. report.Results.Where(result => result.Item.Format == format && !result.Item.IsControl)];
    return string.Create(CultureInfo.InvariantCulture, $"{files.Count(static result => result.WasChecked && result.Problem is null)} of {files.Length}");
}

// Each version of Office writes the folder of PowerPoint under its number. 16.0 stands for 2016 and everything after it, of which a computer has only one.
static IEnumerable<string> Others(string asked)
{
    if (!OperatingSystem.IsWindows())
    {
        yield break;
    }

    foreach (string number in (string[])["11.0", "12.0", "14.0", "15.0", "16.0"])
    {
        bool isInstalled = false;
        foreach (RegistryView view in (RegistryView[])[RegistryView.Registry64, RegistryView.Registry32])
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using RegistryKey? key = machine.OpenSubKey($@"SOFTWARE\Microsoft\Office\{number}\PowerPoint\InstallRoot");
            isInstalled |= key?.GetValue("Path") is string folder && File.Exists(Path.Combine(folder, "POWERPNT.EXE"));
        }

        if (isInstalled && number != asked)
        {
            yield return number;
        }
    }
}
