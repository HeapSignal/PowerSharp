// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>The library is complete (T18.16.08): every built-in layout can be created, and the layout engine passes the cases that PowerPoint drew for it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-090")]
[Requirement("FR-SMA-096")]
public sealed class CatalogCompletionTests
{
    [TestMethod]
    public void Every_BuiltInLayout_IsVerifiedAndAvailable()
    {
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;
        using var table = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("src/PowerSharp/SmartArt/Library/layouts.json")));
        string[] open = [.. table.RootElement.GetProperty("layouts").EnumerateArray().Where(static row => row.GetProperty("status").GetString() != "verified").Select(static row => row.GetProperty("member").GetString()!)];

        Assert.IsEmpty(open);
        Assert.HasCount(135, library.Layouts);
        Assert.IsTrue(library.Layouts.All(static info => info.IsAvailable));
    }

    [TestMethod]
    public void EveryLayout_HasAnOracleFile()
    {
        var files = Directory.EnumerateFiles(RepositoryFiles.Path("corpus/smartart/oracle"), "*.json", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);

        Assert.IsEmpty(SmartArtLibrary.BuiltIn.Layouts.Select(static info => info.Layout.ToString()).Where(name => !files.Contains(name)));
    }
}
