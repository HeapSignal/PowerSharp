// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>The files of others in the repository and in what is published have their notices (FR-PLT-042, ADR-0009).</summary>
[TestClass]
public sealed class ThirdPartyNoticesTests
{
    private static readonly string[] s_fontExtensions = [".ttf", ".otf", ".ttc", ".woff", ".woff2"];

    private static readonly string[] s_outputFolders = ["bin", "obj", "artifacts", "node_modules", "target", ".git", ".cache"];

    private static readonly string s_notices = File.ReadAllText(RepoPaths.Combine("THIRD-PARTY-NOTICES.md"));

    [TestMethod]
    public void EveryFontOfTheRepository_IsInTheNotices_AndHasItsLicenseBesideIt()
    {
        string[] fonts = [.. SourceFiles(new DirectoryInfo(RepoPaths.Root)).Where(static file => s_fontExtensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase)).Select(static file => file.FullName)];

        Assert.IsNotEmpty(fonts);
        foreach (string font in fonts)
        {
            Assert.Contains(Path.GetFileName(font), s_notices, font);
            Assert.IsNotEmpty(Directory.EnumerateFiles(Path.GetDirectoryName(font)!, "*OFL.txt"), $"{font} has no license text beside it");
        }
    }

    // Data of others that generators compile into the assemblies.
    [TestMethod]
    [DataRow("eng/adobe", "eng/adobe/")]
    [DataRow("eng/cldr", "eng/cldr/")]
    [DataRow("eng/dictionaries", "thaidict.txt")]
    [DataRow("eng/ecma376", "eng/ecma376/")]
    [DataRow("eng/unicode", "Unicode Character Database")]
    [DataRow("eng/opentype/use", "eng/opentype/use/")]
    [DataRow("eng/opentype/iso-639.tsv", "https://iso639-3.sil.org")]
    [DataRow("eng/opentype/language-tags.tsv", "eng/opentype/language-tags.tsv")]
    [DataRow("eng/opentype/indic-reordering.tsv", "eng/opentype/indic-reordering.tsv")]
    [DataRow("eng/opentype/use-scripts.tsv", "eng/opentype/use-scripts.tsv")]
    [DataRow("eng/w3c/htmlmathml-f.ent", "eng/w3c/htmlmathml-f.ent")]
    [DataRow("src/PowerSharp.Imaging/Codecs/Avif/Av1Tables.g.cs", "Copyright 2018, The Alliance for Open Media")]
    [DataRow("src/PowerSharp/RichText/Markdown/MarkdownEntities.g.cs", "MarkdownEntities.g.cs")]
    public void TheDataOfOthers_IsInTheNotices(string path, string notice)
    {
        Assert.IsTrue(Path.Exists(RepoPaths.Combine(path.Split('/'))), path);
        Assert.Contains(notice, s_notices);
    }

    [TestMethod]
    public void TheNotices_HaveTheLicensesOfTheLibrariesInThePrograms_AndSayThatTheProjectIsIndependent()
    {
        Assert.Contains("Copyright (c) .NET Foundation and Contributors", s_notices);
        Assert.Contains("TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION", s_notices);
        Assert.Contains("It is not affiliated with", s_notices);
        Assert.Contains("It is not affiliated with", File.ReadAllText(RepoPaths.Combine("README.md")));
    }

    // A program that brings .NET also brings the notices of what is in .NET.
    [TestMethod]
    [DataRow("eng/McpBinaries.targets")]
    [DataRow("eng/release/AgentServer.targets")]
    public void AProgramWithDotnetInIt_GetsTheNoticesOfDotnet(string targets)
    {
        Assert.Contains("%(ResolvedRuntimePack.PackageDirectory)/THIRD-PARTY-NOTICES.TXT", File.ReadAllText(RepoPaths.Combine(targets.Split('/'))));
        Assert.Contains("/$rid/licenses\"", File.ReadAllText(RepoPaths.Combine("eng", "release", "binaries.sh")));
    }

    private static IEnumerable<FileInfo> SourceFiles(DirectoryInfo folder)
    {
        return folder.EnumerateFiles().Concat(folder.EnumerateDirectories().Where(static child => !s_outputFolders.Contains(child.Name) && child.LinkTarget is null).SelectMany(SourceFiles));
    }
}
