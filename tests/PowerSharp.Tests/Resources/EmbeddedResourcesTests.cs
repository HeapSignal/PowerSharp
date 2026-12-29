// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Resources;

namespace PowerSharp.Tests.Resources;

/// <summary>The resources that the build compresses (T35.08.05, eng/CompressedResources.targets).</summary>
[TestClass]
public sealed class EmbeddedResourcesTests
{
    private static readonly Assembly s_assembly = typeof(Presentation).Assembly;

    [TestMethod]
    [TestCategory("T35.08.05")]
    public void EveryResourceOpensUnderItsNameWithoutTheSuffix()
    {
        string[] names = [.. EmbeddedResources.Names()];
        Assert.AreEqual(s_assembly.GetManifestResourceNames().Length, names.Distinct(StringComparer.Ordinal).Count());
        Assert.IsTrue(s_assembly.GetManifestResourceNames().Count(static name => name.EndsWith(EmbeddedResources.CompressedSuffix, StringComparison.Ordinal)) > 300);
        foreach (string name in names)
        {
            using Stream stream = EmbeddedResources.Open(name);
            using var content = new MemoryStream();
            stream.CopyTo(content);
            Assert.AreNotEqual(0, content.Length, name);
        }
    }

    [TestMethod]
    [TestCategory("T35.08.05")]
    public void ACompressedResourceIsTheFileOfTheRepository()
    {
        string file = Path.Combine(RepositoryRoot(), "src", "PowerSharp", "Agent", "Catalog", "codes.json");
        string name = EmbeddedResources.Names().Single(static name => name.EndsWith("codes.json", StringComparison.Ordinal));
        using Stream stream = EmbeddedResources.Open(name);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        CollectionAssert.AreEqual(File.ReadAllBytes(file), content.ToArray());
    }

    [TestMethod]
    [TestCategory("T35.08.05")]
    public void AMissingResourceIsAnError()
    {
        Assert.IsNull(EmbeddedResources.TryOpen("PowerSharp.None"));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(static () => EmbeddedResources.Open("PowerSharp.None")).Message, "PowerSharp.None", StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The tests run outside of the repository.");
    }
}
