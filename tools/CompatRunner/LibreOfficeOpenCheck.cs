#!/usr/bin/env dotnet
// LibreOfficeOpenCheck: converts every deck of the compatibility corpus to PDF with a headless LibreOffice (T35.15.03, NFR-NFR-241, NFR-NFR-243).
//
//   dotnet run tools/CompatRunner/LibreOfficeOpenCheck.cs -- --out <dir> [--soffice <program>]
//
// It writes each family of CompatFixtures in PPTX, PPT and ODP to --out, converts all of them with a profile of its own, and tries a file alone when it has no PDF. The report compat-libreoffice.tsv has a line for
// each file: file, verdict (ok or failed), the size of the PDF and what LibreOffice said; its first line names the version. A damaged file is added, which must fail, so that the run can see a failure.
//
// Exit codes: 0 every file was converted, 1 a file was not, or the damaged one was, 2 usage error or no LibreOffice. File-based apps publish with NativeAOT by default, which would restore the ILCompiler
// packages, so it is off (spec 02 section 2).
#:project ../PowerSharp.CorpusGen/PowerSharp.CorpusGen.csproj
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering;

const string Damaged = "damaged.pptx";
string? output = null;
string? soffice = Environment.GetEnvironmentVariable("SOFFICE");
bool usage = args.Length % 2 != 0;
for (int i = 0; i + 1 < args.Length; i += 2)
{
    switch (args[i])
    {
        case "--out":
            output = Path.GetFullPath(args[i + 1]);
            break;
        case "--soffice":
            soffice = args[i + 1];
            break;
        default:
            usage = true;
            break;
    }
}

string[] places = ["/Applications/LibreOffice.app/Contents/MacOS/soffice", "/usr/bin/soffice", "/usr/bin/libreoffice", @"C:\Program Files\LibreOffice\program\soffice.exe"];
soffice ??= places.FirstOrDefault(File.Exists);
if (usage || output is null || soffice is null)
{
    Console.Error.WriteLine("usage: LibreOfficeOpenCheck --out <dir> [--soffice <program>]; SOFFICE names LibreOffice as well");
    return 2;
}

Directory.CreateDirectory(output);
var names = new List<string>();
foreach (string family in CompatFixtures.Families)
{
    foreach (DocumentFormat format in CompatFixtures.Formats)
    {
        // The format is in the name and not only in the extension, because LibreOffice takes the name for the PDF.
        string extension = format.ToString().ToLowerInvariant();
        string name = family + "-" + extension + "." + extension;
        File.WriteAllBytes(Path.Combine(output, name), CompatFixtures.Generate(family, format, RenderingLayoutServices.Default));
        File.Delete(Pdf(name));
        names.Add(name);
    }
}

byte[] first = File.ReadAllBytes(Path.Combine(output, names[0]));
File.WriteAllBytes(Path.Combine(output, Damaged), first[..(first.Length / 2)]);
File.Delete(Pdf(Damaged));

string version = Run(["--version"]).Trim();
_ = Run(["--convert-to", "pdf", "--outdir", output, .. names.Select(name => Path.Combine(output, name))]);
var rows = new List<string> { version };
int failures = 0;
foreach (string name in names.Append(Damaged))
{
    // A file that ends LibreOffice takes the ones behind it with it.
    string said = File.Exists(Pdf(name)) ? string.Empty : Run(["--convert-to", "pdf", "--outdir", output, Path.Combine(output, name)]);
    long size = File.Exists(Pdf(name)) ? new FileInfo(Pdf(name)).Length : 0;
    bool isExpected = size > 0 != (name == Damaged);
    failures += isExpected ? 0 : 1;
    string line = string.Join('\t', name, size > 0 ? "ok" : "failed", size.ToString(CultureInfo.InvariantCulture), string.Join(' ', said.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    rows.Add(line);
    if (!isExpected)
    {
        Console.WriteLine(line);
    }
}

string report = Path.Combine(output, "compat-libreoffice.tsv");
File.WriteAllLines(report, rows);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{version}: {names.Count} files, {failures} failures. Report: {report}"));
return failures > 0 ? 1 : 0;

string Pdf(string name)
{
    return Path.Combine(output!, Path.ChangeExtension(name, ".pdf"));
}

string Run(string[] arguments)
{
    string profile = Directory.CreateTempSubdirectory("compat-").FullName;
    try
    {
        var start = new ProcessStartInfo(soffice!) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in (string[])["-env:UserInstallation=" + new Uri(profile).AbsoluteUri, "--headless", "--norestore", "--nologo", "--nodefault", "--nolockcheck", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("LibreOffice did not start.");
        Task<string> error = process.StandardError.ReadToEndAsync();
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text + "\n" + error.Result;
    }
    finally
    {
        Directory.Delete(profile, recursive: true);
    }
}
