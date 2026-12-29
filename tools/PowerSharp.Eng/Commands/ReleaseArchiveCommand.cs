// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Eng.Release;
using PowerSharp.Eng.Sbom;

namespace PowerSharp.Eng.Commands;

/// <summary><c>powersharp-eng release-archive</c>: packs a folder as <c>&lt;name&gt;-&lt;version&gt;-&lt;rid&gt;.zip</c> or <c>.tar.gz</c> (T02.08.04).</summary>
internal sealed class ReleaseArchiveCommand : ReleaseCommand
{
    private readonly GitRunner _git;

    public ReleaseArchiveCommand(GitRunner? git = null)
    {
        _git = git ?? Git.Run;
    }

    public override string Name => "release-archive";

    public override string Summary => "pack a folder as an archive of the release";

    protected override string Usage =>
        "usage: powersharp-eng release-archive <folder> --name <name> --version <version> --rid <rid> --out <folder> [--program <file>]\n"
        + "         [--sbom <build.spdx.json> [--npm-sbom <sbom.cdx.json>]]\n"
        + "  Writes <name>-<version>-<rid>.zip for Windows, .tar.gz for the others. --program is the file that gets the permission to run\n"
        + "  (default: <name>). The time of the entries is SOURCE_DATE_EPOCH or that of the commit.\n"
        + "  With --sbom, the SBOMs of the archive are written beside it: .spdx.json and .cdx.json, with the npm packages of --npm-sbom.";

    protected override IReadOnlyCollection<string> Options => ["--name", "--version", "--rid", "--out", "--program", "--sbom", "--npm-sbom"];

    protected override int Run(CommandOptions options, TextWriter output)
    {
        string Need(string name)
        {
            return options.Value(name) ?? throw new InvalidOperationException($"{name} is missing");
        }

        string name = Need("--name");
        string file = ReleaseArchive.FileName(name, Need("--version"), Need("--rid"));
        string epoch = Environment.GetEnvironmentVariable("SOURCE_DATE_EPOCH") is { Length: > 0 } set ? set : _git(".", ["log", "-1", "--format=%ct"]);
        var time = DateTimeOffset.FromUnixTimeSeconds(long.Parse(epoch.Trim(), CultureInfo.InvariantCulture));
        string path = Path.Combine(Need("--out"), file);
        IReadOnlyList<string> files = ReleaseArchive.Write(options.Words[0], path, time, [options.Value("--program") ?? name]);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"release-archive: {path}: {files.Count} files, {new FileInfo(path).Length} bytes"));
        if (options.Value("--sbom") is { } sbom)
        {
            string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } configured
                ? configured
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            byte[]? npm = options.Value("--npm-sbom") is { } web ? File.ReadAllBytes(web) : null;
            (byte[] spdx, byte[] cycloneDx) = ArchiveSbom.Create(File.ReadAllBytes(sbom), npm, Directory.Exists(packages) ? packages : null);
            string stem = path[..^(path.EndsWith(".zip", StringComparison.Ordinal) ? ".zip" : ".tar.gz").Length];
            File.WriteAllBytes(stem + ".spdx.json", spdx);
            File.WriteAllBytes(stem + ".cdx.json", cycloneDx);
        }

        return ExitOk;
    }
}
